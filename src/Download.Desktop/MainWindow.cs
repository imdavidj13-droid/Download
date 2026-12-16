using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Download.Desktop;

public sealed partial class MainWindow : Window
{
    readonly ThemeManager theme = new();
    readonly List<DownloadItem> items = new();
    readonly SettingsStore preferences = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Download"));
    string filter = "All downloads", search = "", sort = "";
    bool ascending = true, showInspector, showSidebar, cards;
    DownloadItem? selected;
    Grid root = new();
    StackPanel rows = new(), details = new(), nav = new();

    public MainWindow()
    {
        Title = "Lumen";
        ExtendsContentIntoTitleBar=true;
        var area=DisplayArea.GetFromWindowId(AppWindow.Id,DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Resize(new SizeInt32(Math.Min(area.Width-40,1320),Math.Min(area.Height-40,840)));
        showInspector = preferences.Current.ShowInspector;
        showSidebar = preferences.Current.ShowSidebar;
        cards = preferences.Current.Cards;
        RestoreHistory();
        App.Trace($"Restored {items.Count} jobs, {historyError}");
        Closed += (_,_) => { closing=true; queueTimer?.Stop(); foreach(var run in running.Values) run.Cancel(); SaveHistory(); };
        selected = items.FirstOrDefault();
        BuildShell();
        InitializeLifecycle();
        InitializeBrowserBridge();
        InitializeQueueTimer();
    }
    SolidColorBrush B(string token) => theme.Brush(token);
    IEnumerable<DownloadItem> VisibleItems()
    {
        var subset=items.Where(i=>(filter=="All downloads"||i.Category==filter||i.State.ToString()==filter||"Queue · "+i.QueueName==filter)&&i.Name.Contains(search,StringComparison.OrdinalIgnoreCase));
        if(sort=="")return subset;
        Func<DownloadItem,IComparable> key=sort switch {"Size"=>i=>i.Bytes,"Progress"=>i=>i.Progress,"Status"=>i=>i.State.ToString(),_=>i=>i.Name};
        return ascending?subset.OrderBy(key):subset.OrderByDescending(key);
    }
    async Task Notice(string title,string message)
    {
        await new ContentDialog{XamlRoot=root.XamlRoot,Title=title,Content=message,CloseButtonText="OK"}.ShowAsync();
    }
    async Task Options()
    {
        var panel=new StackPanel{Spacing=10};
        panel.Children.Add(Headline("Themes and layout","\uE790"));
        var saved=theme.Saved();
        var choices=new[]{"Dark","Light","Follow Windows","Import and preview…","Export current theme…"}
            .Concat(saved.Select(path=>"Saved · "+Path.GetFileNameWithoutExtension(path)[6..])).ToArray();
        var choice=new ComboBox{ItemsSource=choices,SelectedIndex=theme.SystemMode?2:theme.Current.Base=="dark"?0:1};
        panel.Children.Add(choice);
        panel.Children.Add(T("Themes change appearance only.","mutedText",12));
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title="Appearance",Content=panel,PrimaryButtonText="Apply",CloseButtonText="Cancel"};
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
        try
        {
            if(choice.SelectedIndex==4){await ExportJson("Lumen-theme",theme.Json);return;}
            if(choice.SelectedIndex==2)theme.FollowSystem();
            else if(choice.SelectedIndex>=3)
            {
                string json;
                var savedPath=choice.SelectedIndex>=5?saved[choice.SelectedIndex-5]:null;
                if(savedPath!=null)json=File.ReadAllText(savedPath);
                else
                {
                    var picker=new FileOpenPicker();picker.FileTypeFilter.Add(".json");InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));
                    var file=await picker.PickSingleFileAsync();if(file is null)return;
                    if((await file.GetBasicPropertiesAsync()).Size>65536)throw new FormatException("Theme too large.");
                    json=await Windows.Storage.FileIO.ReadTextAsync(file);
                }
                var sample=theme.Parse(json);
                var preview=new StackPanel{Padding=new Thickness(16),Spacing=sample.Spacing,Background=ThemeManager.ColorBrush(sample.Palette["surface"])};
                preview.Children.Add(new TextBlock{Text="Movie.mp4 · 72%",FontFamily=new FontFamily(sample.Typeface),FontSize=sample.FontSize,Foreground=ThemeManager.ColorBrush(sample.Palette["text"])});
                preview.Children.Add(new ProgressBar{Value=72,Foreground=ThemeManager.ColorBrush(sample.Palette["accent"])});
                var result=await new ContentDialog{XamlRoot=root.XamlRoot,Title=sample.Name,Content=preview,PrimaryButtonText="Apply",SecondaryButtonText=savedPath==null?"":"Remove saved copy",CloseButtonText="Cancel"}.ShowAsync();
                if(result==ContentDialogResult.Secondary&&savedPath!=null)File.Delete(savedPath);
                if(result!=ContentDialogResult.Primary)return;
                theme.Import(json);
            }else theme.Select(choice.SelectedIndex==1?"light":"dark");
            showSidebar=theme.Current.SidebarVisible;showInspector=theme.Current.InspectorVisible;cards=theme.Current.DefaultView=="cards";preferences.Save(preferences.Current with{ShowSidebar=showSidebar,ShowInspector=showInspector,Cards=cards});CloseProgressWindows();BuildShell();
        }catch(Exception e){await Notice("Theme could not be applied",e.Message);}
    }
}
