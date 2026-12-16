using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Windowing;
using Microsoft.Win32;
using WinRT.Interop;
namespace Download.Desktop;
public sealed partial class MainWindow
{
    TrayIcon? tray;
    bool exitAuthorized, exitInProgress, hidden;
    void InitializeLifecycle()
    {
        tray=new TrayIcon(WindowNative.GetWindowHandle(this),id=>DispatcherQueue.TryEnqueue(()=>TrayCommand(id)));
        AppWindow.Closing+=(sender,e)=>
        {
            if(exitAuthorized)return;
            e.Cancel=true;
            if(!exitInProgress&&preferences.Current.CloseToTray&&tray?.Available==true)HideToTray();
            else DispatcherQueue.TryEnqueue(()=>_=ExitGracefully());
        };
        Closed+=(_,_)=>{tray?.Dispose();CloseProgressWindows();};
        UpdateTray();
    }
    internal void ApplyStartupVisibility(bool startup)
    {
        App.Trace($"Startup {startup}, tray {tray?.Available}");
        if(startup&&preferences.Current.StartMinimized&&tray?.Available==true)HideToTray();
    }
    void HideToTray()
    {
        if(tray?.Available!=true)return;
        CloseProgressWindows();AppWindow.Hide();hidden=true;
    }
    internal void RestoreInstance(){if(!closing)ShowMain();}
    void ShowMain()
    {
        AppWindow.Show();hidden=false;
        if(AppWindow.Presenter is OverlappedPresenter presenter)presenter.Restore();
        Activate();Refresh();
    }
    void TrayCommand(int id)
    {
        if(closing||exitInProgress)return;
        switch(id)
        {
            case 1:ShowMain();break;
            case 2:ShowMain();_=AddUrl();break;
            case 3:PauseAll();break;
            case 4:ResumePaused();break;
            case 5:ShowMain();_=AdvancedSettings();break;
            case 6:_=ExitGracefully();break;
        }
    }
    void PauseAll()
    {
        foreach(var item in items.ToArray())
        {
            if(running.TryGetValue(item.Id,out var run)){requestedStops[item.Id]=TransferState.Paused;run.Cancel();}
            else if(item.State==TransferState.Queued&&item.StartRequested)
                Update(item.Id,x=>x with{State=TransferState.Paused,StartRequested=false});
        }
    }
    void ResumePaused()
    {
        foreach(var item in items.Where(x=>x.State==TransferState.Paused&&!running.ContainsKey(x.Id)).ToArray())
            Update(item.Id,x=>x with{State=TransferState.Queued,StartRequested=true,NotBefore=null,Error=null});
        Pump();
    }
    void UpdateTray()
    {
        tray?.SetStatus($"Lumen · {running.Count} active · {items.Count(x=>x.State==TransferState.Queued)} queued");
    }
    void NotifyTransfer(Guid id,bool failed)
    {
        if(closing||failed&&!preferences.Current.NotifyErrors||!failed&&!preferences.Current.NotifyCompleted)return;
        var item=items.FirstOrDefault(x=>x.Id==id);
        if(item is not null)tray?.Notify(failed?"Download failed":"Download complete",item.Name,failed,preferences.Current.Sound);
    }
    internal void RequestInstallerShutdown(){if(!exitInProgress)_=ExitGracefully();}
    async Task ExitGracefully()
    {
        if(exitInProgress)return;
        exitInProgress=true;closing=true;queueTimer?.Stop();browserDownloadWindow?.Close();
        foreach(var pair in running.ToArray()){requestedStops[pair.Key]=TransferState.Paused;pair.Value.Cancel();}
        // Keep the dispatcher alive until cancellation has flushed transfer checkpoints.
        while(running.Count>0)await Task.Delay(100);
        SaveHistory();exitAuthorized=true;Close();
    }
    static void SetStartupRegistration(bool enabled)
    {
        using var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if(key is null)throw new IOException("Windows startup settings are unavailable.");
        if(!enabled){key.DeleteValue("Lumen",false);return;}
        var exe=Environment.ProcessPath??throw new IOException("Executable path unavailable.");
        key.SetValue("Lumen",$"\"{exe}\" --startup",RegistryValueKind.String);
    }
}
