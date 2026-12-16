using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Download.Core;

namespace Download.Engine;

public sealed record MediaTrack(Uri Source, bool Playlist, Func<Uri[]> Parts);
public sealed record MediaChoice(int Height, long Rate, MediaTrack Video, MediaTrack? Audio)
{
    public string Label => (Height > 0 ? $"{Height}p" : "Source") + (Rate > 0 ? $" · {Rate/1000} kb/s" : "");
}

public static class MediaManifest
{
    const int Limit = 50000;
    static Uri Resolve(Uri parent, string value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(parent,value,out var url) ||
            url.Scheme is not ("http" or "https") || url.UserInfo.Length != 0 || url.AbsoluteUri.Length > 8192)
            throw new FormatException("Invalid HTTP media reference.");
        return url;
    }

    public static async Task<MediaChoice[]> Read(Uri source, DownloadSettings settings, CancellationToken token)
    {
        using var slot=await TransferLimits.Acquire(source,settings,token).ConfigureAwait(false);
        using var client = new HttpClient(new HttpClientHandler { UseCookies=false, UseProxy=settings.UseSystemProxy||settings.ProxyUrl!="",Proxy=settings.ProxyUrl==""?null:new System.Net.WebProxy(settings.ProxyUrl),
            AutomaticDecompression=System.Net.DecompressionMethods.All })
            { MaxResponseContentBufferSize=4194304, Timeout=TimeSpan.FromSeconds(settings.IdleTimeoutSeconds) };
        using var response = await client.GetAsync(source,token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return Parse(response.RequestMessage!.RequestUri!,await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));
    }

    public static MediaChoice[] Parse(Uri source,string text)
    {
        text=text.TrimStart('\uFEFF',' ','\r','\n','\t');
        var choices=text.StartsWith("#EXTM3U") ? Hls(source,text) : Dash(source,text);
        if(choices.Count==0)throw new FormatException("No supported video tracks.");
        return choices.OrderByDescending(x=>x.Height).ThenByDescending(x=>x.Rate).ToArray();
    }

    static List<MediaChoice> Hls(Uri source,string text)
    {
        var lines=text.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        static string Attr(string line,string name)
        {
            foreach(Match m in Regex.Matches(line,"(?:^|,)([A-Z0-9-]+)=(\"[^\"]*\"|[^,]*)"))
                if(m.Groups[1].Value==name)return m.Groups[2].Value.Trim('"');
            return "";
        }
        var choices=new List<MediaChoice>();
        var parts=new List<Uri>();
        var audio=new Dictionary<string,MediaTrack>();
        MediaTrack Playlist(string path)=>new(Resolve(source,path),true,()=>throw new InvalidOperationException());
        foreach(var line in lines)
        {
            if(line.StartsWith("#EXT-X-SESSION-KEY:") || line.StartsWith("#EXT-X-KEY:") && Attr(line.Split(':',2)[1],"METHOD")!="NONE")
                throw new NotSupportedException("Encrypted HLS is unsupported.");
            if(line.StartsWith("#EXT-X-BYTERANGE") || line.Contains("BYTERANGE=") || line=="#EXT-X-GAP" || line=="#EXT-X-DISCONTINUITY")
                throw new NotSupportedException("Unsupported HLS ranges, gaps or discontinuities.");
            if(!line.StartsWith("#EXT-X-MEDIA:"))continue;
            var fields=line.Split(':',2)[1];
            if(Attr(fields,"TYPE")!="AUDIO" || Attr(fields,"URI")=="")continue;
            var group=Attr(fields,"GROUP-ID");
            if(!audio.ContainsKey(group)||Attr(fields,"DEFAULT")=="YES")audio[group]=Playlist(Attr(fields,"URI"));
        }
        for(int i=0;i<lines.Length;i++)
        {
            var line=lines[i];
            if(line.StartsWith("#EXT-X-STREAM-INF:"))
            {
                var fields=line.Split(':',2)[1];
                int.TryParse(Attr(fields,"RESOLUTION").Split('x').Last(),out var height);
                long.TryParse(Attr(fields,"BANDWIDTH"),out var rate);
                if(++i>=lines.Length||lines[i].StartsWith('#'))throw new FormatException("Missing variant URI.");
                choices.Add(new(height,rate,Playlist(lines[i]),audio.GetValueOrDefault(Attr(fields,"AUDIO"))));
            }
            else if(line.StartsWith("#EXT-X-MAP:"))parts.Add(Resolve(source,Attr(line.Split(':',2)[1],"URI")));
            else if(!line.StartsWith('#'))parts.Add(Resolve(source,line));
            if(parts.Count>Limit || choices.Count>512)throw new FormatException("Playlist too large.");
        }
        if(choices.Count>0)return choices;
        if(!lines.Contains("#EXT-X-ENDLIST") || !lines.Any(l=>l.StartsWith("#EXTINF:")) || parts.Count==0)
            throw new NotSupportedException("A complete on-demand playlist is required.");
        return [new(0,0,new(source,false,parts.ToArray),null)];
    }

    static List<MediaChoice> Dash(Uri source,string text)
    {
        using var reader=XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=4194304});
        var root=XElement.Load(reader);
        XNamespace ns=root.Name.Namespace;
        if(root.Name!=ns+"MPD" || (string?)root.Attribute("type")=="dynamic" || root.Elements(ns+"Period").Count()!=1 ||
           root.Descendants().Any(x=>x.Name.LocalName is "ContentProtection" or "SegmentBase" || x.Attribute("mediaRange")!=null || x.Attribute("range")!=null))
            throw new NotSupportedException("Only clear single-period static DASH without byte ranges is supported.");
        var period=root.Element(ns+"Period")!;
        var duration=(string?)period.Attribute("duration")??(string?)root.Attribute("mediaPresentationDuration");
        var videos=new List<MediaChoice>();
        MediaTrack? audio=null;
        long audioRate=-1;
        foreach(var rep in period.Elements(ns+"AdaptationSet").SelectMany(a=>a.Elements(ns+"Representation")))
        {
            var chain=rep.AncestorsAndSelf().ToArray();
            string Field(string key)=>chain.Select(e=>(string?)e.Attribute(key)).FirstOrDefault(s=>s!=null)??"";
            var kind=(Field("contentType")+Field("mimeType"));
            bool sound=kind.StartsWith("audio");
            if(!sound&&!kind.StartsWith("video")&&Field("height")=="")continue;
            var url=source;
            foreach(var element in chain.Reverse())
                if(element.Element(ns+"BaseURL") is XElement b)url=Resolve(url,b.Value.Trim());
            long.TryParse(Field("bandwidth"),out long rate);
            int.TryParse(Field("height"),out int height);
            Uri[] Parts()
            {
                var parts=new List<Uri>();
                void Add(string path)
                {
                    if(parts.Count>=Limit)throw new FormatException("Too many DASH segments.");
                    parts.Add(Resolve(url,path));
                }
                var list=chain.Select(e=>e.Element(ns+"SegmentList")).FirstOrDefault(e=>e!=null);
                var templates=chain.SelectMany(e=>e.Elements(ns+"SegmentTemplate")).ToArray();
                if(list!=null)
                {
                    if(list.Element(ns+"Initialization") is XElement init)Add((string?)init.Attribute("sourceURL")??"");
                    foreach(var seg in list.Elements(ns+"SegmentURL"))Add((string?)seg.Attribute("media")??"");
                    if(!list.Elements(ns+"SegmentURL").Any())throw new FormatException("Empty DASH list.");
                }
                else if(templates.Length>0)
                {
                    string Get(string key,string fallback="")=>templates.Select(e=>(string?)e.Attribute(key)).FirstOrDefault(s=>s!=null)??fallback;
                    long number=long.Parse(Get("startNumber","1")),time=0;
                    string Expand(string pattern)=>Regex.Replace(pattern,@"\$(RepresentationID|Bandwidth|Time|Number)(?:%0([1-9])d)?\$",m=>
                        m.Groups[1].Value=="RepresentationID"?Field("id"):
                        (m.Groups[1].Value switch{"Time"=>time,"Bandwidth"=>rate,_=>number}).ToString("D"+m.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture));
                    if(Get("initialization")!="")Add(Expand(Get("initialization")));
                    var timeline=templates.SelectMany(e=>e.Elements(ns+"SegmentTimeline")).FirstOrDefault();
                    var scale=long.Parse(Get("timescale","1"));
                    long End()=>checked((long)Math.Ceiling(XmlConvert.ToTimeSpan(duration??throw new FormatException("Missing DASH duration.")).TotalSeconds*scale)+long.Parse(Get("presentationTimeOffset","0")));
                    var entries=timeline?.Elements(ns+"S").ToArray()??[new XElement("S",new XAttribute("d",Get("duration")),new XAttribute("r",-1))];
                    for(int i=0;i<entries.Length;i++)
                    {
                        var entry=entries[i];
                        time=(long?)entry.Attribute("t")??time;
                        long step=(long?)entry.Attribute("d")??0,repeat=(long?)entry.Attribute("r")??0;
                        if(step<=0||repeat< -1||scale<=0)throw new FormatException("Invalid DASH timing.");
                        if(repeat==-1)
                        {
                            var end=i+1<entries.Length?(long)entries[i+1].Attribute("t")!:End();
                            repeat=checked((end-time-1)/step);
                        }
                        for(long j=0;j<=repeat;j++)
                        {
                            Add(Expand(Get("media")));
                            number++;time=checked(time+step);
                        }
                    }
                }
                else if(url!=source)Add(url.AbsoluteUri);
                else throw new FormatException("Missing DASH media.");
                return parts.ToArray();
            }
            var track=new MediaTrack(url,false,Parts);
            if(!sound)videos.Add(new(height,rate,track,null));
            else if(rate>audioRate){audio=track;audioRate=rate;}
        }
        return videos.Select(v=>v with{Audio=audio}).ToList();
    }
}
