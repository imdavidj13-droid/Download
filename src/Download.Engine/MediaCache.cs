using System.Security.Cryptography;
using System.Text;
using Download.Core;

namespace Download.Engine;

internal sealed class MediaCache(string folder)
{
    public static string Location(string destination,Guid id)=>
        Path.Combine(Path.GetDirectoryName(destination)!,".lumen-"+id.ToString("N"));

    public static void Discard(string folder)
    {
        if(!Directory.Exists(folder))return;
        if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Unexpected cache link.");
        foreach(var path in Directory.EnumerateFiles(folder))
            if(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),@"^(?:[01]-[0-9]+\.chunk(?:\.sha256)?|track[01]\.bin|export\.(?:mp4|m4a)|segment(?:\.[a-f0-9]{32}\.part(?:\.json(?:\.tmp)?)?)?)$"))
                File.Delete(path);
        Directory.Delete(folder,false);
    }

    public async Task<string> Get(Uri url,int track,int index,DownloadSettings settings,
        Action<TransferProgress> report,CancellationToken token)
    {
        var file=Path.Combine(folder,$"{track}-{index}.chunk");
        var stamp=file+".sha256";
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url.AbsoluteUri)));
        async Task<string> Digest()
        {
            await using var input=File.OpenRead(file);
            return key+Convert.ToHexString(await SHA256.HashDataAsync(input,token));
        }
        if(settings.ResumePartial && File.Exists(file)&&File.Exists(stamp)&&
            new FileInfo(stamp).Length==128 && File.ReadAllText(stamp)==await Digest())return file;
        File.Delete(stamp);
        File.Delete(file);
        var temp=Path.Combine(folder,"segment");
        File.Delete(temp);
        var transfer=new HttpTransfer(url,temp);
        try
        {
            await transfer.RunAsync(settings with{ConnectionsPerFile=1},report,token);
            if(new FileInfo(temp).Length==0)throw new InvalidDataException("Empty segment.");
            using(var stream=File.OpenWrite(temp))stream.Flush(true);
            File.Move(temp,file);
            File.WriteAllText(stamp,await Digest());
            return file;
        }
        finally{transfer.DiscardPartial();}
    }
}
