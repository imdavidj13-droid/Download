using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Download.Desktop;
public sealed partial class MainWindow
{
    static string BuildVersion=>typeof(MainWindow).Assembly.GetName().Version!.ToString(3);

    async Task PreviewFile(string path)
    {
        try
        {
            var file=await StorageFile.GetFileFromPathAsync(path);
            var panel=new StackPanel{Spacing=12};
            using var thumbnail=await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.SingleItem,420);
            if(thumbnail!=null)
            {
                var bitmap=new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
                await bitmap.SetSourceAsync(thumbnail);
                panel.Children.Add(new Image{Source=bitmap,MaxWidth=420,MaxHeight=250});
            }
            var props=await file.GetBasicPropertiesAsync();
            panel.Children.Add(T($"{file.DisplayType} · {FormatBytes((long)props.Size)} · {props.DateModified.ToLocalTime():g}"));
            if(file.ContentType.StartsWith("video/"))
            {
                var video=await file.Properties.GetVideoPropertiesAsync();
                panel.Children.Add(T($"{video.Width} × {video.Height} · {video.Duration:g}"));
            }
            else if(file.ContentType.StartsWith("audio/"))
            {
                var audio=await file.Properties.GetMusicPropertiesAsync();
                panel.Children.Add(T($"{audio.Artist} · {audio.Duration:g}"));
            }
            await new ContentDialog{Title=file.Name,Content=panel,XamlRoot=root.XamlRoot,CloseButtonText="Close"}.ShowAsync();
        }
        catch(Exception){await Notice("Preview unavailable","Windows could not read this file.");}
    }

    async Task ExportJson(string name,string content)
    {
        var picker=new FileSavePicker{SuggestedFileName=name};
        picker.FileTypeChoices.Add("JSON",new List<string>{".json"});
        InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));
        var file=await picker.PickSaveFileAsync();
        if(file!=null)await FileIO.WriteTextAsync(file,content);
    }

    async Task RestoreSettings()
    {
        var picker=new FileOpenPicker();
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));
        var file=await picker.PickSingleFileAsync();
        if(file==null)return;
        if((await file.GetBasicPropertiesAsync()).Size>65536)throw new FormatException("Settings file too large.");
        var current=preferences.Current;
        var value=SettingsStore.Parse(await FileIO.ReadTextAsync(file)) with
        {
            StartWithWindows=current.StartWithWindows,FfmpegPath=current.FfmpegPath,
            ProxyUrl=current.ProxyUrl,UseSystemProxy=current.UseSystemProxy,BrowserIntegration=current.BrowserIntegration,SkipBrowserConfirmation=current.SkipBrowserConfirmation
        };
        var prompt=new ContentDialog{XamlRoot=root.XamlRoot,Title="Import download settings?",
            Content=$"Default folder: {value.Destination}\nCustom routing: {value.CategoryRules}\nOnly import trusted files. Startup, browser confirmation, browser integration, proxy and FFmpeg settings stay unchanged.",
            PrimaryButtonText="Import",CloseButtonText="Cancel"};
        if(await prompt.ShowAsync()!=ContentDialogResult.Primary)return;
        preferences.Save(value);
        showSidebar=value.ShowSidebar;showInspector=value.ShowInspector;cards=value.Cards;
        BuildShell();Pump();
    }

    async Task CheckReleases()
    {
        using var client=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=4194304};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Lumen/"+BuildVersion);
        using var data=System.Text.Json.JsonDocument.Parse(await client.GetStringAsync("https://api.github.com/repos/imdavidj13-droid/Download/releases?per_page=20"));
        var versions=new List<Version>();
        foreach(var r in data.RootElement.EnumerateArray())
            if(!r.GetProperty("draft").GetBoolean()&&Version.TryParse(r.GetProperty("tag_name").GetString()?.TrimStart('v'),out var version)&&
               r.GetProperty("assets").EnumerateArray().Any(a=>a.GetProperty("name").GetString()=="LumenSetup.exe"))
                versions.Add(version);
        if(versions.Count==0){await Notice("Updates","No Windows releases found.");return;}
        var latest=versions.Max()!;
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title=latest>Version.Parse(BuildVersion)?"Update available":"Up to date",
            Content=$"Installed {BuildVersion} · Latest including previews {latest}",PrimaryButtonText="Open release",CloseButtonText="Close"};
        if(await dialog.ShowAsync()==ContentDialogResult.Primary)
            await Windows.System.Launcher.LaunchUriAsync(new Uri($"https://github.com/imdavidj13-droid/Download/releases/tag/v{latest}"));
    }
}
