using Download.Core;
using Download.Engine;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

static class BackgroundSmoke
{
    public static async Task Run(string executable)
    {
        if(!OperatingSystem.IsWindows()||Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||
           Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT")!="github-hosted")throw new InvalidOperationException("Hosted CI only.");
        var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Download");
        var store=new SettingsStore(data);
        var history=new DownloadHistory(data);
        if(File.Exists(store.Location)||File.Exists(history.Location))throw new IOException("Requires an empty CI profile.");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token=timeout.Token;
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        var url=$"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/test.bin";
        var destination=Path.Combine(data,"background.bin");
        var options=new DownloadSettings{UseSystemProxy=false,ConnectionsPerFile=1,ShowProgressOnStart=false,StartMinimized=true,IdleTimeoutSeconds=150,CloseToTray=true,NotifyCompleted=false};
        store.Save(options);
        history.Save([new DownloadItem("test.bin","Other","Unknown",0,"","",TransferState.Queued,url){StartRequested=true,Destination=destination}]);
        using var process=Process.Start(executable,"--startup")!;
        async Task WaitVisible(bool expected)
        {
            for(int i=0;i<60;i++)
            {
                await Task.Delay(250,token);
                process.Refresh();
                if(process.HasExited)throw new Exception("Desktop exited during tray test: "+process.ExitCode);
                if((process.MainWindowHandle!=IntPtr.Zero)==expected)return;
            }
            throw new Exception("Window visibility did not change to "+expected);
        }
        async Task Restore()
        {
            using var second=Process.Start(executable)!;
            await second.WaitForExitAsync(token);
            await WaitVisible(true);
        }
        try
        {
            var connecting=listener.AcceptTcpClientAsync(token).AsTask();
            var exited=process.WaitForExitAsync(token);
            await Task.WhenAny(connecting,exited,Task.Delay(25000,token));
            if(process.HasExited)throw new Exception($"Desktop exited before download: 0x{process.ExitCode:X8}");
            if(!connecting.IsCompleted)
            {
                Console.WriteLine($"Window {process.MainWindowHandle}, tray session {process.SessionId}");
                foreach(var item in new DownloadHistory(data).Load())Console.WriteLine($"Saved job {item.State} {item.Error}");
                throw new Exception("Transfer did not start within 25 seconds.");
            }
            using var peer=await connecting;
            using var stream=peer.GetStream();
            using var reader=new StreamReader(stream);
            while(await reader.ReadLineAsync(token) is {Length:>0}){}
            await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 10\r\nConnection: close\r\n\r\nfirst"),token);
            await WaitVisible(false);
            await Restore();
            if(!process.CloseMainWindow())throw new Exception("Close request failed.");
            await WaitVisible(false);
            await stream.WriteAsync(Encoding.ASCII.GetBytes("last!"),token);
            while(!File.Exists(destination))await Task.Delay(250,token);
            if(File.ReadAllText(destination)!="firstlast!")throw new Exception("Background bytes mismatch.");
            await Restore();
            Console.WriteLine("Verified startup mode, second launch, closing to tray and background download.");
        }
        finally
        {
            if(!process.HasExited){process.Kill(true);await process.WaitForExitAsync();}
        }
        var https=Path.Combine(data,"ffmpeg-license.txt");
        await new HttpTransfer(new Uri("https://raw.githubusercontent.com/FFmpeg/FFmpeg/n8.0.1/COPYING.LGPLv2.1"),https)
            .RunAsync(options,_=>{},token);
        if(!File.ReadAllText(https).Contains("GNU LESSER GENERAL PUBLIC LICENSE"))throw new Exception("HTTPS check failed.");
        Console.WriteLine("Verified HTTPS transfer with normal certificate validation.");
    }
}
