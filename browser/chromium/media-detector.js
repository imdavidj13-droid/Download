// Pure classification helpers. Do not capture request bodies, cookies or authorization headers.
(function(global){
  function safeUrl(value) {
    if(typeof value!=="string"||value.length>8192)return null;
    try{const u=new URL(value);return ["http:","https:"].includes(u.protocol)&&!u.username&&!u.password?u:null;}catch{return null;}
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
    if(requestType!=="media")return null;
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
  global.LumenMedia={safeUrl,classify,label};
  if(typeof module!=="undefined")module.exports=global.LumenMedia;
})(globalThis);
