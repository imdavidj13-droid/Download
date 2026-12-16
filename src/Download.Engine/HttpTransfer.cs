using System.Diagnostics;
using System.Text.Json;
using System.Net;
using System.Net.Http.Headers;
using Download.Core;
namespace Download.Engine;

public sealed record TransferProgress(long Received,long? Total,double BytesPerSecond,int? Percent=null,string? Stage=null);
public sealed class HttpTransfer
{
    readonly Uri uri;
    readonly Guid Id;
    public string Destination {get;}
    public string PartialPath {get;}
    string? strongTag;
    Uri? representation;
    long? previousTotal;
    string CheckpointPath => PartialPath+".json";
    public long RecoverableBytes {get;private set;}
    sealed record Checkpoint(string Source,string Effective,string Tag,long? Total,long Bytes);
    public HttpTransfer(Uri source,string destination,Guid? transferId=null)
    {
        if(source.Scheme is not ("http" or "https")||!string.IsNullOrEmpty(source.UserInfo))throw new ArgumentException("Only HTTP(S) URLs without embedded credentials are supported.");
        Id=transferId??Guid.NewGuid();uri=source;Destination=destination;PartialPath=destination+"."+Id.ToString("N")+".part";
        RecoverCheckpoint();
    }
    void RecoverCheckpoint()
    {
        try
        {
            if(!File.Exists(CheckpointPath)||!File.Exists(PartialPath))return;
            var cp=JsonSerializer.Deserialize<Checkpoint>(LocalSecrets.Open(File.ReadAllText(CheckpointPath)));
            if(cp is null||cp.Source!=uri.AbsoluteUri||cp.Bytes<0||cp.Total<cp.Bytes||
               new FileInfo(PartialPath).Length<cp.Bytes||!Uri.TryCreate(cp.Effective,UriKind.Absolute,out var effective)||
               !EntityTagHeaderValue.TryParse(cp.Tag,out var tag)||tag.IsWeak||tag.Tag=="*")return;
            strongTag=cp.Tag;representation=effective;previousTotal=cp.Total;RecoverableBytes=cp.Bytes;
        }
        catch { strongTag=null;representation=null;previousTotal=null;RecoverableBytes=0; }
    }
    void InvalidateCheckpoint()
    {
        strongTag=null;representation=null;previousTotal=null;RecoverableBytes=0;
        File.Delete(CheckpointPath);
    }
    void SaveCheckpoint(FileStream file,long received)
    {
        if(strongTag is null||representation is null)return;
        file.Flush(flushToDisk:true);
        var cp=new Checkpoint(uri.AbsoluteUri,representation.AbsoluteUri,strongTag,previousTotal,received);
        File.WriteAllText(CheckpointPath+".tmp",LocalSecrets.Seal(JsonSerializer.Serialize(cp)));
        File.Move(CheckpointPath+".tmp",CheckpointPath,true);
        RecoverableBytes=received;
    }
    public async Task RunAsync(DownloadSettings settings,Action<TransferProgress> report,CancellationToken cancellation)
    {
        settings.Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(Destination)!);
        using var handler=new HttpClientHandler{UseProxy=settings.UseSystemProxy||settings.ProxyUrl!="",Proxy=settings.ProxyUrl==""?null:new System.Net.WebProxy(settings.ProxyUrl),AutomaticDecompression=DecompressionMethods.None,UseCookies=false};
        using var client=new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan};
        var segmented=new SegmentedTransfer(uri,PartialPath,Destination);
        // Existing single-stream checkpoints retain their original resume path.
        // A configured bandwidth cap uses the proven single-stream limiter.
        if((settings.ConnectionsPerFile>1||Directory.Exists(PartialPath+".segments"))&&settings.SpeedLimitKiB==0&&RecoverableBytes==0)
        {
            if(await segmented.TryRunAsync(client,settings,report,cancellation).ConfigureAwait(false))return;
        }
        segmented.Discard();
        for(int attempt=0;;attempt++)
        {
            try { await TransferAsync(client,settings,report,cancellation).ConfigureAwait(false);return; }
            catch(Exception e) when(!cancellation.IsCancellationRequested && attempt<settings.RetryCount && (e is HttpRequestException || e is IOException || e is OperationCanceledException))
            {await Task.Delay(TimeSpan.FromSeconds(Math.Min(10,attempt+1)),cancellation).ConfigureAwait(false);}
        }
    }
    async Task TransferAsync(HttpClient client,DownloadSettings settings,Action<TransferProgress> report,CancellationToken cancellation)
    {
        long offset=settings.ResumePartial&&strongTag!=null&&File.Exists(PartialPath)?Math.Min(RecoverableBytes,new FileInfo(PartialPath).Length):0;
        if(offset>0){using var trim=new FileStream(PartialPath,FileMode.Open,FileAccess.Write,FileShare.None);trim.SetLength(offset);}
        using var request=new HttpRequestMessage(HttpMethod.Get,uri);
        request.Headers.AcceptEncoding.ParseAdd("identity");
        if(offset>0){request.Headers.Range=new RangeHeaderValue(offset,null);request.Headers.IfRange=new RangeConditionHeaderValue(EntityTagHeaderValue.Parse(strongTag!));}
        using var slot=await TransferLimits.Acquire(uri,settings,cancellation).ConfigureAwait(false);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(settings.IdleTimeoutSeconds));
        using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
        if(response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable&&offset>0)
        {InvalidateCheckpoint();throw new IOException("Resume range rejected; retry will restart safely.");}
        response.EnsureSuccessStatusCode();
        if(response.Content.Headers.ContentEncoding.Any(x=>!x.Equals("identity",StringComparison.OrdinalIgnoreCase)))throw new IOException("Unexpected encoded response.");
        var range=response.Content.Headers.ContentRange;
        var etag=response.Headers.ETag;
        var effective=response.RequestMessage?.RequestUri;
        long? total;
        if(response.StatusCode==HttpStatusCode.PartialContent)
        {
            if(offset<=0||range?.From!=offset||range.To is null||range.Length is null||range.To!=range.Length-1||etag is null||etag.IsWeak||etag.ToString()!=strongTag||effective!=representation||previousTotal!=range.Length)
            {InvalidateCheckpoint();throw new IOException("Resume representation changed; retry will restart safely.");}
            total=range.Length;
        }
        else
        {
            if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Unexpected response status.");
            offset=0;total=response.Content.Headers.ContentLength;
            InvalidateCheckpoint();
        }
        await using var source=await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        long received=offset;
        var watch=Stopwatch.StartNew();double lastReport=-1;
        var buffer=new byte[128*1024];
        await using(var output=new FileStream(PartialPath,offset>0?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.None,buffer.Length,true))
        {
            if(offset==0){strongTag=etag is {IsWeak:false}&&etag.Tag!="*"?etag.ToString():null;representation=effective;previousTotal=total;}
            long lastCheckpoint=received;double lastCheckpointTime=0;
            try
            {
            report(new(received,total,0));
            while(true)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(settings.IdleTimeoutSeconds));
                int count=await source.ReadAsync(buffer.AsMemory(),timeout.Token).ConfigureAwait(false);
                timeout.CancelAfter(Timeout.InfiniteTimeSpan);
                if(count==0)break;
                await TransferLimits.Pace(count,settings,cancellation).ConfigureAwait(false);
                received+=count;
                if(total.HasValue&&received>total.Value){InvalidateCheckpoint();throw new IOException("Response exceeds expected length.");}
                await output.WriteAsync(buffer.AsMemory(0,count),cancellation).ConfigureAwait(false);
                if(settings.SpeedLimitKiB>0)
                {
                    var wait=(received-offset)/(settings.SpeedLimitKiB*1024.0)-watch.Elapsed.TotalSeconds;
                    if(wait>0)await Task.Delay(TimeSpan.FromSeconds(wait),cancellation).ConfigureAwait(false);
                }
                if(received-lastCheckpoint>=4*1024*1024||watch.Elapsed.TotalSeconds-lastCheckpointTime>=2)
                {SaveCheckpoint(output,received);lastCheckpoint=received;lastCheckpointTime=watch.Elapsed.TotalSeconds;}
                if(watch.Elapsed.TotalSeconds-lastReport>=.25)
                {lastReport=watch.Elapsed.TotalSeconds;report(new(received,total,(received-offset)/Math.Max(.001,lastReport)));}
            }
            await output.FlushAsync(cancellation).ConfigureAwait(false);
            if(total.HasValue&&received!=total.Value)throw new IOException("Incomplete response.");
            }
            finally { if(strongTag is not null)SaveCheckpoint(output,output.Length); }
        }
        cancellation.ThrowIfCancellationRequested();
        File.Move(PartialPath,Destination,false);
        try{File.Delete(CheckpointPath);}catch(IOException){}catch(UnauthorizedAccessException){}
        report(new(received,received,0));
    }
    public void DiscardPartial(){MediaCache.Discard(MediaCache.Location(Destination,Id));new SegmentedTransfer(uri,PartialPath,Destination).Discard();InvalidateCheckpoint();File.Delete(PartialPath);File.Delete(CheckpointPath+".tmp");}
}
