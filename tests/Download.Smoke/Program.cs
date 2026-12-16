using Download.Core;
using Download.Engine;
using System.Net;
using System.Net.Sockets;
using System.Text;
if(args.Length==2&&args[0]=="--background-ci"){await BackgroundSmoke.Run(args[1]);return;}
static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
var folder=Path.Combine(Path.GetTempPath(),"Download-smoke-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    var store=new SettingsStore(folder);
    var settings=new DownloadSettings{Destination=folder,MaxActive=4,ConnectionsPerFile=1,RetryCount=0,IdleTimeoutSeconds=10,UseSystemProxy=false};
    var window=DownloadRules.Queues("Night | 23:00 | 06:00 | 2").Single();
    Check(window.Includes(new TimeOnly(0,30))&&!window.Includes(new TimeOnly(6,0)),"Overnight queue mismatch.");
    Check(DownloadRules.Categories("Books | pdf,epub | "+folder).Single().Types.Contains("pdf"),"Custom category failed.");
    var books=Path.Combine(folder,"books");
    var savedRoute=Path.Combine(folder,"saved-videos");
    var routing=settings with{RouteCategories=true,CategoryRules="Books | pdf,epub | "+books};
    Check(!routing.SkipBrowserConfirmation,"Browser confirmation must be enabled by default.");
    Check(routing.FolderForCategory("Books")==books,"Custom category routing failed.");
    Check(routing.FolderForCategory("Videos")==Path.Combine(folder,"Videos"),"Default category routing failed.");
    var remembered=routing.RememberCategory("Videos",savedRoute) with{SkipBrowserConfirmation=true};
    var roundTrip=SettingsStore.Parse(SettingsStore.Serialize(remembered));
    Check(roundTrip.SkipBrowserConfirmation&&roundTrip.FolderForCategory("videos")==savedRoute,"Remembered browser preferences did not persist.");
    Check(roundTrip.RememberCategory("VIDEOS",books).CategoryDestinations.Count==1,"Case-insensitive remembered category duplicate.");
    try{routing.RememberCategory("Videos","relative");throw new Exception("Relative remembered folder accepted.");}catch(FormatException){}
    var sealedText=LocalSecrets.Seal("private-query");
    Check(LocalSecrets.Open(sealedText)=="private-query"&&(!OperatingSystem.IsWindows()||!sealedText.Contains("private-query")),"Local secret protection failed.");
    store.Save(settings);
    Check(SettingsStore.Serialize(new SettingsStore(folder).Current)==SettingsStore.Serialize(settings),"Settings round-trip failed.");
    try{store.Save(settings with{MaxActive=0});throw new Exception("Invalid settings accepted.");}catch(FormatException){}
    Check(SettingsStore.Serialize(new SettingsStore(folder).Current)==SettingsStore.Serialize(settings),"Invalid settings modified stored settings.");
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
    var history=new DownloadHistory(folder);
    var record=new DownloadItem("test.bin","Other","10 B",50,"—","—",TransferState.Paused,"https://example.com/test.bin"){Destination=Path.Combine(folder,"restore.bin"),Bytes=10};
    history.Save(new[]{record});
    Check(new DownloadHistory(folder).Load().Single()==record,"History round-trip failed.");
    var recoveryListener=new TcpListener(IPAddress.Loopback,0);recoveryListener.Start();
    try
    {
        var port=((IPEndPoint)recoveryListener.LocalEndpoint).Port;
        var uri=new Uri("http://127.0.0.1:"+port+"/resume.bin");
        var target=Path.Combine(folder,"resume.bin");
        var id=Guid.NewGuid();
        var payload=Encoding.ASCII.GetBytes("0123456789");
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var server=Task.Run(async()=>{
            for(int n=0;n<2;n++)
            {
                using var peer=await recoveryListener.AcceptTcpClientAsync(timeout.Token);
                await using var stream=peer.GetStream();
                using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);
                var headers=new List<string>();
                while(await reader.ReadLineAsync(timeout.Token) is {Length:>0} line)headers.Add(line);
                if(n==0)
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 10\r\nETag: \"resume\"\r\nConnection: close\r\n\r\n"),timeout.Token);
                    await stream.WriteAsync(payload.AsMemory(0,5),timeout.Token);
                }
                else
                {
                    Check(headers.Any(h=>h.Equals("Range: bytes=5-",StringComparison.OrdinalIgnoreCase)),"Expected resume range.");
                    Check(headers.Any(h=>h.Equals("If-Range: \"resume\"",StringComparison.OrdinalIgnoreCase)),"Expected strong validator.");
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 206 Partial Content\r\nContent-Length: 5\r\nContent-Range: bytes 5-9/10\r\nETag: \"resume\"\r\nConnection: close\r\n\r\n"),timeout.Token);
                    await stream.WriteAsync(payload.AsMemory(5),timeout.Token);
                }
            }
        });
        var first=new HttpTransfer(uri,target,id);
        try{await first.RunAsync(settings,_=>{},timeout.Token);throw new Exception("Truncated transfer unexpectedly succeeded.");}
        catch(IOException){}catch(HttpRequestException){}
        var restored=new HttpTransfer(uri,target,id);
        Check(restored.RecoverableBytes==5,"Expected five verified checkpoint bytes.");
        await restored.RunAsync(settings,_=>{},timeout.Token);
        await server;
        Check(File.ReadAllBytes(target).SequenceEqual(payload),"Resumed file differs.");
        Check(!File.Exists(restored.PartialPath),"Partial file remains.");
    }
    finally{recoveryListener.Stop();}
    var migrationFolder=Path.Combine(folder,"migration");
    Directory.CreateDirectory(migrationFolder);
    var legacy=Path.Combine(migrationFolder,"history-v1.json");
    File.WriteAllText(legacy,System.Text.Json.JsonSerializer.Serialize(new{Version=1,Items=new[]{record}}));
    var migrated=new DownloadHistory(migrationFolder);
    Check(migrated.Load().Single()==record,"Legacy history migration failed.");
    Check(File.Exists(legacy)&&File.Exists(migrated.Location),"Migration must retain original and create database.");
    if(OperatingSystem.IsWindows())
    {
        Check(File.ReadAllText(legacy).StartsWith("dpapi:"),"Legacy history is still plain text.");
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(migrated.Location)).Contains(record.Source),"Exposed history source.");
    }
    migrated.Save(Array.Empty<DownloadItem>());
    Check(new DownloadHistory(migrationFolder).Load().Count==0,"Deleted history must not be reimported.");
    var now=DateTimeOffset.UtcNow;
    var firstQueued=record with{Id=Guid.NewGuid(),State=TransferState.Queued,StartRequested=true,Priority=DownloadPriority.Normal,AddedAt=now.AddMinutes(-2)};
    var high=firstQueued with{Id=Guid.NewGuid(),Priority=DownloadPriority.High,AddedAt=now};
    var future=high with{Id=Guid.NewGuid(),NotBefore=now.AddHours(1)};
    var held=high with{Id=Guid.NewGuid(),StartRequested=false};
    var queued=new[]{firstQueued,high,future,held};
    var known=queued.Select(x=>x.Id).ToArray();
    Check(QueuePolicy.Next(queued,Array.Empty<Guid>(),known,now)?.Id==high.Id,"Priority scheduling failed.");
    Check(QueuePolicy.Next(queued,new[]{high.Id},known,now)?.Id==firstQueued.Id,"Active or scheduled job selected incorrectly.");
    Check(QueuePolicy.Next(queued,new[]{high.Id,firstQueued.Id},known,now)==null,"Held or future job selected.");
    Check(QueuePolicy.Next(queued,new[]{high.Id,firstQueued.Id},known,now.AddHours(2))?.Id==future.Id,"Due schedule not selected.");
    using(var message=new MemoryStream())
    {
        var req=new BrowserRequest(1,"download","https://example.com/video.mp4");
        Check(BrowserProtocol.Valid(req),"Valid browser request rejected.");
        await BrowserProtocol.Write(message,req,CancellationToken.None);
        message.Position=0;
        Check(await BrowserProtocol.Read<BrowserRequest>(message,CancellationToken.None)==req,"Native message round trip failed.");
        Check(!BrowserProtocol.Valid(new BrowserRequest(1,"download","file:///C:/test")),"Non-HTTP URL accepted.");
        Check(!BrowserProtocol.Valid(new BrowserRequest(1,"download","https://user:password@example.com/file")),"Embedded credentials accepted.");
        Check(!BrowserProtocol.Valid(new BrowserRequest(2,"ping")),"Unsupported protocol accepted.");
        using var oversized=new MemoryStream(new byte[]{0,0,1,0});
        try{await BrowserProtocol.Read<BrowserRequest>(oversized,CancellationToken.None);throw new Exception("Oversized native message accepted.");}catch(FormatException){}
    }
    MediaSmoke.Run();
    ThemeSmoke.Run();
    await MediaExportSmoke.Run(folder,settings);
    await SegmentedSmoke.Run(folder,settings);
    Console.WriteLine("Settings, history, HTTP, restart recovery and segmented smoke checks passed.");
}
finally{Directory.Delete(folder,true);}
