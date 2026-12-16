using Microsoft.UI.Xaml;
namespace Download.Desktop;
public partial class App : Application
{
    private MainWindow? window;
    private FileStream? instanceLock;
    EventWaitHandle? activation;
    RegisteredWaitHandle? registration;
    static string SignalName => @"Local\Lumen.Activate."+System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
    public App() { InitializeComponent(); }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Download");
        try
        {
            Directory.CreateDirectory(data);
            instanceLock=new FileStream(Path.Combine(data,"instance.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }
        catch(IOException)
        {
            if(EventWaitHandle.TryOpenExisting(SignalName,out var signal))
                using(signal)signal.Set();
            Exit();return;
        }
        catch(UnauthorizedAccessException) { Exit();return; }
        window = new MainWindow();
        activation=new EventWaitHandle(false,EventResetMode.AutoReset,SignalName);
        registration=ThreadPool.RegisterWaitForSingleObject(activation,(_,_)=>window.DispatcherQueue.TryEnqueue(window.RestoreInstance),null,Timeout.Infinite,false);
        window.Closed+=(_,_)=>{registration.Unregister(null);activation.Dispose();};
        window.Activate();
        window.ApplyStartupVisibility(Environment.GetCommandLineArgs().Contains("--startup",StringComparer.OrdinalIgnoreCase));
    }
}
