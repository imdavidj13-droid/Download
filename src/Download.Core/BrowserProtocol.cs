using System.Buffers.Binary;
using System.Text.Json;
namespace Download.Core;
public sealed record BrowserRequest(int Version,string Action,string? Url=null,bool Stream=false,string? Filename=null, BrowserQuality? Quality=null);
public sealed record BrowserQuality(int Index,int Height,long Rate,double? Seconds=null,long? EstimatedBytes=null,string? TrackKey=null,string? AudioKey=null);
public sealed record BrowserReply(bool Ok,string Message,BrowserQuality[]? Qualities=null);
public static class BrowserProtocol
{
    public const string HostName="com.lumen.download";
    public const string PipeName="Lumen.Download.Browser.v1";
    const int MaxLength=16384;
    public static bool Valid(BrowserRequest? r)=>r is {Version:1}&&(r.Action=="ping"&&r.Url is null||
        r.Action is "download" or "intercept" or "inspect" &&
        (r.Action!="inspect"||r.Stream&&r.Quality==null)&&
        (r.Quality==null||r.Action=="download"&&r.Stream&&r.Quality.Index is >=0 and <512&&r.Quality.Height is >=0 and <=16384&&r.Quality.Rate>=0)&& (r.Filename==null||r.Filename.Length<=255)&&r.Url is {Length:>0 and <=8192}&&Uri.TryCreate(r.Url,UriKind.Absolute,out var uri)&&
        uri.Scheme is "http" or "https"&&uri.UserInfo.Length==0);
    public static async Task<T?> Read<T>(Stream stream,CancellationToken token)
    {
        var header=new byte[4];await stream.ReadExactlyAsync(header,token);
        var length=BinaryPrimitives.ReadInt32LittleEndian(header);
        if(length<=0||length>MaxLength)throw new FormatException("Invalid message length.");
        var bytes=new byte[length];await stream.ReadExactlyAsync(bytes,token);
        return JsonSerializer.Deserialize<T>(bytes,new JsonSerializerOptions{PropertyNameCaseInsensitive=true,MaxDepth=8,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow});
    }
    public static async Task Write<T>(Stream stream,T value,CancellationToken token)
    {
        var bytes=JsonSerializer.SerializeToUtf8Bytes(value,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
        if(bytes.Length>MaxLength)throw new FormatException("Message too large.");
        var header=new byte[4];BinaryPrimitives.WriteInt32LittleEndian(header,bytes.Length);
        await stream.WriteAsync(header,token);await stream.WriteAsync(bytes,token);await stream.FlushAsync(token);
    }
}
