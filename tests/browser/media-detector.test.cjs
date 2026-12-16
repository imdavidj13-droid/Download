const assert=require("node:assert/strict");
const {classify,safeUrl,label}=require("../../browser/chromium/media-detector.js");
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
console.log("Media classification tests passed.");

// Exercise the real worker with mocked browser events and a native host spy.
async function handoff(){
  const event=()=>({addListener(handler){this.fire=handler;}});
  const frame={url:"https://example.org/watch",documentId:"document-a"};
  const sender={...frame,tab:{id:42},frameId:0,id:"extension"};
  const session={},sent=[];
  const chrome={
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
    {chrome,importScripts(){},LumenMedia:{classify,safeUrl,label}});
  const request=message=>new Promise(resolve=>assert.equal(chrome.runtime.onMessage.fire(message,sender,resolve),true));
  const url="https://cdn.example/media?id=12";
  chrome.webRequest.onHeadersReceived.fire({url,tabId:42,frameId:0,documentId:frame.documentId,
    statusCode:200,method:"GET",type:"xmlhttprequest",responseHeaders:[{name:"content-type",value:"application/dash+xml"}]});
  assert.equal((await request({action:"candidates"}))[0].kind,"dash");
  assert.equal((await request({action:"download",network:true,url})).ok,true);
  assert.equal(sent[0].stream,true);
  assert.equal(sent[0].url,url);
  frame.documentId="document-b";
  assert.equal((await request({action:"download",network:true,url})).ok,false);
  assert.equal(sent.length,1);
  await request({action:"download",network:false,url:"https://cdn.example/master.m3u8"});
  assert.equal(sent[1].stream,true);
  await request({action:"download",network:false,url:"https://cdn.example/movie.mp4"});
  assert.equal(sent[2].stream,undefined);
  console.log("Document-scoped media handoff tests passed.");
}
handoff().catch(error=>{console.error(error);process.exitCode=1;});
