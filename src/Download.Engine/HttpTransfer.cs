using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using Download.Core;
namespace Download.Engine;

public sealed record TransferProgress(long Received,long? Total,double BytesPerSecond);
public sealed class HttpTransfer
{
    readonly Uri uri;
    public string Destination {get;}
    public string PartialPath {get;}
    string? strongTag;
    Uri? representation;
    long? previousTotal;
    public HttpTransfer(Uri source,string destination)
    {
        if(source.Scheme is not ("http" or "https")||!string.IsNullOrEmpty(source.UserInfo))throw new ArgumentException("Only HTTP(S) URLs without embedded credentials are supported.");
        uri=source;Destination=destination;PartialPath=destination+"."+Guid.NewGuid().ToString("N")+".part";
    }
    public async Task RunAsync(DownloadSettings settings,Action<TransferProgress> report,CancellationToken cancellation)
    {
        settings.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(Destination)!);
        using var handler=new HttpClientHandler{UseProxy=settings.UseSystemProxy,AutomaticDecompression=DecompressionMethods.None,UseCookies=false};
        using var client=new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan};
        for(int attempt=0;;attempt++)
        {
            try { await TransferAsync(client,settings,report,cancellation).ConfigureAwait(false);return; }
            catch(Exception e) when(!cancellation.IsCancellationRequested && attempt<settings.RetryCount && (e is HttpRequestException || e is IOException || e is OperationCanceledException))
            {await Task.Delay(TimeSpan.FromSeconds(Math.Min(10,attempt+1)),cancellation).ConfigureAwait(false);}
        }
    }
    async Task TransferAsync(HttpClient client,DownloadSettings settings,Action<TransferProgress> report,CancellationToken cancellation)
    {
        long offset=settings.ResumePartial&&strongTag!=null&&File.Exists(PartialPath)?new FileInfo(PartialPath).Length:0;
        using var request=new HttpRequestMessage(HttpMethod.Get,uri);
        request.Headers.AcceptEncoding.ParseAdd("identity");
        if(offset>0){request.Headers.Range=new RangeHeaderValue(offset,null);request.Headers.IfRange=new RangeConditionHeaderValue(EntityTagHeaderValue.Parse(strongTag!));}
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.IdleTimeoutSeconds));
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
        if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable&&offset>0)
        {strongTag=null;throw new IOException("Resume range rejected; retry will restart safely.");}
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentEncoding.Any(x=>!x.Equals("identity",StringComparison.OrdinalIgnoreCase)))throw new IOException("Unexpected encoded response.");
        var range=response.Content.Headers.ContentRange;
        var etag=response.Headers.ETag;
        var effective=response.RequestMessage?.RequestUri;
        long? total;
        if(response.StatusCode==HttpStatusCode.PartialContent)
        {
            if(offset<=0||range?.From!=offset||range.To is null||range.Length is null||range.To!=range.Length-1||etag is null||etag.IsWeak||etag.ToString()!=strongTag||effective!=representation||previousTotal!=range.Length)
            {strongTag=null;throw new IOException("Resume representation changed; retry will restart safely.");}
            total=range.Length;
        }
        else
        {
            if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Unexpected response status.");
            offset=0;total=response.Content.Headers.ContentLength;
            strongTag=null;representation=null;previousTotal=null;
        }
        await using var source=await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        long received=offset;
        var watch=Stopwatch.StartNew();double lastReport=-1;
        var buffer=new byte[128*1024];
        await using(var output=new FileStream(PartialPath,offset>0?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.None,buffer.Length,true))
        {
            if(offset==0){strongTag=etag is {IsWeak:false}?etag.ToString():null;representation=effective;previousTotal=total;}
            report(new(received,total,0));
            while(true)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(settings.IdleTimeoutSeconds));
                int count=await source.ReadAsync(buffer.AsMemory(),timeout.Token).ConfigureAwait(false);
                timeout.CancelAfter(Timeout.InfiniteTimeSpan);
                if(count==0)break;
                received+=count;
                if(total.HasValue&&received>total.Value){strongTag=null;throw new IOException("Response exceeds expected length.");}
                await output.WriteAsync(buffer.AsMemory(0,count),cancellation).ConfigureAwait(false);
                if(settings.SpeedLimitKiB>0)
                {
                    var wait=(received-offset)/(settings.SpeedLimitKiB*1024.0)-watch.Elapsed.TotalSeconds;
                    if(wait>0)await Task.Delay(TimeSpan.FromSeconds(wait),cancellation).ConfigureAwait(false);
                }
                if(watch.Elapsed.TotalSeconds-lastReport>=.25)
                {lastReport=watch.Elapsed.TotalSeconds;report(new(received,total,(received-offset)/Math.Max(.001,lastReport)));}
            }
            await output.FlushAsync(cancellation).ConfigureAwait(false);
            if(total.HasValue&&received!=total.Value)throw new IOException("Incomplete response.");
        }
        cancellation.ThrowIfCancellationRequested();
        File.Move(PartialPath,Destination,false);
        report(new(received,received,0));
    }
    public void DiscardPartial(){if(File.Exists(PartialPath))File.Delete(PartialPath);}
}
