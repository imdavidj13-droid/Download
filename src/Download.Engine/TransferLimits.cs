using Download.Core;

namespace Download.Engine;

internal static class TransferLimits
{
    static readonly SemaphoreSlim Gate=new(1);
    public static async Task Pace(int bytes,DownloadSettings settings,CancellationToken token)
    {
        if(settings.GlobalKiB==0)return;
        await Gate.WaitAsync(token).ConfigureAwait(false);
        try{await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(bytes*1000d/(1024d*settings.GlobalKiB))),token).ConfigureAwait(false);}
        finally{Gate.Release();}
    }
    static readonly Dictionary<string,int> Open=new();
    sealed class Slot(string host):IDisposable
    {
        public void Dispose(){lock(Open){if(--Open[host]==0)Open.Remove(host);}}
    }
    public static async Task<IDisposable> Acquire(Uri url,DownloadSettings settings,CancellationToken token)
    {
        var host=url.IdnHost;
        var limit=settings.SiteLimits.GetValueOrDefault(host,32);
        while(true)
        {
            token.ThrowIfCancellationRequested();
            lock(Open)
            {
                var active=Open.GetValueOrDefault(host);
                if(active<limit){Open[host]=active+1;return new Slot(host);}
            }
            await Task.Delay(100,token).ConfigureAwait(false);
        }
    }
}
