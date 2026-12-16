using System.Diagnostics;
using Download.Core;

namespace Download.Engine;

public static class MediaTransfer
{
    public static async Task Run(Uri source,string destination,MediaSelection selection,DownloadSettings settings,
        Action<TransferProgress> report,CancellationToken token)
    {
        var executable=string.IsNullOrWhiteSpace(settings.FfmpegPath)
            ? Path.Combine(AppContext.BaseDirectory,"ffmpeg.exe") : settings.FfmpegPath;
        if(!Path.IsPathFullyQualified(executable)||!File.Exists(executable))
            throw new FileNotFoundException("Choose ffmpeg.exe in Settings → Streaming media.");
        var choices=await MediaManifest.Read(source,settings,token).ConfigureAwait(false);
        var choice=choices.ElementAtOrDefault(selection.Index);
        if(choice==null||choice.Height!=selection.Height||choice.Rate!=selection.Rate)
            throw new InvalidOperationException("Quality changed. Add the stream again.");

        async Task<Uri[]> Resolve(MediaTrack track)
        {
            if(!track.Playlist)return track.Parts();
            var child=await MediaManifest.Read(track.Source,settings,token).ConfigureAwait(false);
            if(child.Length!=1||child[0].Video.Playlist)throw new FormatException("Expected a media playlist.");
            return child[0].Video.Parts();
        }
        var tracks=new List<Uri[]>();
        if(!selection.AudioOnly||choice.Audio==null)tracks.Add(await Resolve(choice.Video));
        if(choice.Audio!=null)tracks.Add(await Resolve(choice.Audio));
        var total=tracks.Sum(t=>t.Length);
        var parent=Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(parent);
        var work=Directory.CreateDirectory(Path.Combine(parent,".lumen-"+Guid.NewGuid().ToString("N")));
        try
        {
            long received=0;
            int finished=0;
            var clock=Stopwatch.StartNew();
            void Progress(long current,string phase)
            {
                var bytes=received+current;
                report(new TransferProgress(bytes,null,bytes/Math.Max(clock.Elapsed.TotalSeconds,0.1),
                    98*finished/total,phase));
            }
            var start=new ProcessStartInfo(executable){CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=work.FullName};
            void Args(params string[] values){foreach(var value in values)start.ArgumentList.Add(value);}
            Args("-nostdin","-v","error","-n","-xerror");
            for(int i=0;i<tracks.Count;i++)
            {
                string file=Path.Combine(work.FullName,$"track{i}.bin");
                await using var output=File.Create(file);
                foreach(var part in tracks[i])
                {
                    token.ThrowIfCancellationRequested();
                    string segment=Path.Combine(work.FullName,"segment");
                    var download=new HttpTransfer(part,segment);
                    await download.RunAsync(settings with{ConnectionsPerFile=1},p=>Progress(p.Received,$"{finished+1}/{total}"),token).ConfigureAwait(false);
                    await using(var input=File.OpenRead(segment))
                    {
                        if(input.Length==0)throw new InvalidDataException("Empty segment.");
                        await input.CopyToAsync(output,token).ConfigureAwait(false);
                        received+=input.Length;
                    }
                    File.Delete(segment);
                    finished++;
                }
                Args("-protocol_whitelist","file","-format_whitelist","mov,mpegts,aac,matroska,webm,mp3","-i",file);
            }
            Progress(0,"Exporting");
            if(selection.AudioOnly)Args("-map","0:a:0","-vn","-c:a","aac","-b:a","192k");
            else Args("-map","0:v:0","-map",tracks.Count==2?"1:a:0":"0:a:0?","-c:v","copy","-c:a","aac","-b:a","192k");
            var result=Path.Combine(work.FullName,selection.AudioOnly?"export.m4a":"export.mp4");
            Args("-movflags","+faststart",result);
            using var process=Process.Start(start)??throw new IOException("Cannot start FFmpeg.");
            try{await process.WaitForExitAsync(token).ConfigureAwait(false);}
            catch(OperationCanceledException)
            {
                try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}
                await process.WaitForExitAsync().ConfigureAwait(false);
                throw;
            }
            if(process.ExitCode!=0||!File.Exists(result)||new FileInfo(result).Length==0)
                throw new IOException("FFmpeg export failed. Check the source tracks and codec support.");
            token.ThrowIfCancellationRequested();
            File.Move(result,destination);
        }
        finally{try{work.Delete(true);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
}
