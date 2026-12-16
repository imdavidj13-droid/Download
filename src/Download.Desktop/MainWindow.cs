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

public sealed class MainWindow : Window
{
    readonly ThemeManager theme = new();
    readonly List<DownloadItem> items = SampleDownloads.Create().ToList();
    string filter = "All downloads", search = "", sort = "Name";
    bool ascending = true, showInspector, showSidebar, cards;
    DownloadItem? selected;
    Grid root = new();
    StackPanel rows = new(), details = new(), nav = new();
    TextBlock status = new();
    public MainWindow()
    {
        Title = "Download";
        AppWindow.Resize(new SizeInt32(1120,690));
        showInspector = theme.Current.InspectorVisible;
        showSidebar = theme.Current.SidebarVisible;
        cards = theme.Current.DefaultView == "cards";
        selected = items.FirstOrDefault();
        BuildShell();
    }
    SolidColorBrush B(string token) => theme.Brush(token);
    TextBlock T(string text, string token="text", double? size=null) => new() { Text=text, Foreground=B(token), FontSize=size??theme.Current.FontSize, VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis };
    Button Action(string text, Action run, bool primary=false)
    {
        var button = new Button { Content=text, Background=B(primary?"accent":"raised"), Foreground=B(primary?"onAccent":"text"), BorderBrush=B("border"), CornerRadius=new CornerRadius(theme.Current.CornerRadius), Padding=new Thickness(10,6,10,6), FontSize=theme.Current.FontSize };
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
        var top = new StackPanel { Spacing=8, Padding=new Thickness(12) };
        var toolbar = new CommandBar { Background=B("surface"), DefaultLabelPosition=CommandBarDefaultLabelPosition.Right };
        void Cmd(string label, Action action) { var b = new AppBarButton { Label=label, Foreground=B("text") }; b.Click+=(_,_)=>action(); toolbar.PrimaryCommands.Add(b); }
        Cmd("+ Add URL",()=>_ = AddUrl()); Cmd("Resume",()=>ChangeState(TransferState.Downloading)); Cmd("Pause",()=>ChangeState(TransferState.Paused)); Cmd("Stop",()=>ChangeState(TransferState.Stopped)); Cmd("Delete",DeleteSelected); Cmd("Clear completed",()=>{items.RemoveAll(i=>i.State==TransferState.Completed); selected=null; Refresh();}); Cmd("Options",()=>_ = Options()); Cmd("Scheduler",()=>_ = Notice("Scheduler","Scheduling is not connected in D1.")); Cmd("Queues",()=>SetFilter("Queued"));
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
        switches.Children.Add(T("Development preview · sample data","mutedText",12));top.Children.Add(switches);root.Children.Add(top);
        var workspace=new Grid { ColumnSpacing=8, Margin=new Thickness(12,0,12,8) };
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(showSidebar?180:0)});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        workspace.ColumnDefinitions.Add(new(){Width=new GridLength(showInspector?245:0)});
        nav=new StackPanel{Spacing=4};
        if(showSidebar){var np=Panel(new ScrollViewer{Content=nav});workspace.Children.Add(np);}
        var center=new StackPanel{Spacing=8};
        var filters=Horizontal(5);
        foreach(var name in new[]{"All downloads","Videos","Documents","Software","Music","Archives","Images"})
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
    IEnumerable<DownloadItem> Visible()
    {
        var subset=items.Where(i=>(filter=="All downloads"||i.Category==filter||i.State.ToString()==filter)&&i.Name.Contains(search,StringComparison.OrdinalIgnoreCase));
        Func<DownloadItem,IComparable> key=sort switch {"Size"=>i=>i.Size,"Progress"=>i=>i.Progress,"Status"=>i=>i.State.ToString(),_=>i=>i.Name};
        return ascending?subset.OrderBy(key):subset.OrderByDescending(key);
    }
    void Refresh()
    {
        nav.Children.Clear();
        foreach(var name in new[]{"All downloads","Downloading","Paused","Completed","Queued","Stopped","Videos","Music","Documents","Software","Archives","Images"})
        {
            var key=name;var count=items.Count(i=>key=="All downloads"||i.Category==key||i.State.ToString()==key);
            var b=Action($"{name}   {count}",()=>SetFilter(key),filter==key);b.HorizontalAlignment=HorizontalAlignment.Stretch;nav.Children.Add(b);
        }
        rows.Children.Clear();
        if(!cards)
        {
            var header=TableGrid();
            foreach(var (label,col) in new[]{("Name",0),("Size",1),("Progress",2),("Speed",3),("Time left",4),("Status",5)})
            {
                var title=label;UIElement control=label is "Speed" or "Time left"?T(label,"mutedText",12):Action(label+(sort==label?(ascending?" ↑":" ↓"):""),()=>{if(sort==title)ascending=!ascending;else{sort=title;ascending=true;}Refresh();});
                Grid.SetColumn(control,col);header.Children.Add(control);
            }rows.Children.Add(header);
        }
        foreach(var item in Visible())
        {
            var row=cards?new Grid{Padding=new Thickness(10),MinHeight=70}:TableGrid();
            if(cards)
            {
                var content=new StackPanel{Spacing=5};content.Children.Add(T(item.Name));content.Children.Add(T($"{item.Size} · {item.State} · {item.Progress}% · {item.Speed}","mutedText"));content.Children.Add(Progress(item));row.Children.Add(content);
            }else{
                var values=new UIElement[]{T(item.Name),T(item.Size),Progress(item),T(item.Speed,"mutedText"),T(item.Remaining,"mutedText"),T(item.State.ToString(),item.State==TransferState.Completed?"success":item.State==TransferState.Paused?"warning":"text",12)};
                for(int i=0;i<values.Length;i++){Grid.SetColumn(values[i],i);row.Children.Add(values[i]);}
            }
            var button=new Button{Content=row,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(0),Background=B(item==selected?"selection":"surface"),Foreground=B("text"),BorderThickness=new Thickness(0),CornerRadius=new CornerRadius(cards?theme.Current.CornerRadius:0)};
            AutomationProperties.SetName(button,item.Name);button.Click+=(_,_)=>{selected=item;Refresh();};rows.Children.Add(button);
        }
        details.Children.Clear();details.Children.Add(T("File details","text",18));
        if(selected is { } s)
        {
            details.Children.Add(new TextBlock{Text=s.Name,TextWrapping=TextWrapping.Wrap,FontSize=16,Foreground=B("text")});
            details.Children.Add(Progress(s));
            foreach(var value in new[]{("Status",s.State.ToString()),("Size",s.Size),("Speed",s.Speed),("Time left",s.Remaining),("Category",s.Category),("Source",string.IsNullOrEmpty(s.Source)?"Not available":s.Source)})
            {details.Children.Add(T(value.Item1,"mutedText",12));details.Children.Add(new TextBlock{Text=value.Item2,TextWrapping=TextWrapping.Wrap,Foreground=B("text")});}
            details.Children.Add(T("Media preview not connected","mutedText",12));
        }else details.Children.Add(T("Select a download","mutedText"));
        status.Text=$"Browser integration: not connected   |   DEMO   |   {items.Count(i=>i.State==TransferState.Downloading)} active   ·   {items.Count(i=>i.State==TransferState.Completed)} completed";
    }
    Grid TableGrid()
    {
        var g=new Grid{MinWidth=620,Padding=new Thickness(8,4,8,4),MinHeight=theme.Current.Density=="compact"?36:48,ColumnSpacing=8};
        foreach(var w in new[]{220,75,105,80,70,92})g.ColumnDefinitions.Add(new(){Width=new GridLength(w,w==220?GridUnitType.Star:GridUnitType.Pixel)});
        return g;
    }
    UIElement Progress(DownloadItem i)
    {
        var panel=Horizontal(5);
        panel.Children.Add(new ProgressBar{Minimum=0,Maximum=100,Value=i.Progress,Width=62,Foreground=B("accent"),Background=B("progressTrack"),VerticalAlignment=VerticalAlignment.Center});
        panel.Children.Add(T($"{i.Progress}%","mutedText",12));return panel;
    }
    void ChangeState(TransferState state)
    {
        if(selected is null||selected.State==TransferState.Completed)return;
        var index=items.IndexOf(selected);if(index<0)return;
        selected=selected with{State=state,Speed="—",Remaining="—"};items[index]=selected;Refresh();
    }
    void DeleteSelected(){if(selected is null)return;items.Remove(selected);selected=null;Refresh();}
    async Task Notice(string title,string message)
    {
        await new ContentDialog{XamlRoot=root.XamlRoot,Title=title,Content=message,CloseButtonText="OK"}.ShowAsync();
    }
    async Task AddUrl()
    {
        var input=new TextBox{PlaceholderText="https://example.com/file.zip"};
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title="Add URL (preview)",Content=input,PrimaryButtonText="Add to preview",CloseButtonText="Cancel"};
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
        if(!Uri.TryCreate(input.Text,UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")){await Notice("Invalid URL","Enter an HTTP or HTTPS URL.");return;}
        var name=Path.GetFileName(uri.AbsolutePath);if(string.IsNullOrWhiteSpace(name))name=uri.Host;
        selected=new DownloadItem(name,"Other","Unknown",0,"—","—",TransferState.Queued,uri.AbsoluteUri);items.Insert(0,selected);filter="All downloads";Refresh();
    }
    async Task Options()
    {
        var panel=new StackPanel{Spacing=10};
        panel.Children.Add(T("Appearance"));
        var choice=new ComboBox{ItemsSource=new[]{"Dark","Light","Import JSON theme"},SelectedIndex=theme.Current.Base=="dark"?0:1};
        panel.Children.Add(choice);
        panel.Children.Add(T("Themes change appearance only.","mutedText",12));
        var dialog=new ContentDialog{XamlRoot=root.XamlRoot,Title="Settings",Content=panel,PrimaryButtonText="Apply",CloseButtonText="Cancel"};
        if(await dialog.ShowAsync()!=ContentDialogResult.Primary)return;
        try
        {
            if(choice.SelectedIndex==2)
            {
                var picker=new FileOpenPicker();picker.FileTypeFilter.Add(".json");InitializeWithWindow.Initialize(picker,WindowNative.GetWindowHandle(this));
                var file=await picker.PickSingleFileAsync();if(file is null)return;
                if((await file.GetBasicPropertiesAsync()).Size>65536)throw new FormatException("Theme too large.");
                theme.Apply(await Windows.Storage.FileIO.ReadTextAsync(file));
            }else theme.Select(choice.SelectedIndex==1?"light":"dark");
            showSidebar=theme.Current.SidebarVisible;showInspector=theme.Current.InspectorVisible;cards=theme.Current.DefaultView=="cards";BuildShell();
        }catch(Exception e){await Notice("Theme could not be applied",e.Message);}
    }
}
