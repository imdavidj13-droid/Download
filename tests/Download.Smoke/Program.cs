using Download.Core;
using Download.Engine;
using System.Net;
using System.Net.Sockets;
using System.Text;
static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
var folder=Path.Combine(Path.GetTempPath(),"Download-smoke-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    var store=new SettingsStore(folder);
    var settings=new DownloadSettings{Destination=folder,MaxActive=4,RetryCount=0,IdleTimeoutSeconds=10,UseSystemProxy=false};
    store.Save(settings);
    Check(new SettingsStore(folder).Current==settings,"Settings round-trip failed.");
    try{store.Save(settings with{MaxActive=0});throw new Exception("Invalid settings accepted.");}catch(FormatException){}
    Check(new SettingsStore(folder).Current==settings,"Invalid settings modified stored settings.");
    var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
    try
    {
        var port=((IPEndPoint)listener.LocalEndpoint).Port;
        var payload=Encoding.UTF8.GetBytes("Download smoke test payload.");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var server=Task.Run(async()=>{
            using var peer=await listener.AcceptTcpClientAsync(timeout.Token);
            await using var stream=peer.GetStream();
            using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);
            while(!string.IsNullOrEmpty(await reader.ReadLineAsync(timeout.Token))){}
            var headers=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: "+payload.Length+"\r\nETag: \"smoke\"\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(headers,timeout.Token);await stream.WriteAsync(payload,timeout.Token);
        });
        var target=Path.Combine(folder,"test.bin");
        var transfer=new HttpTransfer(new Uri("http://127.0.0.1:"+port+"/test.bin"),target);
        await transfer.RunAsync(settings,_=>{},timeout.Token);await server;
        Check(File.ReadAllBytes(target).SequenceEqual(payload),"Downloaded bytes differ.");
        Check(!File.Exists(transfer.PartialPath),"Partial file remains after success.");
    }
    finally{listener.Stop();}
    Console.WriteLine("Settings and HTTP transfer smoke checks passed.");
}
finally{Directory.Delete(folder,true);}
