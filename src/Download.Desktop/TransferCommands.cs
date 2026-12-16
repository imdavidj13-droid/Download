using Download.Core;
using Download.Engine;
using Microsoft.UI.Xaml.Controls;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    readonly HashSet<Guid> browserProgressJobs=new();
    readonly Dictionary<Guid,HttpTransfer> transfers=new();
    readonly Dictionary<Guid,CancellationTokenSource> running=new();
    readonly Dictionary<Guid,TransferState> requestedStops=new();
    bool closing;
    readonly DownloadHistory history=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Download"));
    string? historyError;
    bool SaveHistory()
    {
        try{history.Save(items);historyError=null;return true;}
        catch(Exception){historyError="History could not be saved. Check local storage.";return false;}
    }
    void RestoreHistory()
    {
        items.AddRange(history.Load());historyError=history.Warning;
        var retention=preferences.Current.RetentionDays;
        if(retention>0)items.RemoveAll(i=>i.State==TransferState.Completed&&(i.CompletedAt??i.AddedAt)<DateTimeOffset.UtcNow.AddDays(-retention));
        for(int index=0;index<items.Count;index++)
        {
            var item=items[index];
            if(item.State==TransferState.Completed)continue;
            try
            {
                if(item.Destination is null||!Path.IsPathFullyQualified(item.Destination)||!Uri.TryCreate(item.Source,UriKind.Absolute,out var uri))throw new FormatException("Invalid saved transfer.");
                var transfer=new HttpTransfer(uri,item.Destination,item.Id);
                transfers.Add(item.Id,transfer);
                if(File.Exists(item.Destination)){items[index]=item with{State=TransferState.Failed,Error="Destination already exists; original file will not be overwritten."};continue;}
                var bytes=transfer.RecoverableBytes;
                bool recover=item.State==TransferState.Downloading&&preferences.Current.AutoRecover;
                items[index]=item with{State=recover?TransferState.Queued:item.State==TransferState.Downloading?TransferState.Paused:item.State,StartRequested=recover||item.State==TransferState.Queued&&item.StartRequested,Progress=item.Media!=null?item.Progress:item.Bytes>0?(int)Math.Clamp(100.0*bytes/item.Bytes,0,99):0,Speed="—",Remaining="—"};
            }
            catch(Exception){items[index]=item with{State=TransferState.Failed,Error="Saved transfer cannot be restored."};}
        }
    }
    void Update(Guid id,Func<DownloadItem,DownloadItem> update,bool persist=true)
    {
        var index=items.FindIndex(x=>x.Id==id);if(index<0)return;
        items[index]=update(items[index]);if(selected?.Id==id)selected=items[index];if(persist)SaveHistory();if(!closing){RefreshProgressWindow(id);if(hidden)UpdateTray();
            else if(!persist&&items[index].State==TransferState.Downloading&&sort is not ("Size" or "Progress"))
            {
                if(rowUpdates.TryGetValue(id,out var paint))paint(items[index]);
                if(selected?.Id==id)RefreshInspector();
                RefreshFooter();
            }
            else Refresh();}
    }
    static string Category(string name)=>Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".mp4" or ".mkv" or ".webm" or ".mov"=>"Videos",
        ".mp3" or ".flac" or ".wav" or ".m4a"=>"Music",
        ".pdf" or ".docx" or ".txt" or ".xlsx"=>"Documents",
        ".exe" or ".msi" or ".iso"=>"Software",
        ".zip" or ".7z" or ".rar" or ".gz"=>"Archives",
        ".png" or ".jpg" or ".jpeg" or ".webp"=>"Images",_=>"Other"
    };
    static string SafeName(Uri uri)
    {
        var raw=Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
        var name=new string(raw.Select(c=>Path.GetInvalidFileNameChars().Contains(c)||c=='/'||c=='\\'?'_':c).ToArray()).Trim(' ','.');
        if(name.Length>100)name=name[..100].TrimEnd(' ','.');
        // Prefix all remote names to avoid reserved Windows device names.
        return "download-"+(string.IsNullOrWhiteSpace(name)?"file":name);
    }
    async Task<bool> AddUrl(string? browserUrl=null,bool stream=false,string? filename=null,CancellationToken deadline=default,BrowserQuality? browserQuality=null)
    {
        var input=new TextBox{PlaceholderText="https://example.com/file.zip",Text=browserUrl??""};
        input.IsReadOnly=deadline.CanBeCanceled||browserQuality!=null;
        var fields=new StackPanel{Spacing=14,MinWidth=320};
        input.Header="Download URL";input.TextWrapping=Microsoft.UI.Xaml.TextWrapping.Wrap;input.MaxHeight=108;
        var destinationHint=T(preferences.Current.Destination,"mutedText",13);
        string? customFolder=null;
        var location=Columns(-1,0);Put(location,destinationHint);
        var browse=Tap(Glyph("\uE8B7","accent"),"Choose destination",async ()=>{
            try
            {
                var picker=new Windows.Storage.Pickers.FolderPicker();
                picker.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(picker,WinRT.Interop.WindowNative.GetWindowHandle(this));
                var choice=await picker.PickSingleFolderAsync();
                if(choice!=null){customFolder=choice.Path;destinationHint.Text=choice.Path;}
            }
            catch(Exception){destinationHint.Text="Folder unavailable. Default routing will be used.";customFolder=null;}
        },"raised");
        Put(location,browse,1);
        if(browserQuality is null)fields.Children.Add(input);
        else fields.Children.Add(T(browserQuality.Height>0?$"MP4 video · {browserQuality.Height}p":"MP4 video · Original quality","text",14,600));
        fields.Children.Add(T("Destination · category rules apply unless changed","mutedText",12));
        fields.Children.Add(location);
        var immediate=new CheckBox{Content="Start when a slot is available",IsChecked=preferences.Current.StartImmediately};
        fields.Children.Add(immediate);
        var dialog=Modal(browserUrl is null?"Add URL":"Confirm browser download","\uE896",fields,"Add download");
        using var expiry=deadline.Register(()=>DispatcherQueue.TryEnqueue(()=>dialog.Hide()));
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return false;
        if(!Uri.TryCreate(input.Text.Trim(),UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")||uri.UserInfo.Length>0)
        {await Notice("Invalid URL","Enter an HTTP or HTTPS URL without embedded credentials.");return false;}
        try
        {
            var p=preferences.Current;
            deadline.ThrowIfCancellationRequested();
            if(!stream&&string.IsNullOrEmpty(filename)&&!deadline.CanBeCanceled&&Path.GetExtension(uri.AbsolutePath)=="")
            {
                using var probe=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler{
                    UseCookies=false,UseProxy=p.UseSystemProxy||p.ProxyUrl!="",Proxy=p.ProxyUrl==""?null:new System.Net.WebProxy(p.ProxyUrl)}){Timeout=TimeSpan.FromSeconds(5)};
                using var head=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Head,uri);
                try
                {
                    using var response=await probe.SendAsync(head);
                    var disposition=response.Content.Headers.ContentDisposition;
                    filename=(disposition?.FileNameStar??disposition?.FileName)?.Trim('"');
                    stream=response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() is "application/dash+xml" or "application/vnd.apple.mpegurl" or "application/x-mpegurl";
                }
                catch(Exception e) when(e is System.Net.Http.HttpRequestException or OperationCanceledException){}
            }
            var name=SafeName(uri);
            if(!string.IsNullOrWhiteSpace(filename))
            {
                var leaf=Path.GetFileName(filename).Trim(' ','.');
                if(leaf.Length is >0 and <=140 && leaf.IndexOfAny(Path.GetInvalidFileNameChars())<0)
                    name="download-"+leaf;
            }
            MediaSelection? media=null;
            if((stream&&(browserUrl==null||input.Text.Trim()==browserUrl))||Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() is ".m3u8" or ".mpd")
            {
                var choices=await MediaManifest.Read(uri,p,browserLifetime?.Token??CancellationToken.None);
                if(closing)return false;
                if(browserQuality is {} picked)
                {
                    var variant=choices.ElementAtOrDefault(picked.Index);
                    if(variant==null||variant.Height!=picked.Height||variant.Rate!=picked.Rate)
                    {
                        await Notice("Quality unavailable","The stream changed. Refresh the available qualities in your browser.");
                        return false;
                    }
                    media=new(picked.Index,picked.Height,picked.Rate,false);
                }
                else
                {
                    int preferred=p.PreferredHeight==0?0:Array.FindIndex(choices,x=>x.Height<=p.PreferredHeight);
                    var quality=new ComboBox{Header="Video quality",ItemsSource=choices.Select(x=>x.Label).ToArray(),SelectedIndex=preferred<0?choices.Length-1:preferred};
                    var output=new ComboBox{Header="Save as",ItemsSource=new[]{"MP4 video","M4A audio only"},SelectedIndex=p.AudioDefault?1:0};
                    var panel=new StackPanel{Spacing=12};
                    panel.Children.Add(quality);panel.Children.Add(output);
                    var picker=Modal("Download stream","\uE714",panel,"Add stream");
                    if(await picker.ShowAsync()!=ContentDialogResult.Primary)return false;
                    var choice=choices[quality.SelectedIndex];
                    media=new(quality.SelectedIndex,choice.Height,choice.Rate,output.SelectedIndex==1);
                }
                name=Path.ChangeExtension(name,media.AudioOnly?".m4a":".mp4");
            }
            return QueueDownload(uri,name,media,customFolder,null,immediate.IsChecked==true,deadline);
        }catch(Exception e){await Notice("Could not add download",e.Message);return false;}
    }
    bool QueueDownload(Uri uri,string name,MediaSelection? media,string? customFolder,string? customCategory,bool start,CancellationToken deadline,bool fromBrowser=false)
    {
        deadline.ThrowIfCancellationRequested();
        if(closing)throw new InvalidOperationException("Lumen is closing.");
        var p=preferences.Current;
        if(p.SkipDuplicates&&items.Any(x=>x.Source==uri.AbsoluteUri&&x.Media==media&&(x.State!=TransferState.Completed||File.Exists(x.Destination))))
            throw new InvalidOperationException("This source and output are already in your downloads.");
        var rule=DownloadRules.Categories(p.CategoryRules).FirstOrDefault(r=>r.Types.Contains(Path.GetExtension(name).TrimStart('.').ToLowerInvariant()));
        var category=customCategory??rule?.Name??Category(name);
        var folder=customFolder??rule?.Folder??(p.RouteCategories?Path.Combine(p.Destination,category):p.Destination);
        if(!Path.IsPathFullyQualified(folder))throw new FormatException("Choose an absolute destination folder.");
        var destination=Path.Combine(folder,name);
        for(int suffix=1;File.Exists(destination)||transfers.Values.Any(x=>string.Equals(x.Destination,destination,StringComparison.OrdinalIgnoreCase));suffix++)
            destination=Path.Combine(folder,Path.GetFileNameWithoutExtension(name)+" ("+suffix+")"+Path.GetExtension(name));
        var previous=selected;
        var item=new DownloadItem(Path.GetFileName(destination),category,"Unknown",0,"—","—",TransferState.Queued,uri.AbsoluteUri){Media=media,Destination=destination,StartRequested=start};
        transfers.Add(item.Id,new HttpTransfer(uri,destination,item.Id));items.Add(item);
        if(!SaveHistory())
        {
            transfers.Remove(item.Id);items.Remove(item);selected=previous;
            throw new IOException("Local history is unavailable. The transfer was not started.");
        }
        selected=item;filter="All downloads";
        if(fromBrowser&&start)browserProgressJobs.Add(item.Id);
        if(!hidden)Refresh();else UpdateTray();
        Pump();return true;
    }
    void Pump()
    {
        while(!closing&&running.Count<preferences.Current.MaxActive)
        {
            var windows=DownloadRules.Queues(preferences.Current.QueueRules);
            var now=TimeOnly.FromDateTime(DateTime.Now);
            bool Ready(DownloadItem job)
            {
                if(job.QueueName=="Default")return true;
                var rule=windows.FirstOrDefault(q=>q.Name==job.QueueName);
                return rule!=null&&rule.Includes(now)&&items.Count(x=>x.QueueName==job.QueueName&&running.ContainsKey(x.Id))<rule.Slots;
            }
            var next=QueuePolicy.Next(items.Where(Ready),running.Keys,transfers.Keys,DateTimeOffset.UtcNow);
            if(next is null)return;Start(next.Id);
        }
    }
    void ChangeState(TransferState state){if(selected is not null)ChangeTransferState(selected.Id,state);}
    void ChangeTransferState(Guid id,TransferState state)
    {
        if(closing||exitInProgress)return;
        var targetItem=items.FirstOrDefault(x=>x.Id==id);
        if(targetItem is null||targetItem.State==TransferState.Completed)return;
        if(state==TransferState.Downloading)
        {
            if(running.ContainsKey(id))return;
            Update(id,i=>i with{State=TransferState.Queued,Error=null,StartRequested=true,NotBefore=null});
            Pump();
        }
        else if(running.TryGetValue(id,out var cts)){requestedStops[id]=state;cts.Cancel();}
        else
        {
            if(state==TransferState.Stopped&&transfers.TryGetValue(id,out var t))
            {try{t.DiscardPartial();}catch(Exception e){Update(id,i=>i with{Error=e.Message});return;}}
            Update(id,i=>i with{State=state,StartRequested=false,Speed="—",Remaining="—",Progress=state==TransferState.Stopped?0:i.Progress});
        }
    }
    async void Start(Guid id)
    {
        if(closing||!transfers.TryGetValue(id,out var transfer))return;
        if(!SaveHistory()){Update(id,i=>i with{State=TransferState.Failed,Error="Local history could not be saved."},false);return;}
        var cts=new CancellationTokenSource();running.Add(id,cts);
        var settings=preferences.Current;
        if(items.First(x=>x.Id==id).LimitKiB is int cap)settings=settings with{SpeedLimitKiB=cap};
        Update(id,i=>i with{State=TransferState.Downloading,Error=null,StartRequested=false});
        var fromBrowser=browserProgressJobs.Remove(id);
        if(settings.ShowProgressOnStart&&(!hidden||fromBrowser))ShowProgress(id);
        try
        {
            void Report(TransferProgress p)=>DispatcherQueue.TryEnqueue(()=>
            {
                if(closing||!running.TryGetValue(id,out var active)||active!=cts)return;
                rates[id]=p.BytesPerSecond;
                Update(id,i=>i with{Bytes=p.Total??p.Received,Size=p.Total.HasValue?FormatBytes(p.Total.Value):FormatBytes(p.Received)+" +",Progress=p.Percent??(p.Total is >0?(int)Math.Clamp(100.0*p.Received/p.Total.Value,0,99):0),Speed=FormatBytes((long)p.BytesPerSecond)+"/s",Remaining=p.Stage??(p.Total.HasValue&&p.BytesPerSecond>0?TimeSpan.FromSeconds(Math.Min(864000,Math.Max(0,(p.Total.Value-p.Received)/p.BytesPerSecond))).ToString(@"hh\:mm\:ss"):"—")},false);
            });
            var item=items.First(i=>i.Id==id);
            if(item.Media is {} media)
                await Task.Run(()=>MediaTransfer.Run(new Uri(item.Source),transfer.Destination,media,settings,Report,cts.Token,id));
            else await transfer.RunAsync(settings,Report,cts.Token);
            Update(id,i=>i with{State=TransferState.Completed,CompletedAt=DateTimeOffset.UtcNow,StartRequested=false,Progress=100,Speed="—",Remaining="—",Bytes=new FileInfo(transfer.Destination).Length,Size=FormatBytes(new FileInfo(transfer.Destination).Length)});
            NotifyTransfer(id,false);
        }
        catch(OperationCanceledException) when(cts.IsCancellationRequested)
        {
            var target=requestedStops.GetValueOrDefault(id,TransferState.Paused);
            if(target==TransferState.Stopped){try{transfer.DiscardPartial();}catch(Exception e){Update(id,i=>i with{State=TransferState.Failed,Error=e.Message});target=TransferState.Failed;}}
            Update(id,i=>i with{State=target,StartRequested=false,Speed="—",Remaining="—",Progress=target==TransferState.Stopped?0:i.Progress});
        }
        catch(Exception e){Update(id,i=>i with{State=TransferState.Failed,StartRequested=false,Error=e.Message,Speed="—",Remaining="—"});NotifyTransfer(id,true);}
        finally{rates.Remove(id);running.Remove(id);requestedStops.Remove(id);cts.Dispose();if(!closing){RefreshProgressWindow(id);UpdateTray();Pump();}}
    }
    void DeleteSelected()
    {
        if(selected is null||running.ContainsKey(selected.Id))return;
        if(transfers.TryGetValue(selected.Id,out var transfer)){try{transfer.DiscardPartial();}catch(Exception e){_ = Notice("Could not delete partial file",e.Message);return;}transfers.Remove(selected.Id);}
        items.Remove(selected);selected=null;SaveHistory();Refresh();
    }
    static string FormatBytes(long bytes)=>bytes>=1073741824?$"{bytes/1073741824.0:F2} GB":bytes>=1048576?$"{bytes/1048576.0:F2} MB":bytes>=1024?$"{bytes/1024.0:F1} KB":$"{bytes} B";
}
