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
        using var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var origin=new Uri($"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}/");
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
                var bytes=File.ReadAllBytes(Path.Combine(folder,file));
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n"),token);
                await stream.WriteAsync(bytes,token);
            }
        }
        var serving=Serve();
        try
        {
            foreach(var (path,name,audio) in new[]{("master.m3u8","hls.mp4",false),("example.mpd","dash.mp4",false),("example.mpd","sound.m4a",true)})
            {
                var source=new Uri(origin,path);
                var choice=(await MediaManifest.Read(source,settings,token)).Single();
                var selection=new MediaSelection(0,choice.Height,choice.Rate,audio);
                var reports=new List<TransferProgress>();
                await MediaTransfer.Run(source,Path.Combine(folder,name),selection,settings,reports.Add,token);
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
