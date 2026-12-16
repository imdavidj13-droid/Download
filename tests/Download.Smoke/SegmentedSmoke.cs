using System.Net;
using System.Net.Sockets;
using System.Text;
using Download.Core;
using Download.Engine;

internal static class SegmentedSmoke
{
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    public static async Task Run(string folder, DownloadSettings settings)
    {
        var payload=new byte[8*1024*1024+3];
        new Random(812).NextBytes(payload);
        await RunServer(folder,settings,payload,false);
        await RunServer(folder,settings,payload,true);
        await Recovery(folder,settings,payload);
    }
    static async Task Recovery(string folder,DownloadSettings settings,byte[] payload)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token=timeout.Token;
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        var source=new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/recover");
        var target=Path.Combine(folder,"recover-parts.bin");
        var id=Guid.NewGuid();
        var dir=new HttpTransfer(source,target,id).PartialPath+".segments";
        var seen=new List<int>();
        async Task Respond(int expected)
        {
            for(int i=0;i<expected;i++)
            {
                using var socket=await listener.AcceptTcpClientAsync(token);
                using var stream=socket.GetStream();
                using var lines=new StreamReader(stream);
                string? range=null;
                while(await lines.ReadLineAsync(token) is {Length:>0} line)
                    if(line.StartsWith("Range: bytes=",StringComparison.OrdinalIgnoreCase))range=line.Split('=')[1];
                var ends=range!.Split('-');
                int start=int.Parse(ends[0]),end=int.Parse(ends[1]);
                if(end!=0)seen.Add(start);
                int count=end-start+1;
                var header=$"HTTP/1.1 206 Partial Content\r\nContent-Length: {count}\r\nContent-Range: bytes {start}-{end}/{payload.Length}\r\nETag: \"recover-v1\"\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header),token);
                await stream.WriteAsync(payload.AsMemory(start,count),token);
            }
        }
        var first=Respond(3);
        using var interrupt=CancellationTokenSource.CreateLinkedTokenSource(token);
        var download=new HttpTransfer(source,target,id).RunAsync(settings with{ConnectionsPerFile=4,SiteLimits=new(){{"127.0.0.1",1}}},_=>{},interrupt.Token);
        await first;
        while(!Directory.Exists(dir)||Directory.GetFiles(dir,"*.hash").Length<2)await Task.Delay(30,token);
        interrupt.Cancel();
        try{await download;throw new Exception("Interrupted transfer finished.");}catch(OperationCanceledException){}
        var cached=Directory.GetFiles(dir,"*.segment");
        Check(cached.Length==2,"Expected two recoverable ranges.");
        using(var corrupt=File.Open(cached[0],FileMode.Open,FileAccess.ReadWrite))
        {
            int value=corrupt.ReadByte();
            corrupt.Position=0;
            corrupt.WriteByte((byte)(value^255));
        }
        seen.Clear();
        var remaining=Respond(4);
        await new HttpTransfer(source,target,id).RunAsync(settings with{ConnectionsPerFile=2},_=>{},token);
        await remaining;
        Check(seen.Distinct().Count()==3&&File.ReadAllBytes(target).SequenceEqual(payload),"Range validation failed.");
        Console.WriteLine("Segment recovery reused the intact range and repaired the damaged one.");
    }
    static async Task RunServer(string folder,DownloadSettings settings,byte[] payload,bool fallback)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try
        {
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            int active=0, peak=0;
            var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Handle(TcpClient peer)
            {
                using(peer)
                await using(var stream=peer.GetStream())
                {
                    using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);
                    var headers=new List<string>();
                    while(await reader.ReadLineAsync(timeout.Token) is {Length:>0} line)headers.Add(line);
                    var range=headers.FirstOrDefault(h=>h.StartsWith("Range: bytes=",StringComparison.OrdinalIgnoreCase));
                    if(fallback)
                    {
                        // Ignore the probe; only the subsequent plain GET receives the file.
                        var probe=range!=null;
                        var body=probe?Array.Empty<byte>():payload;
                        var length=probe?0:payload.Length;
                        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {length}\r\nConnection: close\r\n\r\n"),timeout.Token);
                        if(body.Length>0)await stream.WriteAsync(body,timeout.Token);
                        return;
                    }
                    Check(range!=null,"Missing range.");
                    var bounds=range!["Range: bytes=".Length..].Split('-');
                    int start=int.Parse(bounds[0]), end=int.Parse(bounds[1]), size=end-start+1;
                    bool isProbe=start==0&&end==0;
                    if(!isProbe)
                    {
                        Check(headers.Any(h=>h.Equals("If-Range: \"segment-v1\"",StringComparison.OrdinalIgnoreCase)),"Missing strong validator.");
                        var concurrent=Interlocked.Increment(ref active);
                        int observed;
                        do{observed=Volatile.Read(ref peak);if(observed>=concurrent)break;}while(Interlocked.CompareExchange(ref peak,concurrent,observed)!=observed);
                        if(concurrent==4)gate.TrySetResult(true);
                        await gate.Task.WaitAsync(timeout.Token);
                    }
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 206 Partial Content\r\nContent-Length: {size}\r\nContent-Range: bytes {start}-{end}/{payload.Length}\r\nETag: \"segment-v1\"\r\nConnection: close\r\n\r\n"),timeout.Token);
                    await stream.WriteAsync(payload.AsMemory(start,size),timeout.Token);
                    if(!isProbe)Interlocked.Decrement(ref active);
                }
            }
            var server=Task.Run(async()=>{
                var tasks=new List<Task>();
                for(int i=0;i<(fallback?2:5);i++)
                {
                    var peer=await listener.AcceptTcpClientAsync(timeout.Token);
                    tasks.Add(Handle(peer));
                }
                await Task.WhenAll(tasks);
            });
            var name=fallback?"fallback.bin":"parallel.bin";
            var destination=Path.Combine(folder,name);
            var transfer=new HttpTransfer(new Uri($"http://127.0.0.1:{port}/{name}"),destination);
            await transfer.RunAsync(settings with{ConnectionsPerFile=4},_=>{},timeout.Token);
            await server;
            Check(File.ReadAllBytes(destination).SequenceEqual(payload),"Parallel or fallback bytes mismatch.");
            Check(!Directory.Exists(transfer.PartialPath+".segments"),"Segment scratch directory remains.");
            if(!fallback)Check(peak==4,"Expected four concurrent connections.");
        }
        finally{listener.Stop();}
    }
}
