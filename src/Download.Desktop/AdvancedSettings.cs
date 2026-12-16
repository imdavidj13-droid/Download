using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    async Task AdvancedSettings(string section="General")
    {
        var original=preferences.Current;
        var folder=new TextBox{Header="Default download folder",Text=original.Destination};
        var browser=new CheckBox{Content="Allow Lumen browser integration",IsChecked=original.BrowserIntegration};
        var skipBrowser=new CheckBox{Content="Start selected browser downloads without confirmation",IsChecked=original.SkipBrowserConfirmation};
        var remembered=new Dictionary<string,string>(original.CategoryDestinations,StringComparer.OrdinalIgnoreCase);
        var startup=new CheckBox{Content="Start Lumen when I sign in to Windows",IsChecked=original.StartWithWindows};
        var minimized=new CheckBox{Content="Start in the system tray when launched by Windows",IsChecked=original.StartMinimized};
        var trayClose=new CheckBox{Content="Keep downloading when the main window closes",IsChecked=original.CloseToTray};
        var complete=new CheckBox{Content="Notify when a download completes",IsChecked=original.NotifyCompleted};
        var errors=new CheckBox{Content="Notify when a download fails",IsChecked=original.NotifyErrors};
        var progress=new CheckBox{Content="Open a progress window when a download starts",IsChecked=original.ShowProgressOnStart};
        var auto=new CheckBox{Content="Start downloads immediately",IsChecked=original.StartImmediately};
        var category=new CheckBox{Content="Save files in category subfolders",IsChecked=original.RouteCategories};
        var resume=new CheckBox{Content="Resume verified partial downloads",IsChecked=original.ResumePartial};
        var proxy=new CheckBox{Content="Use Windows system proxy",IsChecked=original.UseSystemProxy};
        NumberBox Number(string label,int value,int min,int max)=>new(){Header=label,Value=value,Minimum=min,Maximum=max,SpinButtonPlacementMode=NumberBoxSpinButtonPlacementMode.Compact};
        var active=Number("Maximum simultaneous downloads",original.MaxActive,1,16);
        var connections=Number("Connections per file",original.ConnectionsPerFile,1,32);
        var timeout=Number("Idle timeout (seconds)",original.IdleTimeoutSeconds,5,600);
        var retries=Number("Automatic retries",original.RetryCount,0,10);
        var speed=Number("Speed limit per download (KiB/s; 0 = unlimited)",original.SpeedLimitKiB,0,1000000);
        var sidebar=new CheckBox{Content="Show navigation sidebar",IsChecked=showSidebar};
        var inspector=new CheckBox{Content="Show details panel",IsChecked=showInspector};
        var card=new CheckBox{Content="Default to card view",IsChecked=cards};
        var themeButton=Action("Theme manager",()=>{}); // handler assigned after dialog construction
        var pages=new Dictionary<string,StackPanel>();
        StackPanel Page(string name,params UIElement[] elements)
        {
            var panel=new StackPanel{Spacing=14,Padding=new Thickness(4,7,14,12)};
            panel.Children.Add(T(name,"text",18,600));panel.Children.Add(Line());foreach(var el in elements)panel.Children.Add(el);pages[name]=panel;return panel;
        }
        TextBlock Info(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,Foreground=B("mutedText")};
        var routes=new TextBox{Header="One category per line",AcceptsReturn=true,Text=original.CategoryRules,PlaceholderText=@"Books | epub,pdf | C:\Books"};
        var windows=new TextBox{Header="Daily queues · local 24-hour time",AcceptsReturn=true,Text=original.QueueRules,PlaceholderText="Overnight | 23:00 | 07:00 | 2"};
        var sounds=new CheckBox{Content="Play Windows notification sound",IsChecked=original.Sound};
        var duplicates=new CheckBox{Content="Skip duplicate sources with matching output",IsChecked=original.SkipDuplicates};
        var recover=new CheckBox{Content="Resume interrupted jobs after a crash",IsChecked=original.AutoRecover};
        var retention=Number("Keep completed history (days, 0 = forever)",original.RetentionDays,0,3650);
        Page("General",startup,minimized,trayClose,auto,Info("Windows startup is opt-in. Exit Lumen from the tray to pause active transfers and close the process."));
        Page("Downloads",folder,category,resume,recover,duplicates,Info("Existing files are never overwritten. Verified partial files can be recovered after reopening Lumen."));
        var globalSpeed=Number("Global bandwidth (KiB/s, 0 = unlimited)",original.GlobalKiB,0,1000000);
        var sites=new TextBox{Header="Website limits · one host=connections per line",AcceptsReturn=true,Text=string.Join("\n",original.SiteLimits.Select(x=>$"{x.Key}={x.Value}"))};
        var proxyAddress=new TextBox{Header="Override proxy URL (HTTP, HTTPS or SOCKS5)",Text=original.ProxyUrl};
        Page("Connection",active,connections,timeout,retries,speed,globalSpeed,sites,proxy,proxyAddress,Info("Parallel transfers require a file of at least 8 MiB and verified byte ranges. With a bandwidth cap, Lumen uses one connection."));
        var ffmpeg=new TextBox{Header="Path to trusted ffmpeg.exe",Text=original.FfmpegPath,PlaceholderText="Default: beside Download.exe"};
        var height=Number("Preferred maximum height (0 = best available)",original.PreferredHeight,0,8640);
        var audioOnly=new CheckBox{Content="Prefer M4A audio",IsChecked=original.AudioDefault};
        var copyAudio=new CheckBox{Content="Prefer original audio with AAC fallback",IsChecked=original.CopyAudio};
        Page("Video and audio",ffmpeg,height,audioOnly,copyAudio,Info("Lumen downloads clear on-demand streams locally. Choose MP4 video or M4A audio when adding a stream. Completed parts are checked on resume."));
        Page("Browser integration",browser,skipBrowser,Info(BrowserStatus()),Info("Optional: skip the information window when you explicitly select a browser download. Automatically intercepted browser downloads still require confirmation. Files are never automatically opened."),Info("Configure interception, video detection and exclusions in each installed extension."));

        var rememberedInfo=Info(remembered.Count==0?"No remembered category destinations.":string.Join("\n",remembered.Select(pair=>$"{pair.Key}: {pair.Value}")));
        void ClearRemembered(){remembered.Clear();rememberedInfo.Text="No remembered category destinations.";}
        Page("Categories",routes,Info("Name | extensions | absolute folder. Remembered destinations override category routes."),rememberedInfo,Action("Clear remembered destinations",ClearRemembered));
        Page("Queues and scheduler",windows,Info("Name | start | end | slots. Equal times allow starts all day. Existing transfers finish after the window closes. Assign downloads using Scheduler. Removing a queue holds its jobs until reassigned."));
        Page("Notifications",complete,errors,progress,sounds);
        Page("Appearance",sidebar,inspector,card,themeButton);
        Page("Privacy and security",retention,Info("Windows protects history for this account. Expired completed records are removed on startup. Files are retained. Browser credentials are never forwarded."));
        var reset=Action("Reset settings to defaults",()=>{var d=new DownloadSettings();ClearRemembered();skipBrowser.IsChecked=d.SkipBrowserConfirmation;routes.Text="";windows.Text="";retention.Value=0;duplicates.IsChecked=false;sounds.IsChecked=true;recover.IsChecked=true;globalSpeed.Value=0;sites.Text="";proxyAddress.Text="";audioOnly.IsChecked=false;copyAudio.IsChecked=true;ffmpeg.Text="";height.Value=0;browser.IsChecked=d.BrowserIntegration;startup.IsChecked=d.StartWithWindows;minimized.IsChecked=d.StartMinimized;trayClose.IsChecked=d.CloseToTray;complete.IsChecked=d.NotifyCompleted;errors.IsChecked=d.NotifyErrors;progress.IsChecked=d.ShowProgressOnStart;folder.Text=d.Destination;auto.IsChecked=d.StartImmediately;category.IsChecked=d.RouteCategories;resume.IsChecked=d.ResumePartial;proxy.IsChecked=d.UseSystemProxy;active.Value=d.MaxActive;connections.Value=d.ConnectionsPerFile;timeout.Value=d.IdleTimeoutSeconds;retries.Value=d.RetryCount;speed.Value=d.SpeedLimitKiB;sidebar.IsChecked=d.ShowSidebar;inspector.IsChecked=d.ShowInspector;card.IsChecked=d.Cards;});
        var backup=Action("Export saved settings",()=>{});
        var restore=Action("Import settings",()=>{});
        var updates=Action("Check GitHub Releases",()=>{});
        Page("Advanced",backup,restore,reset,Info($"Diagnostics · Lumen {BuildVersion} · {running.Count} running · {items.Count} records · FFmpeg {(File.Exists(original.FfmpegPath==""?Path.Combine(AppContext.BaseDirectory,"ffmpeg.exe"):original.FfmpegPath)?"found":"missing")}"),Info(historyError??history.Warning??"Local history available"),Info(preferences.Location));
        Page("Updates",Info("Installed version "+BuildVersion+". Manual checks include previews. Lumen never automatically runs updates."),updates);
        var grid=Columns(212,-1);
        grid.Width=Math.Clamp(root.ActualWidth-130,425,735);
        grid.Height=Math.Clamp(root.ActualHeight-230,260,490);
        grid.ColumnSpacing=18;
        var side=new StackPanel{Spacing=2,Padding=new Thickness(7)};
        var body=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var icons=new[]{"\uE713","\uE896","\uE774","\uE714","\uE71B","\uE8B7","\uE787","\uEA8F","\uE790","\uE72E","\uE9E9","\uE895"};
        void ShowSection(string key)
        {
            side.Children.Clear();
            int index=0;
            foreach(var title in pages.Keys)
            {
                var link=Tap(Pair(icons[index++],title,"text",13,title==key?"accent":"mutedText"),title,()=>ShowSection(title),title==key?"selection":null,10);
                link.HorizontalAlignment=HorizontalAlignment.Stretch;link.HorizontalContentAlignment=HorizontalAlignment.Left;link.Height=36;
                side.Children.Add(link);
            }
            body.Content=pages[key];body.ChangeView(null,0,null);
        }
        var area=new Border{Background=B("window"),CornerRadius=new CornerRadius(12),Child=new ScrollViewer{Content=side}};
        Put(grid,area);Put(grid,body,1);
        ShowSection(section);
        var dialog=Modal("Settings","\uE713",grid,"Apply changes");
        dialog.Resources["ContentDialogMaxWidth"]=grid.Width+60;
        Func<Task>? tool=null;
        backup.Click+=(_,_)=>{tool=()=>ExportJson("Lumen-settings",SettingsStore.Serialize(preferences.Current));dialog.Hide();};
        restore.Click+=(_,_)=>{tool=RestoreSettings;dialog.Hide();};
        updates.Click+=(_,_)=>{tool=CheckReleases;dialog.Hide();};
        bool openTheme=false;
        themeButton.Click+=(_,_)=>{openTheme=true;dialog.Hide();};
        dialog.PrimaryButtonClick+=(_,e)=>
        {
            try
            {
                int Read(NumberBox n)=>double.IsFinite(n.Value)&&n.Value==Math.Truncate(n.Value)?checked((int)n.Value):throw new FormatException("Enter whole numbers within the displayed ranges.");
                var limits=sites.Text.Split(new[]{'\r','\n'},StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
                    .Select(x=>x.Split('=',2,StringSplitOptions.TrimEntries)).ToDictionary(x=>x[0].ToLowerInvariant(),x=>x.Length==2&&int.TryParse(x[1],out var n)?n:0);
                var next=(original with{CategoryDestinations=remembered,SkipBrowserConfirmation=skipBrowser.IsChecked==true,CategoryRules=routes.Text,QueueRules=windows.Text,RetentionDays=Read(retention),SkipDuplicates=duplicates.IsChecked==true,AutoRecover=recover.IsChecked==true,Sound=sounds.IsChecked==true,SiteLimits=limits,ProxyUrl=proxyAddress.Text.Trim(),AudioDefault=audioOnly.IsChecked==true,CopyAudio=copyAudio.IsChecked==true,GlobalKiB=Read(globalSpeed),FfmpegPath=ffmpeg.Text.Trim(),PreferredHeight=Read(height),BrowserIntegration=browser.IsChecked==true,StartWithWindows=startup.IsChecked==true,StartMinimized=minimized.IsChecked==true,CloseToTray=trayClose.IsChecked==true,NotifyCompleted=complete.IsChecked==true,NotifyErrors=errors.IsChecked==true,ShowProgressOnStart=progress.IsChecked==true,Destination=folder.Text.Trim(),StartImmediately=auto.IsChecked==true,RouteCategories=category.IsChecked==true,ResumePartial=resume.IsChecked==true,UseSystemProxy=proxy.IsChecked==true,MaxActive=Read(active),ConnectionsPerFile=Read(connections),IdleTimeoutSeconds=Read(timeout),RetryCount=Read(retries),SpeedLimitKiB=Read(speed),ShowSidebar=sidebar.IsChecked==true,ShowInspector=inspector.IsChecked==true,Cards=card.IsChecked==true}).Validate();
                if(next.StartWithWindows!=original.StartWithWindows)SetStartupRegistration(next.StartWithWindows);
                try{preferences.Save(next);}catch{if(next.StartWithWindows!=original.StartWithWindows)SetStartupRegistration(original.StartWithWindows);throw;}
            }
            catch(Exception ex){e.Cancel=true;var p=pages["Downloads"];p.Children.Add(Info("Settings not saved: "+ex.Message));ShowSection("Downloads");}
        };
        var result=await dialog.ShowAsync();
        if(tool!=null){try{await tool();}catch(Exception e){await Notice("Settings",e.Message);}return;}
        if(openTheme){await Options();return;}
        if(result!=ContentDialogResult.Primary)return;
        showSidebar=preferences.Current.ShowSidebar;showInspector=preferences.Current.ShowInspector;cards=preferences.Current.Cards;BuildShell();
        Pump();
    }
}
