using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    readonly Dictionary<Guid,TransferWindow> progressWindows=new();
    sealed record TransferWindow(Window Window,TextBlock Name,TextBlock State,TextBlock Speed,TextBlock Detail,ProgressBar Progress,Button Resume,Button Pause,Button Stop);
    void ShowProgress(Guid id)
    {
        var item=items.FirstOrDefault(x=>x.Id==id);if(item is null)return;
        if(progressWindows.TryGetValue(id,out var existing)){existing.Window.Activate();return;}
        var win=new Window{Title="Lumen — Download progress"};
        win.AppWindow.Resize(new SizeInt32(530,344));
        win.AppWindow.TitleBar.BackgroundColor=B("window").Color;
        win.AppWindow.TitleBar.ForegroundColor=B("text").Color;
        var panel=new StackPanel{Spacing=14,Padding=new Thickness(20),Background=B("window"),RequestedTheme=theme.Current.Base=="dark"?ElementTheme.Dark:ElementTheme.Light};
        var name=T(item.Name,"text",17,600);name.TextWrapping=TextWrapping.Wrap;name.MaxLines=2;
        var state=T("");var speed=T("","mutedText");
        var progress=new ProgressBar{Minimum=0,Maximum=100,Foreground=B("accent"),Background=B("progressTrack")};
        var detail=T("","mutedText",12);
        detail.TextWrapping=TextWrapping.Wrap;detail.MaxLines=3;
        var actions=Horizontal();
        var resume=Tap(Pair("\uE768","Resume","onAccent"),"Resume",()=>ChangeTransferState(id,TransferState.Downloading),"accent",14);
        var pause=Tap(Pair("\uE769","Pause"),"Pause",()=>ChangeTransferState(id,TransferState.Paused),"raised",14);
        var stop=Tap(Pair("\uE71A","Stop","error"),"Stop",()=>ChangeTransferState(id,TransferState.Stopped),"raised",14);
        actions.Children.Add(resume);actions.Children.Add(pause);actions.Children.Add(stop);
        var header=Columns(56,-1);
        Put(header,TypeIcon(item,43));
        var text=new StackPanel{Spacing=3};
        text.Children.Add(name);text.Children.Add(state);Put(header,text,1);
        progress.Height=12;
        foreach(var element in new UIElement[]{header,progress,speed,detail,Line(),actions})panel.Children.Add(element);
        win.Content=panel;
        progressWindows.Add(id,new(win,name,state,speed,detail,progress,resume,pause,stop));
        win.Closed+=(_,_)=>progressWindows.Remove(id);
        RefreshProgressWindow(id);win.Activate();
    }
    void RefreshProgressWindow(Guid id)
    {
        if(!progressWindows.TryGetValue(id,out var view))return;
        var item=items.FirstOrDefault(x=>x.Id==id);
        if(item is null){view.Window.Close();return;}
        view.State.Text=$"{item.State} · {item.Progress}% · {item.Size}";
        var phase=item.Media!=null?"Parts":"Time left";
        view.Speed.Text=item.Remaining=="Exporting"?"Assembling local tracks…":$"{item.Speed}    ·    {phase} {item.Remaining}";
        view.Detail.Foreground=B(item.Error==null?"mutedText":"error");
        view.Detail.Text=item.Error??$"{item.QueueName} · {item.Priority} · {item.Destination}";
        view.Progress.Value=item.Progress;
        view.Progress.IsIndeterminate=item.State==TransferState.Downloading&&(item.Size=="Unknown"||item.Media==null&&item.Size.EndsWith(" +"));
        var active=running.ContainsKey(id);
        view.Resume.IsEnabled=!active&&item.State!=TransferState.Completed;
        view.Pause.IsEnabled=active||item.State==TransferState.Queued;
        view.Stop.IsEnabled=item.State!=TransferState.Completed&&item.State!=TransferState.Stopped;
    }
    void CloseProgressWindows(){foreach(var view in progressWindows.Values.ToArray())view.Window.Close();}
}
