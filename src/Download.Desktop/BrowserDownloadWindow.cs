using Download.Core;
using Download.Engine;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using WinRT.Interop;
namespace Download.Desktop;

public sealed partial class MainWindow
{
    Window? browserDownloadWindow;
    static string CleanDownloadName(string? proposed,string fallback,string? extension)
    {
        var raw=string.IsNullOrWhiteSpace(proposed)?fallback:proposed;
        var invalid=Path.GetInvalidFileNameChars();
        var name=new string(raw.Select(c=>invalid.Contains(c)||char.IsControl(c)||c=='/'||c=='\\'?'_':c).ToArray()).Trim(' ','.');
        if(name.Length>140)name=name[..140].TrimEnd(' ','.');
        if(string.IsNullOrWhiteSpace(name))name="download";
        if(extension!=null&&!name.EndsWith(extension,StringComparison.OrdinalIgnoreCase))name+=extension;
        var stem=Path.GetFileNameWithoutExtension(name).Split('.')[0];
        if(System.Text.RegularExpressions.Regex.IsMatch(stem,@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))name="download-"+name;
        return name;
    }
    static bool IsBrowserStream(BrowserRequest request,Uri uri)=>request.Stream||Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() is ".m3u8" or ".mpd";
    static MediaSelection SelectBrowserMedia(MediaChoice[] choices,BrowserQuality? picked,DownloadSettings settings)
    {
        var index=picked?.Index??(settings.PreferredHeight==0?0:Array.FindIndex(choices,x=>x.Height<=settings.PreferredHeight));
        if(index<0&&picked==null)index=choices.Length-1;
        if(index<0||index>=choices.Length||picked!=null&&(choices[index].Height!=picked.Height||choices[index].Rate!=picked.Rate))
            throw new InvalidOperationException("The selected stream changed. Choose the video again in your browser.");
        var choice=choices[index];
        return new(index,choice.Height,choice.Rate,picked==null&&settings.AudioDefault);
    }
    async Task<bool> QueueBrowserImmediately(BrowserRequest request,CancellationToken token)
    {
        var uri=new Uri(request.Url!);
        var settings=preferences.Current;
        MediaSelection? media=null;
        var stream=IsBrowserStream(request,uri);
        if(stream)media=SelectBrowserMedia(await MediaManifest.Read(uri,settings,token),request.Quality,settings);
        var name=CleanDownloadName(request.Filename,stream?"Video":SafeName(uri),null);
        if(media!=null)name=Path.ChangeExtension(name,media.AudioOnly?".m4a":".mp4");
        if(!preferences.Current.BrowserIntegration||closing)return false;
        return QueueDownload(uri,name,media,null,null,true,token,fromBrowser:true);
    }
    async Task<bool> BrowserDownloadDialog(BrowserRequest request,CancellationToken deadline)
    {
        var uri=new Uri(request.Url!);
        var settings=preferences.Current;
        bool stream=IsBrowserStream(request,uri);
        var win=new Window{Title="Lumen — Download information"};
        browserDownloadWindow=win;
        win.AppWindow.Resize(new SizeInt32(620,565));
        win.AppWindow.TitleBar.BackgroundColor=B("window").Color;
        win.AppWindow.TitleBar.ForegroundColor=B("text").Color;
        if(win.AppWindow.Presenter is OverlappedPresenter presenter){presenter.IsAlwaysOnTop=true;presenter.IsMaximizable=false;}
        var completion=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool accepted=false,closed=false,busy=false;
        using var windowLifetime=CancellationTokenSource.CreateLinkedTokenSource(deadline,browserLifetime?.Token??CancellationToken.None);
        win.Closed+=(_,_)=>{closed=true;windowLifetime.Cancel();browserDownloadWindow=null;completion.TrySetResult(accepted);};
        var panel=new StackPanel{Spacing=12,Padding=new Thickness(22),Background=B("window"),RequestedTheme=theme.Current.Base=="dark"?ElementTheme.Dark:ElementTheme.Light};
        var heading=T(stream?"Download video":"Download file","text",21,600);
        panel.Children.Add(heading);
        var metadata=T(uri.Host,"mutedText",13);metadata.TextWrapping=TextWrapping.Wrap;panel.Children.Add(metadata);
        var leaf=stream?"Video":SafeName(uri);
        var name=new TextBox{Header="Filename",Text=CleanDownloadName(request.Filename,leaf,stream?".mp4":null),MaxLength=144};
        panel.Children.Add(name);
        var quality=new ComboBox{Header="Video quality",HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=false};
        var output=new ComboBox{Header="Format",ItemsSource=new[]{"MP4 video","M4A audio only"},SelectedIndex=request.Quality!=null?0:settings.AudioDefault?1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
        if(stream){var mediaRow=Columns(-1,-1);Put(mediaRow,quality);Put(mediaRow,output,1);panel.Children.Add(mediaRow);}
        var rule=DownloadRules.Categories(settings.CategoryRules).FirstOrDefault(r=>r.Types.Contains(Path.GetExtension(name.Text).TrimStart('.').ToLowerInvariant()));
        var initialCategory=rule?.Name??Category(name.Text);
        var categories=new[]{"Videos","Music","Documents","Software","Archives","Images","Other"}.Concat(DownloadRules.Categories(settings.CategoryRules).Select(r=>r.Name)).Distinct().ToArray();
        var category=new ComboBox{Header="Category",ItemsSource=categories,SelectedItem=initialCategory,HorizontalAlignment=HorizontalAlignment.Stretch};
        panel.Children.Add(category);
        var folder=new TextBox{Header="Save to",Text=settings.FolderForCategory(initialCategory)};
        var destination=Columns(-1,0);Put(destination,folder);
        var browse=Tap(Glyph("\uE8B7","accent"),"Choose destination",async ()=>{
            try{var picker=new Windows.Storage.Pickers.FolderPicker();picker.FileTypeFilter.Add("*");InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(win));var picked=await picker.PickSingleFolderAsync();if(!closed&&picked!=null)folder.Text=picked.Path;}catch{}
        },"raised");
        Put(destination,browse,1);panel.Children.Add(destination);
        var remember=new CheckBox{Content="Remember this destination for the selected category"};
        panel.Children.Add(remember);
        category.SelectionChanged+=(_,_)=>{if(category.SelectedItem is string chosen){folder.Text=preferences.Current.FolderForCategory(chosen);remember.IsChecked=false;}};
        var message=T(stream?"Checking available media tracks…":"Ready to download.","mutedText",13);message.TextWrapping=TextWrapping.Wrap;panel.Children.Add(message);
        panel.Children.Add(Line());
        var actions=Horizontal();actions.HorizontalAlignment=HorizontalAlignment.Right;
        Button? start=null,later=null;
        MediaChoice[] choices=[];
        async Task Submit(bool immediate)
        {
            if(busy||closed)return;
            busy=true;start!.IsEnabled=false;later!.IsEnabled=false;
            try
            {
                deadline.ThrowIfCancellationRequested();
                MediaSelection? media=null;
                if(stream)
                {
                    var index=quality.SelectedIndex;
                    if(index<0||index>=choices.Length)throw new FormatException("Choose a supported quality.");
                    var choice=choices[index];
                    media=new(index,choice.Height,choice.Rate,output.SelectedIndex==1);
                }
                var filename=CleanDownloadName(name.Text,leaf,null);
                if(stream)filename=Path.ChangeExtension(filename,media!.AudioOnly?".m4a":".mp4");
                if(Path.GetFileNameWithoutExtension(filename).Length==0)throw new FormatException("Enter a filename.");
                if(remember.IsChecked==true&&category.SelectedItem is string chosen)preferences.Save(preferences.Current.RememberCategory(chosen,folder.Text.Trim()));
                accepted=QueueDownload(uri,filename,media,folder.Text.Trim(),category.SelectedItem as string,immediate,deadline,fromBrowser:true);
                if(!closed)win.Close();
            }
            catch(Exception ex){if(!closed){message.Text=ex.Message;message.Foreground=B("error");start!.IsEnabled=true;later!.IsEnabled=true;}}
            finally{busy=false;}
            await Task.CompletedTask;
        }
        actions.Children.Add(Action("Cancel",()=>win.Close()));
        later=Action("Download later",()=>_=Submit(false));
        start=Tap(Pair("\uE896","Start download","onAccent"),"Start download",()=>_=Submit(true),"accent");
        later.IsEnabled=start.IsEnabled=!stream;
        actions.Children.Add(later);actions.Children.Add(start);panel.Children.Add(actions);
        win.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        using var expiry=deadline.Register(()=>DispatcherQueue.TryEnqueue(()=>{if(!closed)win.Close();}));
        win.Activate();
        if(stream)
        {
            try
            {
                using var load=CancellationTokenSource.CreateLinkedTokenSource(windowLifetime.Token);
                load.CancelAfter(TimeSpan.FromSeconds(30));
                choices=await MediaManifest.Read(uri,settings,load.Token);
                if(!closed)
                {
                    var picked=request.Quality;
                    var index=SelectBrowserMedia(choices,picked,settings).Index;
                    quality.ItemsSource=choices.Select(x=>x.Label).ToArray();quality.SelectedIndex=index;quality.IsEnabled=true;
                    void Describe(){var choice=choices[quality.SelectedIndex];message.Text=choice.Audio!=null?"Separate audio track detected · will be combined with video.":choice.ExpectedAudio?"Audio is expected in this stream and will be required in the export.":"Audio, if present in the selected stream, will be preserved.";message.Foreground=B("mutedText");}
                    quality.SelectionChanged+=(_,_)=>{if(quality.SelectedIndex>=0)Describe();};Describe();
                    if(picked?.Seconds is double seconds&&seconds>0)metadata.Text+=" · "+TimeSpan.FromSeconds(Math.Min(seconds,864000)).ToString(@"hh\:mm\:ss");
                    if(picked?.EstimatedBytes is long bytes&&bytes>0)metadata.Text+=" · approx. "+FormatBytes(bytes);
                    start.IsEnabled=later.IsEnabled=true;
                }
            }
            catch(Exception ex){if(!closed){message.Text=ex.Message;message.Foreground=B("error");}}
        }
        return await completion.Task;
    }
}
