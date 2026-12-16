using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    readonly Dictionary<Guid,TransferWindow> progressWindows=new();
    sealed record TransferWindow(Window Window,TextBlock Name,TextBlock State,TextBlock Speed,ProgressBar Progress,Button Resume,Button Pause,Button Stop);
    void ShowProgress(Guid id)
    {
        var item=items.FirstOrDefault(x=>x.Id==id);if(item is null)return;
        if(progressWindows.TryGetValue(id,out var existing)){existing.Window.Activate();return;}
        var win=new Window{Title="Lumen — Download progress"};
        win.AppWindow.Resize(new SizeInt32(500,300));
        var panel=new StackPanel{Spacing=14,Padding=new Thickness(20),Background=B("window"),RequestedTheme=theme.Current.Base=="dark"?ElementTheme.Dark:ElementTheme.Light};
        var name=T(item.Name,"text",18);name.TextWrapping=TextWrapping.Wrap;
        var state=T("");var speed=T("","mutedText");
        var progress=new ProgressBar{Minimum=0,Maximum=100,Foreground=B("accent"),Background=B("progressTrack")};
        var actions=Horizontal();
        var resume=Action("Resume",()=>ChangeTransferState(id,TransferState.Downloading),true);
        var pause=Action("Pause",()=>ChangeTransferState(id,TransferState.Paused));
        var stop=Action("Stop",()=>ChangeTransferState(id,TransferState.Stopped));
        actions.Children.Add(resume);actions.Children.Add(pause);actions.Children.Add(stop);
        foreach(var element in new UIElement[]{name,state,progress,speed,actions})panel.Children.Add(element);
        win.Content=panel;
        progressWindows.Add(id,new(win,name,state,speed,progress,resume,pause,stop));
        win.Closed+=(_,_)=>progressWindows.Remove(id);
        RefreshProgressWindow(id);win.Activate();
    }
    void RefreshProgressWindow(Guid id)
    {
        if(!progressWindows.TryGetValue(id,out var view))return;
        var item=items.FirstOrDefault(x=>x.Id==id);
        if(item is null){view.Window.Close();return;}
        view.State.Text=$"{item.State} · {item.Progress}% · {item.Size}";
        view.Speed.Text=$"{item.Speed}    |    Remaining: {item.Remaining}";
        view.Progress.Value=item.Progress;
        view.Progress.IsIndeterminate=item.State==TransferState.Downloading&&item.Size=="Unknown";
        var active=running.ContainsKey(id);
        view.Resume.IsEnabled=!active&&item.State!=TransferState.Completed;
        view.Pause.IsEnabled=active||item.State==TransferState.Queued;
        view.Stop.IsEnabled=item.State!=TransferState.Completed&&item.State!=TransferState.Stopped;
    }
    void CloseProgressWindows(){foreach(var view in progressWindows.Values.ToArray())view.Window.Close();}
}
