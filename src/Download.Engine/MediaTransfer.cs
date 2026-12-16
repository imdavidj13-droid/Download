using System.Diagnostics;
using Download.Core;

namespace Download.Engine;

public static class MediaTransfer
{
    public static async Task Run(Uri source,string destination,MediaSelection selection,DownloadSettings settings,
        Action<TransferProgress> report,CancellationToken token,Guid? job=null)
    {
        var executable=string.IsNullOrWhiteSpace(settings.FfmpegPath)
            ? Path.Combine(AppContext.BaseDirectory,"ffmpeg.exe") : settings.FfmpegPath;
        if(!Path.IsPathFullyQualified(executable)||!File.Exists(executable))
            throw new FileNotFoundException("Choose ffmpeg.exe in Settings → Video and audio.");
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
        var work=Directory.CreateDirectory(MediaCache.Location(destination,job??Guid.NewGuid()));
        if(work.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Unexpected staging link.");
        var cache=new MediaCache(work.FullName);
        bool completed=false;
        try
        {
            long received=0,network=0;
            int finished=0;
            var clock=Stopwatch.StartNew();
            void Progress(long current,string phase)
            {
                var bytes=received+current;
                report(new TransferProgress(bytes,null,(network+current)/Math.Max(clock.Elapsed.TotalSeconds,0.1),
                    98*finished/total,phase));
            }
            var start=new ProcessStartInfo(executable){CreateNoWindow=true,UseShellExecute=false,WorkingDirectory=work.FullName};
            void Args(params string[] values){foreach(var value in values)start.ArgumentList.Add(value);}
            Args("-nostdin","-v","error","-n","-xerror");
            for(int i=0;i<tracks.Count;i++)
            {
                string file=Path.Combine(work.FullName,$"track{i}.bin");
                await using var output=File.Create(file);
                int index=0;
                foreach(var part in tracks[i])
                {
                    token.ThrowIfCancellationRequested();
                    long fetched=0;
                    string segment=await cache.Get(part,i,index++,settings,p=>{
                        fetched=p.Received;
                        Progress(fetched,$"{finished+1}/{total}");
                    },token);
                    network+=fetched;
                    await using(var input=File.OpenRead(segment))
                    {
                        if(input.Length==0)throw new InvalidDataException("Empty segment.");
                        await input.CopyToAsync(output,token).ConfigureAwait(false);
                        received+=input.Length;
                    }
                    finished++;
                    Progress(0,$"{finished}/{total}");
                }
                Args("-protocol_whitelist","file","-format_whitelist","mov,mpegts,aac,matroska,webm,mp3","-i",file);
            }
            Progress(0,"Exporting");
            if(selection.AudioOnly)Args("-map","0:a:0","-vn");
            else Args("-map","0:v:0","-map",tracks.Count==2?"1:a:0":choice.ExpectedAudio?"0:a:0":"0:a:0?","-c:v","copy");

            var result=Path.Combine(work.FullName,selection.AudioOnly?"export.m4a":"export.mp4");
            int baseArgs=start.ArgumentList.Count;
            async Task<bool> Export(bool copy)
            {
                token.ThrowIfCancellationRequested();
                while(start.ArgumentList.Count>baseArgs)start.ArgumentList.RemoveAt(baseArgs);
                if(copy)Args("-c:a","copy");
                else Args("-c:a","aac","-b:a","192k");
                File.Delete(result);
                Args("-movflags","+faststart",result);
                using var process=Process.Start(start)??throw new IOException("Cannot start FFmpeg.");
                try{await process.WaitForExitAsync(token).ConfigureAwait(false);}
                catch(OperationCanceledException)
                {
                    try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}
                    await process.WaitForExitAsync().ConfigureAwait(false);
                    throw;
                }
                return process.ExitCode==0&&File.Exists(result)&&new FileInfo(result).Length>0;
            }
            if(!await Export(settings.CopyAudio)&&(!settings.CopyAudio||!await Export(false)))
                throw new IOException(choice.ExpectedAudio?"FFmpeg could not export the expected video and audio tracks. The partial download has been retained if recovery is enabled.":"FFmpeg export failed. Check the source tracks and codec support.");
            token.ThrowIfCancellationRequested();
            File.Move(result,destination);
            completed=true;
        }
        finally
        {
            try
            {
                if(completed||!settings.ResumePartial||job==null)MediaCache.Discard(work.FullName);
                else foreach(var file in new[]{"track0.bin","track1.bin","export.mp4","export.m4a","segment"})
                    File.Delete(Path.Combine(work.FullName,file));
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
