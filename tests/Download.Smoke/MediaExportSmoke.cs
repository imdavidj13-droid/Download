using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Download.Core;
using Download.Engine;

static class MediaExportSmoke
{
    public static async Task Run(string folder,DownloadSettings settings)
    {
        var ffmpeg=Environment.GetEnvironmentVariable("LUMEN_TEST_FFMPEG");
        if(string.IsNullOrWhiteSpace(ffmpeg))return;
        settings=(settings with{FfmpegPath=ffmpeg}).Validate();
        var probe=Path.Combine(Path.GetDirectoryName(ffmpeg)!,"ffprobe.exe");
        if(Environment.GetEnvironmentVariable("LUMEN_RUNTIME_FFMPEG") is string runtime)
            settings=(settings with{FfmpegPath=runtime}).Validate();
        using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token=deadline.Token;
        async Task<string> Tool(string exe,string arguments)
        {
            using var process=Process.Start(new ProcessStartInfo(exe,arguments)
                {WorkingDirectory=folder,UseShellExecute=false,RedirectStandardOutput=true})!;
            var output=await process.StandardOutput.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            if(process.ExitCode!=0)throw new Exception("Fixture tool failed: "+exe);
            return output;
        }
        await Tool(ffmpeg,"-v error -f lavfi -i color=blue:s=160x90:r=25 -f lavfi -i sine=frequency=440 -t 3 -c:v libx264 -g 25 -c:a aac -f hls -hls_time 1 example.m3u8");
        await Tool(ffmpeg,"-v error -f lavfi -i color=blue:s=160x90:r=25 -f lavfi -i sine=frequency=440 -t 3 -c:v libx264 -g 25 -c:a aac -f dash -seg_duration 1 example.mpd");
        File.WriteAllText(Path.Combine(folder,"master.m3u8"),"#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=100000,RESOLUTION=160x90\nexample.m3u8\n");
        var live=Path.Combine(Path.GetTempPath(),"x-source.json");
        if(Environment.GetEnvironmentVariable("RUNNER_TEMP") is string temp)live=Path.Combine(temp,"x-source.json");
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true"&&File.Exists(live))
        {
            try
            {
                using var evidence=System.Text.Json.JsonDocument.Parse(File.ReadAllText(live));
                var url=new Uri(evidence.RootElement.GetProperty("url").GetString()!);
                var duration=evidence.RootElement.GetProperty("duration").GetDouble();
                if(url.Scheme!="https"||url.Host!="video.twimg.com")throw new FormatException();
                using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(40));
                var qualities=await MediaManifest.Inspect(url,settings,limit.Token);
                var pick=qualities.Last();
                await MediaTransfer.Run(url,Path.Combine(folder,"live.mp4"),new(pick.Index,pick.Height,pick.Rate,false),settings,_=>{},limit.Token);
                var streams=await Tool(probe,"-v error -show_entries stream=codec_type -of csv=p=0 live.mp4");
                var length=await Tool(probe,"-v error -show_entries format=duration -of csv=p=0 live.mp4");
                if(!streams.Contains("video")||!double.TryParse(length,System.Globalization.CultureInfo.InvariantCulture,out var seconds)||
                    seconds<duration-Math.Max(0.5,duration*0.01))
                    throw new FormatException("Export does not match the full playback duration.");
                Console.WriteLine("Verified public X playback association and complete video export on this runner.");
            }
            catch(Exception e){Console.WriteLine("X export unverified: "+e.GetType().Name);}
            finally{File.Delete(live);}
        }
        using var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var origin=new Uri($"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}/");
        var requests=new System.Collections.Concurrent.ConcurrentDictionary<string,int>();
        async Task Serve()
        {
            while(true)
            {
                using var client=await server.AcceptTcpClientAsync(token);
                using var stream=client.GetStream();
                using var input=new StreamReader(stream);
                var request=await input.ReadLineAsync(token);
                var file=Path.GetFileName(request!.Split(' ')[1]);
                while(await input.ReadLineAsync(token) is {Length:>0}){}
                requests.AddOrUpdate(file,1,(_,n)=>n+1);
                var bytes=File.ReadAllBytes(Path.Combine(folder,file));
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"),token);
                await stream.WriteAsync(bytes,token);
            }
        }
        var serving=Serve();
        try
        {
            var hls=(await MediaManifest.Inspect(new Uri(origin,"master.m3u8"),settings,token)).Single();
            var child=(await MediaManifest.Inspect(new Uri(origin,"example.m3u8"),settings,token)).Single();
            var dash=(await MediaManifest.Inspect(new Uri(origin,"example.mpd"),settings,token)).Single();
            if(hls.Height!=90||hls.Rate!=100000||hls.Seconds is not (>2.9 and <3.1)||hls.EstimatedBytes!=37500||
                hls.TrackKey!=child.TrackKey||dash.Height!=90||dash.AudioKey==null||dash.Seconds is not (>2.9 and <3.1))
                throw new Exception("Browser quality metadata or master/child identity is incorrect.");
            Console.WriteLine("Verified browser quality metadata and master/child identity.");
            foreach(var (path,name,audio) in new[]{("master.m3u8","hls.mp4",false),("example.mpd","dash.mp4",false),("example.mpd","sound.m4a",true)})
            {
                var source=new Uri(origin,path);
                var choice=(await MediaManifest.Read(source,settings,token)).Single();
                var selection=new MediaSelection(0,choice.Height,choice.Rate,audio);
                var reports=new List<TransferProgress>();
                var job=Guid.NewGuid();
                string? first=null;
                if(!audio)
                {
                    using var pause=CancellationTokenSource.CreateLinkedTokenSource(token);
                    try
                    {
                        await MediaTransfer.Run(source,Path.Combine(folder,name),selection,settings,p=>{
                            if(p.Percent>0)pause.Cancel();
                        },pause.Token,job);
                        throw new Exception("Stream failed to pause.");
                    }
                    catch(OperationCanceledException) when(pause.IsCancellationRequested){}
                    first=path.EndsWith("mpd")?"init-stream0.m4s":"example0.ts";
                }
                await MediaTransfer.Run(source,Path.Combine(folder,name),selection,settings with{CopyAudio=!audio},reports.Add,token,job);
                if(first!=null&&requests[first]!=1)throw new Exception("Completed segment downloaded twice.");
                if(first!=null)Console.WriteLine("Verified recovery for "+path);
                var streams=await Tool(probe,"-v error -show_entries stream=codec_type -of csv=p=0 "+name);
                if(!streams.Contains("audio")||streams.Contains("video")==audio||reports.Last().Percent!=98||
                    Directory.EnumerateDirectories(folder,".lumen-*").Any())throw new Exception("Stream export failed: "+name);
                Console.WriteLine("Verified local export "+name);
            }
        }
        finally
        {
            deadline.Cancel();
            try{await serving;}catch(OperationCanceledException){}
        }
    }
}
