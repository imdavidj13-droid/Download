using Microsoft.UI.Xaml;
namespace Download.Desktop;
public partial class App : Application
{
    private MainWindow? window;
    private FileStream? instanceLock;
    EventWaitHandle? activation, installerShutdown;
    RegisteredWaitHandle? registration, shutdownRegistration;
    static string SignalName => @"Local\Lumen.Activate."+System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
    static string ShutdownName => @"Local\Lumen.Shutdown."+System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
    internal static void Trace(string text)
    {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true")return;
        try{File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Download","startup-diagnostic.log"),text+Environment.NewLine);}catch(IOException){}
    }
    public App()
    {
        Trace("App constructor");
        UnhandledException+=(_,e)=>Trace(e.Exception.ToString());
        AppDomain.CurrentDomain.UnhandledException+=(_,e)=>Trace(e.ExceptionObject.ToString()??"Unhandled exception");
        InitializeComponent();
    }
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
        Trace("Launching");
        try{window = new MainWindow();}
        catch(Exception e){Trace(e.ToString());throw;}
        Trace("Window ready");
        activation=new EventWaitHandle(false,EventResetMode.AutoReset,SignalName);
        registration=ThreadPool.RegisterWaitForSingleObject(activation,(_,_)=>window.DispatcherQueue.TryEnqueue(window.RestoreInstance),null,Timeout.Infinite,false);
        installerShutdown=new EventWaitHandle(false,EventResetMode.AutoReset,ShutdownName);
        shutdownRegistration=ThreadPool.RegisterWaitForSingleObject(installerShutdown,(_,_)=>window.DispatcherQueue.TryEnqueue(window.RequestInstallerShutdown),null,Timeout.Infinite,false);
        window.Closed+=(_,_)=>{registration?.Unregister(null);shutdownRegistration?.Unregister(null);activation?.Dispose();installerShutdown?.Dispose();instanceLock?.Dispose();Exit();};
        window.Activate();
        Trace("Activated");
        window.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>window.ApplyStartupVisibility(Environment.GetCommandLineArgs().Contains("--startup",StringComparer.OrdinalIgnoreCase)));
    }
}
