using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace Download.Desktop;

public sealed partial class MainWindow
{
    readonly HashSet<Guid> marked=new();
    bool roomy;
    Grid workspace=new(),toolbar=new();
    StackPanel filters=new(),footer=new();
    FrameworkElement rail=null!,inspector=null!,brand=null!;
    ScrollViewer jobScroll=new();
    TextBox query=new();
    readonly Dictionary<Guid,double> rates=new();
    static readonly string[] Categories=["Videos","Documents","Software","Music","Archives","Images","Other"];
    void BuildShell()
    {
        roomy=false;
        root=new Grid{Background=B("window"),RequestedTheme=Dark?ElementTheme.Dark:ElementTheme.Light};
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        root.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        root.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var head=new Grid{Background=B("surface")};
        head.RowDefinitions.Add(new(){Height=new GridLength(27)});
        head.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var drag=new Border{Background=B("surface")};Put(head,drag);
        AppWindow.TitleBar.ButtonForegroundColor=B("text").Color;
        AppWindow.TitleBar.ButtonBackgroundColor=Microsoft.UI.Colors.Transparent;
        toolbar=Columns(210,-1,238);
        toolbar.Padding=new Thickness(18,0,18,10);
        brand=Brand();Put(toolbar,brand);
        var tools=Horizontal(4);
        var add=Tap(Pair("\uE710","Add URL","#FFFFFF",15),"Add URL",()=>_=AddUrl(),null,16);
        add.Height=45;add.CornerRadius=new CornerRadius(13,0,0,13);
        var more=Tap(Glyph("\uE70D","#FFFFFF",12),"More actions",()=>{});
        more.Height=45;more.CornerRadius=new CornerRadius(0,13,13,0);
        var menu=new MenuFlyout();
        void Entry(string title,Action click)
        {
            var item=new MenuFlyoutItem{Text=title};item.Click+=(_,_)=>click();menu.Items.Add(item);
        }
        Entry("Paste from clipboard",async ()=>{
            try
            {
                var data=Clipboard.GetContent();
                if(data.Contains(StandardDataFormats.Text))await AddUrl(await data.GetTextAsync());
                else await AddUrl();
            }catch(Exception e){await Notice("Clipboard unavailable",e.Message);}
        });
        Entry("Show progress",()=>{if(selected!=null)ShowProgress(selected.Id);});
        Entry(cards?"Use table view":"Use card view",()=>{cards=!cards;BuildShell();});
        Entry("Toggle sidebar",()=>{showSidebar=!showSidebar;BuildShell();});
        Entry("Toggle inspector",()=>{showInspector=!showInspector;BuildShell();});
        Entry("Manage themes",()=>_=Options());
        Entry("Clear completed",()=>{foreach(var i in items.Where(i=>i.State==TransferState.Completed))transfers.Remove(i.Id);
            items.RemoveAll(i=>i.State==TransferState.Completed);selected=items.FirstOrDefault();SaveHistory();Refresh();});
        Entry("Exit Lumen",()=>_=ExitGracefully());
        more.Flyout=menu;
        var primary=Horizontal(0);primary.Children.Add(add);primary.Children.Add(more);
        tools.Children.Add(new Border{Background=Blend("#9136DF","#9A54EF"),CornerRadius=new CornerRadius(13),Child=primary,Margin=new Thickness(0,0,10,0)});
        void Command(string icon,string title,Action click,string color="text")
        {
            var content=new StackPanel{Spacing=5};
            content.Children.Add(Glyph(icon,color,20));content.Children.Add(T(title,"text",12.5,500));
            var b=Tap(content,title,click,null,9);b.MinWidth=60;
            tools.Children.Add(b);
        }
        Command("\uE768","Resume",()=>ApplySelection(TransferState.Downloading));
        Command("\uE769","Pause",()=>ApplySelection(TransferState.Paused));
        Command("\uE71A","Stop",()=>ApplySelection(TransferState.Stopped));
        tools.Children.Add(Divider());
        Command("\uE74D","Delete",()=>_=DeleteJobs(),"error");
        Command("\uE787","Scheduler",()=>_=QueueSettings(),"accent");
        Command("\uE713","Options",()=>_=AdvancedSettings(),"accent");
        Put(toolbar,Across(tools),1);
        var searchArea=Columns(30,-1);searchArea.Padding=new Thickness(6,0,0,0);
        Put(searchArea,Glyph("\uE721","mutedText",15));
        query=new TextBox{PlaceholderText="Search downloads…",Text=search,BorderThickness=new Thickness(0),Background=Wash("window",0),Foreground=B("text"),FontSize=13};
        AutomationProperties.SetName(query,"Search downloads");
        query.TextChanged+=(_,_)=>{search=query.Text;Refresh();};
        Put(searchArea,query,1);
        Put(toolbar,new Border{Child=searchArea,CornerRadius=new CornerRadius(14),Background=B("raised"),VerticalAlignment=VerticalAlignment.Center,
            BorderThickness=new Thickness(1),BorderBrush=B("border"),Margin=new Thickness(8,0,0,0)},2);
        Put(head,toolbar,0,1);Put(root,head);
        workspace=Columns(202,-1,310);workspace.ColumnSpacing=theme.Current.Spacing+4;
        workspace.Margin=new Thickness(12,12,12,12);
        nav=new StackPanel{Spacing=2,Padding=new Thickness(10,12,10,12)};
        rail=new Border{Child=new ScrollViewer{Content=nav},Background=B("surface"),CornerRadius=new CornerRadius(12)};
        Put(workspace,rail);
        var center=new Grid{RowSpacing=10};
        center.RowDefinitions.Add(new(){Height=GridLength.Auto});
        center.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});
        filters=Horizontal(7);Put(center,Across(filters));
        rows=new StackPanel{Spacing=cards?6:0,MinWidth=629};
        jobScroll=new ScrollViewer{Content=rows,HorizontalScrollMode=ScrollMode.Enabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        Put(center,jobScroll,0,1);Put(workspace,center,1);
        details=new StackPanel{Spacing=6,Padding=new Thickness(15)};
        inspector=new Border{Background=B("surface"),CornerRadius=new CornerRadius(12),Child=new ScrollViewer{Content=details}};
        Put(workspace,inspector,2);Put(root,workspace,0,1);
        footer=Horizontal(14);
        Put(root,new Border{Child=Across(footer),Background=B("surface"),Padding=new Thickness(18,8,18,8)},0,2);
        root.SizeChanged+=(_,e)=>{
            Fit(e.NewSize.Width);
            bool next=e.NewSize.Width>=1400&&e.NewSize.Height>=880;
            if(roomy==next)return;
            roomy=next;
            tools.Spacing=roomy?17:4;
            foreach(var command in tools.Children.OfType<Button>())command.MinWidth=roomy?78:60;
            add.Width=roomy?147:double.NaN;
            more.Width=roomy?42:double.NaN;
            toolbar.Padding=new Thickness(18,roomy?8:0,18,roomy?17:10);
            workspace.Margin=new Thickness(12,roomy?18:12,12,roomy?16:12);
            footer.Spacing=roomy?32:14;
            details.Spacing=roomy?10:6;
            Refresh();
        };
        Content=root;SetTitleBar(drag);Fit(root.ActualWidth);Refresh();
    }
    static ScrollViewer Across(UIElement content)=>new(){Content=content,HorizontalScrollMode=ScrollMode.Enabled,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollMode=ScrollMode.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
    void Fit(double width)
    {
        var sidebar=showSidebar&&width>=895;
        var info=showInspector&&width>=(sidebar?1170:980);
        rail.Visibility=sidebar?Visibility.Visible:Visibility.Collapsed;
        inspector.Visibility=info?Visibility.Visible:Visibility.Collapsed;
        workspace.ColumnDefinitions[0].Width=new GridLength(sidebar?Math.Clamp(width*.157,196,250):0);
        workspace.ColumnDefinitions[2].Width=new GridLength(info?Math.Clamp(width*.247,275,395):0);
        toolbar.ColumnDefinitions[0].Width=new GridLength(width<930?0:Math.Clamp(width*.17,213,274));
        brand.Visibility=width<930?Visibility.Collapsed:Visibility.Visible;
        toolbar.ColumnDefinitions[2].Width=new GridLength(Math.Clamp(width*(width<1150?.185:.211),145,345));
    }
    void SetFilter(string key){filter=key;marked.Clear();selected=VisibleItems().FirstOrDefault();Refresh();jobScroll.ChangeView(null,0,null);}
    DownloadItem[] Targets()=>marked.Count>0?items.Where(i=>marked.Contains(i.Id)).ToArray():selected==null?[]:[selected];
    void ApplySelection(TransferState state)
    {
        foreach(var job in Targets())ChangeTransferState(job.Id,state);
    }
    async Task DeleteJobs()
    {
        var jobs=Targets();
        if(jobs.Length==0)return;
        if(jobs.Any(i=>running.ContainsKey(i.Id))){await Notice("Download in progress","Pause the selected downloads before removing them.");return;}
        var prompt=new ContentDialog{XamlRoot=root.XamlRoot,Title="Remove downloads?",Content=$"Remove {jobs.Length} from history and discard partial files? Completed files stay on disk.",PrimaryButtonText="Remove",CloseButtonText="Cancel"};
        if(await prompt.ShowAsync()!=ContentDialogResult.Primary)return;
        foreach(var job in jobs){selected=job;DeleteSelected();}
        marked.Clear();selected=VisibleItems().FirstOrDefault();Refresh();
    }
    void Refresh()
    {
        var visibleIds=VisibleItems().Select(x=>x.Id).ToHashSet();
        marked.IntersectWith(visibleIds);
        if(selected!=null&&!visibleIds.Contains(selected.Id))selected=VisibleItems().FirstOrDefault();
        RefreshNavigation();RefreshRows();RefreshInspector();RefreshFooter();
    }
    void RefreshFooter()
    {
        footer.Children.Clear();
        var live=items.Where(i=>i.State==TransferState.Downloading).ToArray();
        bool connected=preferences.Current.BrowserIntegration&&DateTimeOffset.UtcNow-lastBrowserContact<TimeSpan.FromMinutes(2);
        footer.Children.Add(Pair(connected?"\uE73E":"\uE774",historyError??BrowserStatus(),"text",12.5,historyError!=null?"error":connected?"success":"accent"));
        footer.Children.Add(Divider());
        footer.Children.Add(Pair("\uE968",$"{live.Length} active downloads","text",12.5,"accent"));
        footer.Children.Add(Pair("\uE896",FormatBytes((long)live.Sum(x=>rates.GetValueOrDefault(x.Id)))+"/s total","text",12.5,Hue("Downloading")));
        footer.Children.Add(Divider());
        footer.Children.Add(Pair("\uE8B7",preferences.Current.Destination,"mutedText",12.5));
        footer.Children.Add(T($"{items.Count} items  ·  {FormatBytes(items.Sum(x=>x.Bytes))}","mutedText",12.5));
        UpdateTray();
    }
}
