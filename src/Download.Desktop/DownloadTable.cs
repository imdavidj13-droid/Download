using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;

namespace Download.Desktop;

public sealed partial class MainWindow
{
    void RefreshNavigation()
    {
        nav.Children.Clear();filters.Children.Clear();
        void Link(string label,string glyph,Action handler,bool selectedLink=false,int? count=null,string tone="text")
        {
            var content=Columns(24,-1,0);
            Put(content,Glyph(glyph,tone,16));
            Put(content,T(label,"text",roomy?15:13.5,selectedLink?(ushort)600:(ushort)400),1);
            if(count.HasValue)
                Put(content,new Border{Child=T(count.Value.ToString(),"text",12,600),CornerRadius=new CornerRadius(7),
                    Background=Wash(tone,Dark?(byte)50:(byte)30),Padding=new Thickness(8,1,8,2)},2);
            var button=Tap(content,label,handler,selectedLink?"selection":null);
            button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.MinHeight=roomy?37:32;
            nav.Children.Add(button);
        }
        void Heading(string text)
        {
            nav.Children.Add(Line());
            var t=T(text,"mutedText",11.5,600);t.CharacterSpacing=55;t.Margin=new Thickness(8,2,0,5);nav.Children.Add(t);
        }
        Link("Downloads","\uE80A",()=>SetFilter("All downloads"),filter=="All downloads");
        Link("Queues","\uE81C",()=>{SetFilter("Queued");_=QueueSettings();});
        Link("Scheduler","\uE787",()=>_=QueueSettings());
        Link("Categories","\uE8B7",()=>_=AdvancedSettings("Categories"));
        Link("Browser integration","\uE774",()=>_=AdvancedSettings("Browser integration"),tone:Hue("Downloading"));
        Heading("DOWNLOADS");
        foreach(var state in new[]{"All downloads","Downloading","Paused","Completed","Queued","Failed","Stopped"})
        {
            int count=items.Count(x=>state=="All downloads"||x.State.ToString()==state);
            if(state=="Stopped"&&count==0)continue;
            Link(state,state=="All downloads"?"\uE896":Symbol(state),()=>SetFilter(state),filter==state&&state!="All downloads",count,state=="All downloads"?"accent":Hue(state));
        }
        var queues=DownloadRules.Queues(preferences.Current.QueueRules);
        if(queues.Length>0)Heading("QUEUES");
        foreach(var queue in queues)
        {
            var key="Queue · "+queue.Name;
            Link(queue.Name,"\uE81C",()=>SetFilter(key),filter==key,items.Count(x=>x.QueueName==queue.Name),"accent");
        }
        Heading("CATEGORIES");
        foreach(var name in new[]{"All downloads"}.Concat(Categories).Concat(items.Select(i=>i.Category)).Distinct())
        {
            bool all=name=="All downloads",active=filter==name;
            if(!all)Link(name,Symbol(name),()=>SetFilter(name),active,items.Count(i=>i.Category==name),Hue(name));
            var key=all?"All":name;
            var tag=Tap(Pair(all?"\uECA5":Symbol(name),key,"text",roomy?14:13,active?"accent":Hue(name)),key,()=>SetFilter(name),active?"selection":"surface",roomy?13:10);
            tag.Height=roomy?45:38;tag.CornerRadius=new CornerRadius(13);
            if(active){tag.BorderThickness=new Thickness(1);tag.BorderBrush=B("accent");}
            filters.Children.Add(tag);
        }
    }
    Grid TableGrid()
    {
        var grid=Columns(28,-2.65,-.94,-1.58,-1.02,-1.06,106);
        grid.Padding=new Thickness(8,0,8,0);grid.ColumnSpacing=4;
        return grid;
    }
    Button Mark(bool active,string label,Action run)
    {
        var box=new Border{Width=16,Height=16,CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(1),
            BorderBrush=active?B("accent"):Wash("mutedText",145),Background=active?B("accent"):Wash("window",0)};
        if(active)box.Child=Glyph("\uE73E","onAccent",10);
        return Tap(box,label,run,null,4);
    }
    FrameworkElement Progress(DownloadItem item)
    {
        var content=Columns(-1,39);
        content.ColumnSpacing=6;
        string tone=item.State==TransferState.Downloading?"accent":Hue(item.State.ToString());
        var track=new Grid{Height=roomy?13:10,Background=B("progressTrack"),CornerRadius=new CornerRadius(6),VerticalAlignment=VerticalAlignment.Center};
        track.ColumnDefinitions.Add(new(){Width=new GridLength(item.Progress,GridUnitType.Star)});
        track.ColumnDefinitions.Add(new(){Width=new GridLength(100-item.Progress,GridUnitType.Star)});
        if(item.Progress>0)Put(track,new Border{Background=Blend(tone,Dark&&item.State==TransferState.Downloading?"#8E50F6":tone),CornerRadius=new CornerRadius(6)});
        Put(content,track);
        Put(content,T(item.Progress+"%","text",12.5,600),1);
        return content;
    }
    FrameworkElement Badge(DownloadItem item)
    {
        string state=item.State.ToString(),color=Hue(state);
        var pill=Horizontal(5);pill.HorizontalAlignment=HorizontalAlignment.Center;
        pill.Children.Add(Glyph(Symbol(state),color,12));pill.Children.Add(T(state,color,12,600));
        return new Border{Child=pill,Padding=new Thickness(4,5,4,5),CornerRadius=new CornerRadius(14),Background=Wash(color,Dark?(byte)37:(byte)25),VerticalAlignment=VerticalAlignment.Center};
    }
    readonly Dictionary<Guid,Action<DownloadItem>> rowUpdates=new();
    void RefreshRows()
    {
        var visible=VisibleItems().ToArray();
        rows.Children.Clear();rowUpdates.Clear();
        if(!cards)
        {
            var header=TableGrid();header.Height=roomy?49:41;header.Background=B("surface");header.CornerRadius=new CornerRadius(9,9,0,0);
            bool all=visible.Length>0&&visible.All(i=>marked.Contains(i.Id));
            Put(header,Mark(all,"Select all visible",()=>{
                marked.Clear();if(!all)foreach(var i in visible)marked.Add(i.Id);Refresh();
            }));
            int col=1;
            foreach(var label in new[]{"Name","Size","Progress","Speed","Time left","Status"})
            {
                var caption=T(label+(sort==label?(ascending?"  ↑":"  ↓"):""),"mutedText",12.5,600);
                if(label is "Speed" or "Time left")Put(header,caption,col++);
                else Put(header,Tap(caption,"Sort by "+label,()=>{ascending=sort!=label||!ascending;sort=label;Refresh();},null,0),col++);
            }
            rows.Children.Add(header);
        }
        if(visible.Length==0)
        {
            var empty=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,80,0,0),Spacing=14};
            empty.Children.Add(Glyph("\uE896","accent",34));
            empty.Children.Add(T(items.Count==0?"Your downloads will appear here":"No matching downloads","mutedText",16,500));
            empty.Children.Add(items.Count==0?Action("Add URL",()=>_=AddUrl(),true):Action("Show all",()=>{query.Text="";SetFilter("All downloads");}));
            rows.Children.Add(empty);
        }
        foreach(var job in visible)
        {
            bool active=selected?.Id==job.Id;
            var grid=TableGrid();grid.MinHeight=cards?76:roomy?65:theme.Current.Density=="compact"?55:65;
            grid.Background=active?B("selection"):Wash("surface",190);grid.CornerRadius=new CornerRadius(active||cards?9:0);
            grid.BorderThickness=new Thickness(0,0,0,1);grid.BorderBrush=B("border");
            Put(grid,Mark(marked.Contains(job.Id),"Select "+job.Name,()=>{
                if(!marked.Add(job.Id))marked.Remove(job.Id);
                selected=items.FirstOrDefault(x=>x.Id==job.Id);Refresh();
            }));
            var title=Columns(roomy?50:41,-1);Put(title,TypeIcon(job,roomy?36:32));
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            info.Children.Add(T(job.Name,"text",roomy?14:13.5,active?(ushort)600:(ushort)500));
            if(cards)info.Children.Add(T(job.QueueName+" · "+job.Category,"mutedText",12));
            Put(title,info,1);Put(grid,title,1);
            var size=T(job.Size,"text",roomy?14:12.5);
            var speed=T(job.Speed,"text",roomy?14:12.5);
            var eta=T(job.Media==null?job.Remaining:"—","mutedText",12.5);
            var meter=new Border{Child=Progress(job)};
            Put(grid,size,2);Put(grid,meter,3);Put(grid,speed,4);Put(grid,eta,5);Put(grid,Badge(job),6);
            var target=Tap(new Grid(),job.Name,()=>{selected=items.FirstOrDefault(x=>x.Id==job.Id);marked.Clear();marked.Add(job.Id);Refresh();},null,0);
            target.HorizontalAlignment=HorizontalAlignment.Stretch;target.VerticalAlignment=VerticalAlignment.Stretch;
            target.DoubleTapped+=(_,_)=>ShowProgress(job.Id);
            AutomationProperties.SetName(target,$"{job.Name}, {job.State}, {job.Progress}%");
            Grid.SetColumnSpan(target,6);Put(grid,target,1);
            int percent=job.Progress;
            rowUpdates[job.Id]=current=>{
                size.Text=current.Size;speed.Text=current.Speed;eta.Text=current.Media==null?current.Remaining:"—";
                if(percent==current.Progress)return;
                meter.Child=Progress(current);percent=current.Progress;
                AutomationProperties.SetName(target,$"{current.Name}, {current.State}, {percent}%");
            };
            rows.Children.Add(grid);
        }
    }
}
