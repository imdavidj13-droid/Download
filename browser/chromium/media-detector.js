// Pure classification helpers. Do not capture request bodies, cookies or authorization headers.
(function(global){
  function safeUrl(value) {
    if(typeof value!=="string"||value.length>8192)return null;
    try{const u=new URL(value);return ["http:","https:"].includes(u.protocol)&&!u.username&&!u.password?u:null;}catch{return null;}
  }
  function xMediaKey(value) {
    const url=safeUrl(value);
    if(!url)return null;
    if(url.hostname==="video.twimg.com"){
      const match=/^\/(ext_tw_video|amplify_video|dm_video)\/(\d+)\//.exec(url.pathname);
      if(match)return match[1]+":"+match[2];
      const gif=/^\/tweet_video\/([\w-]+)\.mp4$/.exec(url.pathname);
      if(gif)return "tweet_video:"+gif[1];
    }
    if(url.hostname==="pbs.twimg.com"){
      const match=/^\/(ext_tw_video|amplify_video|dm_video)_thumb\/(\d+)\//.exec(url.pathname);
      if(match)return match[1]+":"+match[2];
      const gif=/^\/tweet_video_thumb\/([\w-]+)(?:\.[a-z]+)?$/i.exec(url.pathname);
      if(gif)return "tweet_video:"+gif[1];
    }
    return null;
  }
  function uniqueXMediaKey(values) {
    const keys=new Set(values.map(xMediaKey).filter(Boolean));
    return keys.size===1?[...keys][0]:null;
  }
  function isXVideoSource(value) {
    const url=safeUrl(value);
    return !!url&&url.hostname==="video.twimg.com"&&!!xMediaKey(value)&&
      !/\/(?:aud|audio)\//i.test(url.pathname);
  }
  function progressiveX(value) {
    const url=safeUrl(value);
    return url?.hostname==="video.twimg.com" &&
      /^\/(?:(?:ext_tw_video|amplify_video|dm_video)\/\d+\/(?:pu\/)?vid\/(?:(?:avc1|hevc)\/)?\d+x\d+|tweet_video)\/[\w-]+\.mp4$/.test(url.pathname);
  }
  function classify(value,headers=[],requestType="other") {
    const url=safeUrl(value);if(!url)return null;
    const path=url.pathname.toLowerCase();
    const mime=(headers.find(h=>h.name.toLowerCase()==="content-type")?.value||"").split(";")[0].trim().toLowerCase();
    if(/\.(m4s|ts|cmfv|cmfa|aac|vtt|key)$/.test(path)||/^(video\/mp2t|audio\/aac|text\/vtt)$/.test(mime))return null;
    if(/\.m3u8$/.test(path)||["application/vnd.apple.mpegurl","application/x-mpegurl","audio/mpegurl","audio/x-mpegurl"].includes(mime))return {kind:"hls",format:"HLS playlist"};
    if(/\.mpd$/.test(path)||mime==="application/dash+xml")return {kind:"dash",format:"DASH manifest"};
    // XHR video/mp4 is often an individual fragmented MP4 segment, not a file.
    // Do not advertise those as complete downloadable videos.
    if(requestType!=="media"&&!progressiveX(value))return null;
    // X also uses .mp4 for initialization and fragmented delivery.
    if(url.hostname==="video.twimg.com"&&!progressiveX(value))return null;
    if(/\.(mp4|m4v)$/.test(path)||mime==="video/mp4")return {kind:"direct",format:"MP4"};
    if(/\.webm$/.test(path)||mime==="video/webm")return {kind:"direct",format:"WebM"};
    if(/\.mov$/.test(path)||mime==="video/quicktime")return {kind:"direct",format:"MOV"};
    if(/\.ogv$/.test(path)||mime==="video/ogg")return {kind:"direct",format:"OGV"};
    return null;
  }
  function label(value,format) {
    const u=safeUrl(value);if(!u)return format;
    let name=u.pathname.split("/").pop()||"";
    try{name=decodeURIComponent(name);}catch{}
    return (name||format).slice(0,100);
  }
  global.LumenMedia={safeUrl,classify,label,xMediaKey,progressiveX,uniqueXMediaKey,isXVideoSource};
  if(typeof module!=="undefined")module.exports=global.LumenMedia;
})(globalThis);
