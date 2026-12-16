using Microsoft.UI.Xaml;
namespace Download.Desktop;
public partial class App : Application
{
    private MainWindow? window;
    private FileStream? instanceLock;
    public App() { InitializeComponent(); }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Download");
        try
        {
            Directory.CreateDirectory(data);
            instanceLock=new FileStream(Path.Combine(data,"instance.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        }
        catch(IOException) { Exit();return; }
        catch(UnauthorizedAccessException) { Exit();return; }
        window = new MainWindow();
        window.Activate();
        window.ApplyStartupVisibility(Environment.GetCommandLineArgs().Contains("--startup",StringComparer.OrdinalIgnoreCase));
    }
}
