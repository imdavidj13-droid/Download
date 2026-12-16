using Download.Core;
using Download.Engine;
using Microsoft.UI.Xaml.Controls;
namespace Download.Desktop;
public sealed partial class MainWindow
{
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
                items[index]=item with{State=item.State==TransferState.Downloading?TransferState.Paused:item.State,StartRequested=item.State==TransferState.Queued&&item.StartRequested,Progress=item.Bytes>0?(int)Math.Clamp(100.0*bytes/item.Bytes,0,99):0,Speed="—",Remaining="—"};
            }
            catch(Exception){items[index]=item with{State=TransferState.Failed,Error="Saved transfer cannot be restored."};}
        }
    }
    void Update(Guid id,Func<DownloadItem,DownloadItem> update,bool persist=true)
    {
        var index=items.FindIndex(x=>x.Id==id);if(index<0)return;
        items[index]=update(items[index]);if(selected?.Id==id)selected=items[index];if(persist)SaveHistory();if(!closing){RefreshProgressWindow(id);if(!hidden)Refresh();else UpdateTray();}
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
    async Task AddUrl(string? browserUrl=null)
    {
        var input=new TextBox{PlaceholderText="https://example.com/file.zip",Text=browserUrl??""};
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title=browserUrl is null?"Add download":"Confirm browser download",Content=input,PrimaryButtonText="Add",CloseButtonText="Cancel"};
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
        if(!Uri.TryCreate(input.Text.Trim(),UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")||uri.UserInfo.Length>0)
        {await Notice("Invalid URL","Enter an HTTP or HTTPS URL without embedded credentials.");return;}
        try
        {
            var p=preferences.Current;var name=SafeName(uri);var category=Category(name);
            var folder=p.RouteCategories?Path.Combine(p.Destination,category):p.Destination;
            var destination=Path.Combine(folder,name);
            for(int suffix=1;File.Exists(destination)||transfers.Values.Any(x=>string.Equals(x.Destination,destination,StringComparison.OrdinalIgnoreCase));suffix++)
                destination=Path.Combine(folder,Path.GetFileNameWithoutExtension(name)+" ("+suffix+")"+Path.GetExtension(name));
            selected=new DownloadItem(Path.GetFileName(destination),category,"Unknown",0,"—","—",TransferState.Queued,uri.AbsoluteUri){Destination=destination,StartRequested=p.StartImmediately};
            transfers.Add(selected.Id,new HttpTransfer(uri,destination,selected.Id));items.Add(selected);filter="All downloads";
            if(!SaveHistory()){transfers.Remove(selected.Id);var removedId=selected.Id;items.Remove(selected);selected=null;SaveHistory();RefreshProgressWindow(removedId);Refresh();await Notice("Cannot save download","Local history is unavailable. The transfer was not started.");return;}Refresh();
            Pump();
        }catch(Exception e){await Notice("Could not add download",e.Message);}
    }
    void Pump()
    {
        while(!closing&&running.Count<preferences.Current.MaxActive)
        {
            var next=QueuePolicy.Next(items,running.Keys,transfers.Keys,DateTimeOffset.UtcNow);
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
        Update(id,i=>i with{State=TransferState.Downloading,Error=null,StartRequested=false});
        if(settings.ShowProgressOnStart&&!hidden)ShowProgress(id);
        try
        {
            await transfer.RunAsync(settings,p=>DispatcherQueue.TryEnqueue(()=>
            {
                if(closing||!running.TryGetValue(id,out var active)||active!=cts)return;
                Update(id,i=>i with{Bytes=p.Total??p.Received,Size=p.Total.HasValue?FormatBytes(p.Total.Value):FormatBytes(p.Received)+" +",Progress=p.Total is >0?(int)Math.Clamp(100.0*p.Received/p.Total.Value,0,99):0,Speed=FormatBytes((long)p.BytesPerSecond)+"/s",Remaining=p.Total.HasValue&&p.BytesPerSecond>0?TimeSpan.FromSeconds(Math.Min(864000,Math.Max(0,(p.Total.Value-p.Received)/p.BytesPerSecond))).ToString(@"hh\:mm\:ss"):"—"},false);
            }),cts.Token);
            Update(id,i=>i with{State=TransferState.Completed,StartRequested=false,Progress=100,Speed="—",Remaining="—",Bytes=new FileInfo(transfer.Destination).Length,Size=FormatBytes(new FileInfo(transfer.Destination).Length)});
            NotifyTransfer(id,false);
        }
        catch(OperationCanceledException) when(cts.IsCancellationRequested)
        {
            var target=requestedStops.GetValueOrDefault(id,TransferState.Paused);
            if(target==TransferState.Stopped){try{transfer.DiscardPartial();}catch(Exception e){Update(id,i=>i with{State=TransferState.Failed,Error=e.Message});target=TransferState.Failed;}}
            Update(id,i=>i with{State=target,StartRequested=false,Speed="—",Remaining="—",Progress=target==TransferState.Stopped?0:i.Progress});
        }
        catch(Exception e){Update(id,i=>i with{State=TransferState.Failed,StartRequested=false,Error=e.Message,Speed="—",Remaining="—"});NotifyTransfer(id,true);}
        finally{running.Remove(id);requestedStops.Remove(id);cts.Dispose();if(!closing){RefreshProgressWindow(id);UpdateTray();Pump();}}
    }
    void DeleteSelected()
    {
        if(selected is null||running.ContainsKey(selected.Id))return;
        if(transfers.TryGetValue(selected.Id,out var transfer)){try{transfer.DiscardPartial();}catch(Exception e){_ = Notice("Could not delete partial file",e.Message);return;}transfers.Remove(selected.Id);}
        items.Remove(selected);selected=null;SaveHistory();Refresh();
    }
    static string FormatBytes(long bytes)=>bytes>=1073741824?$"{bytes/1073741824.0:F2} GB":bytes>=1048576?$"{bytes/1048576.0:F2} MB":bytes>=1024?$"{bytes/1024.0:F1} KB":$"{bytes} B";
}
