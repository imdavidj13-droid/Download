const assert=require("node:assert/strict");
const {classify,safeUrl,label,xMediaKey,progressiveX,uniqueXMediaKey,isXVideoSource}=require("../../browser/chromium/media-detector.js");
assert.equal(classify("https://cdn.example/video.mp4?token=example",[],"media").format,"MP4");
assert.equal(classify("https://cdn.example/video?id=1",[{name:"Content-Type",value:"video/webm; charset=binary"}],"media").format,"WebM");
assert.equal(classify("https://cdn.example/master.m3u8",[],"xmlhttprequest").kind,"hls");
assert.equal(classify("https://cdn.example/manifest",[{name:"content-type",value:"application/dash+xml"}],"xmlhttprequest").kind,"dash");
assert.equal(classify("https://cdn.example/part.mp4",[],"xmlhttprequest"),null);
assert.equal(classify("https://cdn.example/chunk.m4s",[],"media"),null);
assert.equal(classify("https://cdn.example/chunk.ts",[{name:"content-type",value:"video/mp2t"}],"media"),null);
assert.equal(safeUrl("blob:https://example.com/id"),null);
assert.equal(safeUrl("https://user:pass@example.com/video.mp4"),null);
assert.equal(label("https://cdn.example/video.mp4?private=token","MP4"),"video.mp4");
const xMovie="https://video.twimg.com/ext_tw_video/123/pu/vid/avc1/1280x720/video.mp4";
assert.equal(classify(xMovie,[],"xmlhttprequest").kind,"direct");
assert.equal(xMediaKey("https://pbs.twimg.com/ext_tw_video_thumb/123/pu/img/poster.jpg?name=small"),xMediaKey(xMovie));
assert.equal(xMediaKey("https://pbs.twimg.com/amplify_video_thumb/123/img/poster.jpg")===xMediaKey(xMovie),false);
assert.equal(progressiveX("https://video.twimg.com/ext_tw_video/123/pu/vid/avc1/1280x720/chunk/init.mp4"),false);
assert.equal(classify("https://video.twimg.com/ext_tw_video/123/pu/vid/avc1/1280x720/chunk/init.mp4",[],"media"),null);
const poster="https://pbs.twimg.com/ext_tw_video_thumb/123/pu/img/poster.jpg";
assert.equal(uniqueXMediaKey([poster,poster+"?name=small",xMovie]),"ext_tw_video:123");
assert.equal(uniqueXMediaKey([poster,"https://pbs.twimg.com/ext_tw_video_thumb/456/pu/img/poster.jpg"]),null);
assert.equal(isXVideoSource("https://video.twimg.com/ext_tw_video/123/pu/pl/master.m3u8"),true);
assert.equal(isXVideoSource("https://video.twimg.com/ext_tw_video/123/pu/pl/aud/audio.m3u8"),false);
assert.equal(isXVideoSource(poster),false);
console.log("Media classification and X media ID tests passed.");

// Exercise the real worker with mocked browser events and a native host spy.
async function handoff(){
  const event=()=>({addListener(handler){this.fire=handler;}});
  const frame={url:"https://example.org/watch",documentId:"document-a"};
  const sender={...frame,tab:{id:42},frameId:0,id:"extension"};
  const session={},sent=[];
  const chrome={downloads:{onCreated:event()},
    runtime:{id:sender.id,onInstalled:event(),onMessage:event(),async sendNativeMessage(host,message){
      sent.push(message);return {ok:true};
    }},
    storage:{onChanged:event(),local:{get:async defaults=>defaults},
      session:{get:async()=>session,set:async update=>Object.assign(session,update)}},
    contextMenus:{onClicked:event()},
    webNavigation:{onCommitted:event(),onHistoryStateUpdated:event(),getFrame:async()=>frame},
    tabs:{onRemoved:event(),onReplaced:event(),sendMessage:async()=>{}},
    webRequest:{onHeadersReceived:event()}
  };
  require("node:vm").runInNewContext(require("node:fs").readFileSync(
    require.resolve("../../browser/chromium/background.js"),"utf8"),
    {chrome,importScripts(){},LumenMedia:{classify,safeUrl,label,xMediaKey,isXVideoSource}});
  const request=message=>new Promise(resolve=>assert.equal(chrome.runtime.onMessage.fire(message,sender,resolve),true));
  const url="https://cdn.example/media?id=12";
  chrome.webRequest.onHeadersReceived.fire({url,tabId:42,frameId:0,documentId:frame.documentId,
    statusCode:200,method:"GET",type:"xmlhttprequest",responseHeaders:[{name:"content-type",value:"application/dash+xml"}]});
  assert.equal((await request({action:"candidates"}))[0].kind,"dash");
  assert.equal((await request({action:"download",network:true,url})).ok,true);
  assert.equal(sent[0].stream,true);
  assert.equal(sent[0].url,url);
  assert.equal((await request({action:"inspect",url,network:true})).ok,true);
  assert.equal(sent.at(-1).action,"inspect");
  const quality={index:1,height:720,rate:2000000};
  assert.equal((await request({action:"download",url,network:true,quality})).ok,true);
  assert.equal(sent.at(-1).quality.height,720);
  frame.documentId="document-b";
  assert.equal((await request({action:"download",network:true,url})).ok,false);
  assert.equal(sent.length,3);
  sender.documentId=frame.documentId;
  await request({action:"download",network:false,url:"https://cdn.example/master.m3u8"});
  assert.equal(sent.at(-1).stream,true);
  await request({action:"download",network:false,url:"https://cdn.example/movie.mp4"});
  assert.equal(sent.at(-1).stream,undefined);
  // X navigates between the feed and individual posts using the History API.
  // A cached browser sender URL may still refer to the feed, but the explicit
  // document identity must be the same.
  frame.url=sender.url="https://x.com/home";
  const manifest="https://video.twimg.com/ext_tw_video/123/pu/pl/master.m3u8";
  chrome.webNavigation.onCommitted.fire({tabId:42,frameId:0,documentId:frame.documentId,url:frame.url});
  chrome.webRequest.onHeadersReceived.fire({url:manifest,tabId:42,frameId:0,documentId:frame.documentId,
    statusCode:200,method:"GET",type:"xmlhttprequest",responseHeaders:[]});
  assert.equal((await request({action:"candidates"}))[0].url,manifest);
  frame.url="https://x.com/user/status/123";
  assert.equal((await request({action:"inspect",network:true,url:manifest})).ok,true);
  chrome.webNavigation.onCommitted.fire({tabId:42,frameId:0,documentId:frame.documentId,url:frame.url});
  assert.equal((await request({action:"candidates"}))[0].url,manifest);
  sender.url=frame.url;
  const timing="https://video.twimg.com/ext_tw_video/123/pu/pl/variant.m3u8";
  assert.equal((await request({action:"inspect",network:true,timing:true,url:timing})).ok,true);
  assert.equal((await request({action:"inspect",network:true,url:timing})).ok,false);
  assert.equal((await request({action:"inspect",timing:true,url:"https://video.twimg.com/ext_tw_video/123/pu/pl/aud/audio.m3u8"})).ok,false);
  const before=sent.length;
  frame.documentId="document-c";
  assert.equal((await request({action:"inspect",network:true,timing:true,url:manifest})).ok,false);
  assert.equal(sent.length,before);
  frame.documentId=sender.documentId;
  frame.url="https://example.org/other";
  assert.equal((await request({action:"inspect",network:true,timing:true,url:manifest})).ok,false);
  assert.equal(sent.length,before);
  console.log("Document-scoped media handoff and X in-page navigation tests passed.");
}
handoff().catch(error=>{console.error(error);process.exitCode=1;});
async function interception(){
  const event={addListener(){}};
  const calls=[];
  let accept=false;
  const chrome={
    downloads:{onCreated:{addListener(fn){this.fire=fn;}},pause:async()=>calls.push("pause"),
      resume:async()=>calls.push("resume"),cancel:async()=>calls.push("cancel")},
    runtime:{onInstalled:event,onMessage:event,async sendNativeMessage(host,message){
      calls.push(message.action);return {ok:accept};
    }},
    storage:{onChanged:event,local:{get:async defaults=>({...defaults,intercept:true,excludedTypes:["pdf"],excludedHosts:["private.example"]})}},
    contextMenus:{onClicked:event},webNavigation:{onCommitted:event,onHistoryStateUpdated:event},
    tabs:{onRemoved:event,onReplaced:event},webRequest:{onHeadersReceived:event}
  };
  require("node:vm").runInNewContext(require("node:fs").readFileSync(
    require.resolve("../../browser/chromium/background.js"),"utf8"),
    {chrome,importScripts(){},LumenMedia:{classify,safeUrl,label}});
  const item={url:"https://example.org/data",id:2,state:"in_progress"};
  for(const extra of [{referrer:"https://private.example/page"},{filename:"file.PDF"},{incognito:true}])
    await chrome.downloads.onCreated.fire({...item,...extra});
  assert.deepEqual(calls,[]);
  await chrome.downloads.onCreated.fire(item);
  accept=true;
  await chrome.downloads.onCreated.fire(item);
  assert.deepEqual(calls,["pause","intercept","resume","pause","intercept","cancel"]);
  console.log("Browser interception and fallback tests passed.");
}
interception().catch(error=>{console.error(error);process.exitCode=1;});
