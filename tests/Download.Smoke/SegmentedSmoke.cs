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
