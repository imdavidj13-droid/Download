using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    async Task AdvancedSettings()
    {
        var original=preferences.Current;
        var folder=new TextBox{Header="Default download folder",Text=original.Destination};
        var browser=new CheckBox{Content="Allow Lumen browser integration",IsChecked=original.BrowserIntegration};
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
            var panel=new StackPanel{Spacing=12,Padding=new Thickness(12)};
            panel.Children.Add(T(name,"text",20));foreach(var el in elements)panel.Children.Add(el);pages[name]=panel;return panel;
        }
        TextBlock Info(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,Foreground=B("mutedText")};
        Page("General",startup,minimized,trayClose,auto,Info("Windows startup is opt-in. Exit Lumen from the tray to pause active transfers and close the process."));
        Page("Downloads",folder,category,resume,Info("Existing files are never overwritten. Verified partial files can be recovered after reopening Lumen."));
        Page("Connection",active,connections,timeout,retries,speed,proxy,Info("Parallel transfers require a file of at least 8 MiB and verified byte ranges. With a bandwidth cap, Lumen uses one connection. Custom proxies are planned."));
        var ffmpeg=new TextBox{Header="Path to trusted ffmpeg.exe",Text=original.FfmpegPath,PlaceholderText="Default: beside Download.exe"};
        var height=Number("Preferred maximum height (0 = best available)",original.PreferredHeight,0,8640);
        Page("Streaming media",ffmpeg,height,Info("Lumen downloads clear on-demand streams locally. Choose MP4 video or M4A audio when adding a stream. Paused streams restart from the beginning."));
        Page("Browser integration",browser,Info(BrowserStatus()),Info("Chrome and Edge development extensions require local native-host registration. Browser requests require desktop confirmation. Direct media sources can be detected automatically. Browser-specific detection preferences and exclusions are configured in the extension. Automatic interception is not enabled yet."));
        Page("Video and audio",Info("The Chromium extension detects direct video sources and HLS/DASH manifests. Stream assembly, quality selection and audio extraction are pending."));
        Page("Categories",Info("Automatic routing uses built-in file extension categories. Custom categories and paths are planned."));
        Page("Queues and scheduler",Info("The concurrency limit applies to active HTTP downloads. Use Scheduler to set a queued download’s priority and earliest start time. Schedules run while Lumen is open."));
        Page("Notifications",complete,errors,progress,Info("Windows notification settings may suppress tray alerts. Custom sounds are planned."));
        Page("Appearance",sidebar,inspector,card,themeButton);
        Page("Privacy and security",Info("HTTP(S) only, normal TLS validation, no automatic execution, no stored browser cookies. History retention and permission management are planned."));
        var reset=Action("Reset settings to defaults",()=>{var d=new DownloadSettings();ffmpeg.Text="";height.Value=0;browser.IsChecked=d.BrowserIntegration;startup.IsChecked=d.StartWithWindows;minimized.IsChecked=d.StartMinimized;trayClose.IsChecked=d.CloseToTray;complete.IsChecked=d.NotifyCompleted;errors.IsChecked=d.NotifyErrors;progress.IsChecked=d.ShowProgressOnStart;folder.Text=d.Destination;auto.IsChecked=d.StartImmediately;category.IsChecked=d.RouteCategories;resume.IsChecked=d.ResumePartial;proxy.IsChecked=d.UseSystemProxy;active.Value=d.MaxActive;connections.Value=d.ConnectionsPerFile;timeout.Value=d.IdleTimeoutSeconds;retries.Value=d.RetryCount;speed.Value=d.SpeedLimitKiB;sidebar.IsChecked=d.ShowSidebar;inspector.IsChecked=d.ShowInspector;card.IsChecked=d.Cards;});
        Page("Advanced",reset,Info("Settings are stored in "+preferences.Location),Info("Diagnostics and settings backup/import/export are planned."));
        Page("Updates",Info("Development preview. Updates and installation are not connected."));
        var grid=new Grid{Width=620,Height=420,ColumnSpacing=10};grid.ColumnDefinitions.Add(new(){Width=new GridLength(185)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        var list=new ListView{ItemsSource=pages.Keys.ToArray(),SelectedIndex=0};
        var body=new ScrollViewer{Content=pages["General"],VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        list.SelectionChanged+=(_,_)=>{if(list.SelectedItem is string s)body.Content=pages[s];};
        grid.Children.Add(list);Grid.SetColumn(body,1);grid.Children.Add(body);
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title="Settings",Content=grid,PrimaryButtonText="Apply",CloseButtonText="Cancel"};
        bool openTheme=false;
        themeButton.Click+=(_,_)=>{openTheme=true;dialog.Hide();};
        dialog.PrimaryButtonClick+=(_,e)=>
        {
            try
            {
                int Read(NumberBox n)=>double.IsFinite(n.Value)&&n.Value==Math.Truncate(n.Value)?checked((int)n.Value):throw new FormatException("Enter whole numbers within the displayed ranges.");
                var next=(original with{FfmpegPath=ffmpeg.Text.Trim(),PreferredHeight=Read(height),BrowserIntegration=browser.IsChecked==true,StartWithWindows=startup.IsChecked==true,StartMinimized=minimized.IsChecked==true,CloseToTray=trayClose.IsChecked==true,NotifyCompleted=complete.IsChecked==true,NotifyErrors=errors.IsChecked==true,ShowProgressOnStart=progress.IsChecked==true,Destination=folder.Text.Trim(),StartImmediately=auto.IsChecked==true,RouteCategories=category.IsChecked==true,ResumePartial=resume.IsChecked==true,UseSystemProxy=proxy.IsChecked==true,MaxActive=Read(active),ConnectionsPerFile=Read(connections),IdleTimeoutSeconds=Read(timeout),RetryCount=Read(retries),SpeedLimitKiB=Read(speed),ShowSidebar=sidebar.IsChecked==true,ShowInspector=inspector.IsChecked==true,Cards=card.IsChecked==true}).Validate();
                if(next.StartWithWindows!=original.StartWithWindows)SetStartupRegistration(next.StartWithWindows);
                try{preferences.Save(next);}catch{if(next.StartWithWindows!=original.StartWithWindows)SetStartupRegistration(original.StartWithWindows);throw;}
            }
            catch(Exception ex){e.Cancel=true;var p=pages["Downloads"];p.Children.Add(Info("Settings not saved: "+ex.Message));list.SelectedItem="Downloads";}
        };
        var result=await dialog.ShowAsync();
        if(openTheme){await Options();return;}
        if(result!=ContentDialogResult.Primary)return;
        showSidebar=preferences.Current.ShowSidebar;showInspector=preferences.Current.ShowInspector;cards=preferences.Current.Cards;BuildShell();
        Pump();
    }
}
