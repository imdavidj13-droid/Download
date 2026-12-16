// Copied only into the CI review build. The installer never includes this driver.
using Download.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.Security.Cryptography;
namespace Download.Desktop;

public sealed partial class MainWindow
{
    static async Task Snapshot(FrameworkElement view,string name)
    {
        await Task.Delay(650);
        view.UpdateLayout();
        var bitmap=new RenderTargetBitmap();
        await bitmap.RenderAsync(view);
        var pixels=await bitmap.GetPixelsAsync();
        CryptographicBuffer.CopyToByteArray(pixels,out var bytes);
        if(bitmap.PixelWidth<100||bytes.Distinct().Count()<20)throw new Exception("Empty render: "+name);
        using var output=new InMemoryRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,output);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,(uint)bitmap.PixelWidth,(uint)bitmap.PixelHeight,96,96,bytes);
        await encoder.FlushAsync();
        output.Seek(0);
        using var reader=new DataReader(output.GetInputStreamAt(0));
        var png=new byte[checked((int)output.Size)];
        await reader.LoadAsync((uint)png.Length);
        reader.ReadBytes(png);
        File.WriteAllBytes(Path.Combine(Environment.GetEnvironmentVariable("LUMEN_REVIEW")!,name+".png"),png);
    }
    async Task ReviewDialog(Task open,string name)
    {
        await Task.Delay(900);
        var popup=VisualTreeHelper.GetOpenPopupsForXamlRoot(root.XamlRoot).Select(p=>p.Child).OfType<FrameworkElement>().MaxBy(p=>p.ActualHeight*p.ActualWidth)!;
        await Snapshot(popup,name);
        ContentDialog? Find(DependencyObject node)
        {
            if(node is ContentDialog dialog)return dialog;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                if(Find(VisualTreeHelper.GetChild(node,i)) is {} found)return found;
            return null;
        }
        Find(popup)?.Hide();
        await open.WaitAsync(TimeSpan.FromSeconds(4));
    }
    async Task ReviewButtonStates(string basis)
    {
        var button=Action("Start download",()=>{},true);
        var host=new Window{Title="Lumen button review"};
        host.AppWindow.Resize(new Windows.Graphics.SizeInt32(360,180));
        var panel=new StackPanel{Padding=new Thickness(24),Background=B("window"),RequestedTheme=Dark?ElementTheme.Dark:ElementTheme.Light};
        panel.Children.Add(button);host.Content=panel;
        try
        {
            host.Activate();await Task.Delay(250);
            button.ApplyTemplate();
            var hover=(SolidColorBrush)button.Resources["ButtonBackgroundPointerOver"];
            var pressed=(SolidColorBrush)button.Resources["ButtonBackgroundPressed"];
            var accent=B("accent").Color;
            if(hover.Color==accent||pressed.Color==hover.Color||hover.Color==Windows.UI.Color.FromArgb(255,255,255,255))
                throw new Exception("Invalid accent button states in "+basis);
            if(!VisualStateManager.GoToState(button,"PointerOver",false))throw new Exception("Button hover state unavailable.");
            await Snapshot(panel,"Lumen-Button-Hover-"+basis);
            if(!VisualStateManager.GoToState(button,"Pressed",false))throw new Exception("Button pressed state unavailable.");
            await Snapshot(panel,"Lumen-Button-Pressed-"+basis);
        }
        finally{host.Close();}
    }
    internal async void RunReview()
    {
        try
        {
            if(Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted"||items.Count>0)throw new Exception("Expected fresh hosted runner.");
            queueTimer?.Stop();
            await Task.Delay(800);
            root.Width=1586;root.Height=990;
            items.AddRange(SampleDownloads.Create());
            items[0]=items[0] with{Name="Space_Documentary_4K.mp4",Size="2.43 GB",Speed="46.2 MB/s",Remaining="853 / 1,254",Source="https://example.org/space.m3u8",Media=new MediaSelection(0,2160,12500000,false)};
            items.Add(new("Windows11_24H2.iso","Software","6.8 GB",0,"—","—",TransferState.Queued,"https://example.org/windows.iso"));
            rates[items[0].Id]=46.2*1048576;rates[items[1].Id]=12.1*1048576;
            for(int i=0;i<items.Count;i++)items[i]=items[i] with{Bytes=(long)(double.Parse(items[i].Size.Split(' ')[0],System.Globalization.CultureInfo.InvariantCulture)*(items[i].Size.EndsWith("GB")?1073741824:items[i].Size.EndsWith("MB")?1048576:1024)),Destination=Path.Combine(@"D:\Downloads",items[i].Category,items[i].Name)};
            selected=items[0];
            marked.Add(selected.Id);Refresh();
            await Snapshot(root,"Lumen-Dark");
            await ReviewButtonStates("Dark");
            root.Width=double.NaN;root.Height=double.NaN;
            ShowProgress(selected.Id);
            await Snapshot((FrameworkElement)progressWindows[selected.Id].Window.Content,"Lumen-Progress");
            CloseProgressWindows();
            await ReviewDialog(AdvancedSettings(),"Lumen-Settings");
            await ReviewDialog(AddUrl(),"Lumen-Add");
            theme.Select("light");BuildShell();root.Width=1440;root.Height=900;
            await Snapshot(root,"Lumen-Light");
            await ReviewButtonStates("Light");
            root.Width=1024;root.Height=740;
            await Snapshot(root,"Lumen-Compact");
            Environment.Exit(0);
        }
        catch(Exception e){App.Trace(e.ToString());Environment.Exit(1);}
    }
}
