using Download.Engine;

static class MediaSmoke
{
    public static void Run()
    {
        var url=new Uri("https://example.org/media/index");
        var master=MediaManifest.Parse(url,"""
            #EXTM3U
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="a",NAME="English, stereo",URI="en.m3u8"
            #EXT-X-STREAM-INF:BANDWIDTH=500000,RESOLUTION=640x360
            low.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=2000000,CODECS="avc1,mp4a",RESOLUTION=1280x720,AUDIO="a"
            high.m3u8
            """);
        if(master.Length!=2||master[0].Height!=720||!master[0].ExpectedAudio||master[0].Audio?.Source!=new Uri(url,"en.m3u8"))
            throw new Exception("HLS variant selection failed.");
        var muxed=MediaManifest.Parse(url,"#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=500000,CODECS=\"avc1,mp4a.40.2\",RESOLUTION=640x360\nvideo.m3u8").Single();
        if(!muxed.ExpectedAudio||muxed.Audio!=null)throw new Exception("Muxed audio expectation lost.");
        var media=MediaManifest.Parse(url,"""
            #EXTM3U
            #EXT-X-MAP:URI="init.mp4"
            #EXTINF:4,
            part.m4s?token=1
            #EXT-X-ENDLIST
            """).Single().Video.Parts();
        if(media.Length!=2||media[1]!=new Uri(url,"part.m4s?token=1"))throw new Exception("HLS segment order failed.");
        var dash=MediaManifest.Parse(url,"""
            <MPD xmlns="urn:mpeg:dash:schema:mpd:2011" mediaPresentationDuration="PT5S"><Period>
              <AdaptationSet mimeType="video/mp4">
                <SegmentTemplate initialization="$RepresentationID$.mp4" duration="2" media="$Number%03d$.m4s"/>
                <Representation id="main" height="1080" bandwidth="1000000"/>
              </AdaptationSet>
              <AdaptationSet contentType="audio"><Representation id="sound">
                <SegmentTemplate media="audio-$Time$.m4s"><SegmentTimeline><S t="0" d="2" r="2"/></SegmentTimeline></SegmentTemplate>
              </Representation></AdaptationSet>
            </Period></MPD>
            """).Single();
        if(dash.Video.Parts().Length!=4||dash.Video.Parts().Last()!=new Uri(url,"003.m4s")||
           dash.Audio?.Parts().Last()!=new Uri(url,"audio-4.m4s"))throw new Exception("DASH expansion failed.");
        foreach(var invalid in new[]{"#EXTM3U\n#EXT-X-KEY:METHOD=AES-128\n#EXTINF:2,\na.ts\n#EXT-X-ENDLIST",
            "#EXTM3U\n#EXTINF:2,\na.ts","<MPD><Period><ContentProtection/></Period></MPD>"})
        {
            try{MediaManifest.Parse(url,invalid);throw new Exception("Accepted protected or live stream.");}
            catch(NotSupportedException){}
        }
        Console.WriteLine("HLS and DASH smoke checks passed.");
    }
}
