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
    string filter = "All downloads", search = "", sort = "Name";
    bool ascending = true, showInspector, showSidebar, cards;
    DownloadItem? selected;
    Grid root = new();
    StackPanel rows = new(), details = new(), nav = new();
    TextBlock status = new();
    public MainWindow()
    {
        Title = "Lumen";
        AppWindow.Resize(new SizeInt32(1120,690));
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
    TextBlock T(string text, string token="text", double? size=null) => new() { Text=text, FontFamily=new FontFamily(theme.Current.Typeface), Foreground=B(token), FontSize=size??theme.Current.FontSize, VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis };
    Button Action(string text, Action run, bool primary=false)
    {
        var button = new Button { Content=text, FontFamily=new FontFamily(theme.Current.Typeface), Background=B(primary?"accent":"raised"), Foreground=B(primary?"onAccent":"text"), BorderBrush=B("border"), CornerRadius=new CornerRadius(theme.Current.CornerRadius), Padding=new Thickness(10,6,10,6), FontSize=theme.Current.FontSize };
        button.Click += (_,_)=>run();
        return button;
    }
    StackPanel Horizontal(double spacing=8) => new() { Orientation=Orientation.Horizontal, Spacing=spacing };
    Border Panel(UIElement content, string token="surface") => new() { Child=content, Background=B(token), BorderBrush=B("border"), BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(theme.Current.CornerRadius), Padding=new Thickness(10) };
    void BuildShell()
    {
        root = new Grid { Background=B("window"), RequestedTheme=theme.Current.Base=="dark"?ElementTheme.Dark:ElementTheme.Light };
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        root.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var top = new StackPanel { Spacing=theme.Current.Spacing, Padding=new Thickness(12) };
        var toolbar = new CommandBar { Background=B("surface"), DefaultLabelPosition=CommandBarDefaultLabelPosition.Right };
        void Cmd(string label, Action action) { var b = new AppBarButton { Label=label, Foreground=B("text") }; b.Click+=(_,_)=>action(); toolbar.PrimaryCommands.Add(b); }
        Cmd("+ Add URL",()=>_ = AddUrl()); Cmd("Resume",()=>ChangeState(TransferState.Downloading)); Cmd("Pause",()=>ChangeState(TransferState.Paused)); Cmd("Stop",()=>ChangeState(TransferState.Stopped)); Cmd("Delete",DeleteSelected); Cmd("Clear completed",()=>{foreach(var i in items.Where(i=>i.State==TransferState.Completed).ToArray()) transfers.Remove(i.Id); items.RemoveAll(i=>i.State==TransferState.Completed); selected=null; SaveHistory(); Refresh();}); Cmd("Options",()=>_ = AdvancedSettings()); Cmd("Progress",()=>{if(selected is not null)ShowProgress(selected.Id);}); Cmd("Exit",()=>_ = ExitGracefully()); Cmd("Scheduler",()=>_ = QueueSettings()); Cmd("Queues",()=>{SetFilter("Queued");_ = QueueSettings();});
        var bar = new Grid();
        bar.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        bar.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        bar.Children.Add(toolbar);
        var box = new TextBox { PlaceholderText="Search downloads", Text=search, Width=210, Background=B("raised"), Foreground=B("text"), BorderBrush=B("border") };
        AutomationProperties.SetName(box,"Search downloads");
        box.TextChanged+=(_,_)=>{search=box.Text;Refresh();};
        Grid.SetColumn(box,1); bar.Children.Add(box);top.Children.Add(bar);
        var switches=Horizontal();switches.Children.Add(Action("Navigation",()=>{showSidebar=!showSidebar;BuildShell();}));
        switches.Children.Add(Action("Details",()=>{showInspector=!showInspector;BuildShell();}));
        switches.Children.Add(Action(cards?"Table view":"Card view",()=>{cards=!cards;BuildShell();}));
        switches.Children.Add(T("HTTP(S)  ·  HLS  ·  DASH","mutedText",12));top.Children.Add(switches);root.Children.Add(top);
        var workspace=new Grid { ColumnSpacing=8, Margin=new Thickness(12,0,12,8) };
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(showSidebar?180:0)});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(showInspector?245:0)});
        nav=new StackPanel{Spacing=4};
        if(showSidebar){var np=Panel(new ScrollViewer{Content=nav});workspace.Children.Add(np);}
        var center=new StackPanel{Spacing=8};
        var filters=Horizontal(5);
        foreach(var name in new[]{"All downloads","Videos","Documents","Software","Music","Archives","Images","Other"}.Concat(items.Select(i=>i.Category)).Distinct())
        {var key=name;filters.Children.Add(Action(name=="All downloads"?"All":name,()=>SetFilter(key),filter==key));}
        center.Children.Add(new ScrollViewer{Content=filters,HorizontalScrollMode=ScrollMode.Enabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollMode=ScrollMode.Disabled});
        rows=new StackPanel{Spacing=cards?6:1};
        var list=new Grid();list.RowDefinitions.Add(new(){Height=GridLength.Auto});list.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        list.Children.Add(center);
        var scroll=new ScrollViewer{Content=rows,HorizontalScrollMode=ScrollMode.Enabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetRow(scroll,1);list.Children.Add(scroll);Grid.SetColumn(list,1);workspace.Children.Add(list);
        details=new StackPanel{Spacing=10};
        if(showInspector){var dp=Panel(new ScrollViewer{Content=details});Grid.SetColumn(dp,2);workspace.Children.Add(dp);}
        Grid.SetRow(workspace,1);root.Children.Add(workspace);
        status=T("","mutedText",12);
        var footer=Panel(status);Grid.SetRow(footer,2);root.Children.Add(footer);
        Content=root;Refresh();
    }
    void SetFilter(string value){filter=value;Refresh();}
    IEnumerable<DownloadItem> VisibleItems()
    {
        var subset=items.Where(i=>(filter=="All downloads"||i.Category==filter||i.State.ToString()==filter)&&i.Name.Contains(search,StringComparison.OrdinalIgnoreCase));
        Func<DownloadItem,IComparable> key=sort switch {"Size"=>i=>i.Bytes,"Progress"=>i=>i.Progress,"Status"=>i=>i.State.ToString(),_=>i=>i.Name};
        return ascending?subset.OrderBy(key):subset.OrderByDescending(key);
    }
    void Refresh()
    {
        nav.Children.Clear();
        foreach(var name in new[]{"All downloads","Downloading","Paused","Completed","Queued","Stopped","Failed","Videos","Music","Documents","Software","Archives","Images","Other"}.Concat(items.Select(i=>i.Category)).Distinct())
        {
            var key=name;var count=items.Count(i=>key=="All downloads"||i.Category==key||i.State.ToString()==key);
            var b=Action($"{name}   {count}",()=>SetFilter(key),filter==key);b.HorizontalAlignment=HorizontalAlignment.Stretch;nav.Children.Add(b);
        }
        rows.Children.Clear();
        if(!cards)
        {
            var header=TableGrid();
            foreach(var (label,col) in new[]{("Name",0),("Size",1),("Progress",2),("Speed",3),("ETA / parts",4),("Status",5)})
            {
                var title=label;FrameworkElement control=label is "Speed" or "ETA / parts"?T(label,"mutedText",12):Action(label+(sort==label?(ascending?" ↑":" ↓"):""),()=>{if(sort==title)ascending=!ascending;else{sort=title;ascending=true;}Refresh();});
                Grid.SetColumn(control,col);header.Children.Add(control);
            }rows.Children.Add(header);
        }
        foreach(var item in VisibleItems())
        {
            var row=cards?new Grid{Padding=new Thickness(10),MinHeight=70}:TableGrid();
            if(cards)
            {
                var content=new StackPanel{Spacing=5};content.Children.Add(T(item.Name));content.Children.Add(T($"{item.Size} · {item.State} · {item.Progress}% · {item.Speed}","mutedText"));content.Children.Add(Progress(item));row.Children.Add(content);
            }else{
                var values=new FrameworkElement[]{T(item.Name),T(item.Size),Progress(item),T(item.Speed,"mutedText"),T(item.Remaining,"mutedText"),T(item.State.ToString(),item.State==TransferState.Completed?"success":item.State==TransferState.Paused?"warning":"text",12)};
                for(int i=0;i<values.Length;i++){Grid.SetColumn(values[i],i);row.Children.Add(values[i]);}
            }
            var button=new Button{Content=row,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(0),Background=B(item==selected?"selection":"surface"),Foreground=B("text"),BorderThickness=new Thickness(0),CornerRadius=new CornerRadius(cards?theme.Current.CornerRadius:0)};
            ToolTipService.SetToolTip(button,item.Error??item.Name);
            AutomationProperties.SetName(button,$"{item.Name}, {item.State}, {item.Progress}%");button.Click+=(_,_)=>{selected=item;Refresh();};button.DoubleTapped+=(_,_)=>ShowProgress(item.Id);rows.Children.Add(button);
        }
        details.Children.Clear();details.Children.Add(T("File details","text",18));
        if(selected is { } s)
        {
            details.Children.Add(new TextBlock{Text=s.Name,TextWrapping=TextWrapping.Wrap,FontSize=16,Foreground=B("text")});
            details.Children.Add(Progress(s));
            foreach(var value in new[]{("Status",s.State.ToString()),("Size",s.Size),("Speed",s.Speed),(s.Media==null?"Time left":"Stream",s.Remaining),("Queue",s.QueueName),("Category",s.Category),("Priority",s.Priority.ToString()),("Scheduled",s.NotBefore?.ToLocalTime().ToString("g")??"Not scheduled"),("Source",string.IsNullOrEmpty(s.Source)?"Not available":Uri.TryCreate(s.Source,UriKind.Absolute,out var address)?address.Host:"Unavailable")})
            {details.Children.Add(T(value.Item1,"mutedText",12));details.Children.Add(new TextBlock{Text=value.Item2,TextWrapping=TextWrapping.Wrap,Foreground=B("text")});}
            if(s.Destination is not null) details.Children.Add(new TextBlock{Text=s.Destination,TextWrapping=TextWrapping.Wrap,Foreground=B("text")});
            if(s.Error is not null) details.Children.Add(new TextBlock{Text=s.Error,TextWrapping=TextWrapping.Wrap,Foreground=B("error")});
            if(s.Media is {} media)details.Children.Add(T(media.AudioOnly?"M4A audio":media.Height>0?$"MP4 · {media.Height}p":"MP4 video"));
            if(s.State==TransferState.Completed&&s.Destination is string file&&File.Exists(file))
            {
                details.Children.Add(Action("Preview",()=>_=PreviewFile(file)));
            }
        }else details.Children.Add(T("Select a download","mutedText"));
        UpdateTray();
        status.Text=historyError??$"{BrowserStatus()}   |   HTTP preview   |   {items.Count(i=>i.State==TransferState.Downloading)} active   ·   {items.Count(i=>i.State==TransferState.Completed)} completed";
    }
    Grid TableGrid()
    {
        var g=new Grid{MinWidth=620,Padding=new Thickness(8,4,8,4),MinHeight=theme.Current.Density=="compact"?36:48,ColumnSpacing=8};
        foreach(var w in new[]{220,75,105,80,70,92})g.ColumnDefinitions.Add(new(){Width=new GridLength(w,w==220?GridUnitType.Star:GridUnitType.Pixel)});
        return g;
    }
    FrameworkElement Progress(DownloadItem i)
    {
        var panel=Horizontal(5);
        panel.Children.Add(new ProgressBar{Minimum=0,Maximum=100,Value=i.Progress,Width=62,Foreground=B("accent"),Background=B("progressTrack"),VerticalAlignment=VerticalAlignment.Center});
        panel.Children.Add(T($"{i.Progress}%","mutedText",12));return panel;
    }
    async Task Notice(string title,string message)
    {
        await new ContentDialog{XamlRoot=root.XamlRoot,Title=title,Content=message,CloseButtonText="OK"}.ShowAsync();
    }
    async Task Options()
    {
        var panel=new StackPanel{Spacing=10};
        panel.Children.Add(T("Appearance"));
        var saved=theme.Saved();
        var choices=new[]{"Dark","Light","Follow Windows","Import and preview…","Export current theme…"}
            .Concat(saved.Select(path=>"Saved · "+Path.GetFileNameWithoutExtension(path)[6..])).ToArray();
        var choice=new ComboBox{ItemsSource=choices,SelectedIndex=theme.SystemMode?2:theme.Current.Base=="dark"?0:1};
        panel.Children.Add(choice);
        panel.Children.Add(T("Themes change appearance only.","mutedText",12));
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title="Settings",Content=panel,PrimaryButtonText="Apply",CloseButtonText="Cancel"};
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
