importScripts("media-detector.js");
const HOST="com.lumen.download", TTL=30*60*1000, MAX=128;
const {safeUrl,classify,label}=LumenMedia;
let serial=Promise.resolve();
function ordered(task){const next=serial.then(task);serial=next.catch(()=>{});return next;}
function key(tab,frame=0){return "media:"+tab+(frame?":"+frame:"");}
async function read(tab,frame){const k=key(tab,frame);return (await chrome.storage.session.get(k))[k]||null;}
async function put(tab,frame,value){await chrome.storage.session.set({[key(tab,frame)]:value});}
async function options(){return chrome.storage.local.get({videoButton:true,networkDetection:true,excludedHosts:[],excludedTypes:[],intercept:false});}
function excluded(url,hosts){const u=safeUrl(url);return !u||hosts.some(h=>u.hostname===h||u.hostname.endsWith("."+h));}
function blocked(url,settings,name=""){
  const u=safeUrl(url);
  return !u||excluded(url,settings.excludedHosts)||[name,u.pathname].some(x=>settings.excludedTypes.includes(/\.([a-z0-9]+)$/i.exec(x)?.[1]?.toLowerCase()));
}
async function send(action,url,stream=false,filename="",quality){
  if(action==="download"&&!safeUrl(url))return {ok:false,message:"No supported direct HTTP(S) URL."};
  try{return await chrome.runtime.sendNativeMessage(HOST,{version:1,action,...(url?{url}:{}),...(stream?{stream:true}:{}),...(filename?{filename}:{}),...(quality?{quality}:{})});}
  catch{return {ok:false,message:"Open Lumen and register the native host first."};}
}
chrome.runtime.onInstalled.addListener(()=>chrome.contextMenus.removeAll(()=>chrome.contextMenus.create({id:"lumen-download",title:"Download with Lumen",contexts:["link","video","audio"]})));
chrome.contextMenus.onClicked.addListener(async info=>{
  if(info.menuItemId!=="lumen-download")return;
  const settings=await options();
  if(blocked(info.linkUrl||info.srcUrl,settings)||excluded(info.pageUrl,settings.excludedHosts))return;
  const result=await send("download",info.linkUrl||info.srcUrl);
  await chrome.storage.session.set({lastResult:result.message});
  await chrome.action.setBadgeText({text:result.ok?"OK":"!"});
});
function navigation(d){
  if(d.tabId<0)return;
  ordered(async()=>{
    const prior=await read(d.tabId,d.frameId);
    const preserve=!!d.documentId&&prior?.documentId===d.documentId&&
      xPage(prior.page)&&xPage(d.url)&&safeUrl(prior.page).origin===safeUrl(d.url).origin;
    await put(d.tabId,d.frameId,{documentId:d.documentId||null,page:d.url,items:preserve?prior.items:[]});
  }).catch(()=>{});
}
chrome.webNavigation.onCommitted.addListener(navigation);
async function clearTabs(...tabs){
  const all=await chrome.storage.session.get(null);
  await chrome.storage.session.remove(Object.keys(all).filter(k=>tabs.some(tab=>k===key(tab)||k.startsWith(key(tab)+":"))));
}
chrome.tabs.onRemoved.addListener(tab=>ordered(()=>clearTabs(tab)).catch(()=>{}));
chrome.tabs.onReplaced.addListener((added,removed)=>ordered(()=>clearTabs(added,removed)).catch(()=>{}));
function sameUrl(a,b){
  const first=safeUrl(a),second=safeUrl(b);
  return !!first&&!!second&&first.href.split("#")[0]===second.href.split("#")[0];
}
const xHosts=new Set(["x.com","twitter.com","www.x.com","www.twitter.com"]);
function xPage(value){return xHosts.has(safeUrl(value)?.hostname);}
function currentPage(frame,sender){
  if(!currentDocument(frame,sender.documentId))return false;
  if(sameUrl(frame.url,sender.url))return true;
  // A History API navigation can change the URL without replacing the
  // content-script document. Accept that mismatch only with matching,
  // explicit document IDs and the same X origin.
  return !!frame.documentId&&frame.documentId===sender.documentId&&
    xPage(frame.url)&&xPage(sender.url)&&safeUrl(frame.url).origin===safeUrl(sender.url).origin;
}
async function frameFor(tab,frameId){
  return chrome.webNavigation.getFrame({tabId:tab,frameId}).catch(()=>null);
}
function currentDocument(frame,documentId){
  return frame&&(!frame.documentId||!documentId||frame.documentId===documentId);
}
chrome.storage.onChanged.addListener((changes,area)=>{
  if(area!=="local"||!["videoButton","networkDetection","excludedHosts","excludedTypes"].some(k=>k in changes))return;
  ordered(async()=>{const all=await chrome.storage.session.get(null);await chrome.storage.session.remove(Object.keys(all).filter(k=>k.startsWith("media:")));}).catch(()=>{});
});
chrome.webRequest.onHeadersReceived.addListener(d=>{
  if(d.tabId<0||d.frameId<0||d.statusCode<200||d.statusCode>=300||d.method!=="GET")return;
  const type=classify(d.url,d.responseHeaders||[],d.type);
  if(!type)return;
  ordered(async()=>{
    const settings=await options();
    if(!settings.videoButton||!settings.networkDetection||blocked(d.url,settings))return;
    const frame=await frameFor(d.tabId,d.frameId);
    if(!currentDocument(frame,d.documentId)||excluded(frame.url,settings.excludedHosts))return;
    // Some worker requests lack a document ID. Require their origin to match the frame.
    if(!d.documentId&&safeUrl(d.documentUrl||d.initiator||d.originUrl)?.origin!==safeUrl(frame.url)?.origin)return;
    const documentId=frame.documentId||null;
    let current=await read(d.tabId,d.frameId);
    if(!current||current.documentId!==documentId)current={documentId,page:frame.url,items:[]};
    const now=Date.now();
    const header=name=>d.responseHeaders?.find(h=>h.name.toLowerCase()===name)?.value;
    const size=Number(d.statusCode===206?/\/(\d+)$/.exec(header("content-range")||"")?.[1]:header("content-length"));
    current.items=current.items.filter(x=>now-x.seen<TTL&&x.url!==d.url);
    current.items.unshift({url:d.url,...type,bytes:type.kind==="direct"&&Number.isSafeInteger(size)&&size>0?size:null,page:frame.url,name:label(d.url,type.format),seen:now});
    current.items=current.items.slice(0,MAX);
    await put(d.tabId,d.frameId,current);
    chrome.tabs.sendMessage(d.tabId,{action:"mediaChanged"},{frameId:d.frameId}).catch(()=>{});
  }).catch(()=>{});
},{urls:["http://*/*","https://*/*"],types:["media","xmlhttprequest","other"]},["responseHeaders"]);
async function candidates(sender){
  const settings=await options();
  if(!settings.videoButton||!settings.networkDetection||!sender.tab||excluded(sender.url,settings.excludedHosts)||
     (sender.tab.url&&excluded(sender.tab.url,settings.excludedHosts)))return [];
  const frame=await frameFor(sender.tab.id,sender.frameId);
  if(!currentPage(frame,sender)||excluded(frame.url,settings.excludedHosts))return [];
  const cache=await read(sender.tab.id,sender.frameId);
  if(!cache||cache.documentId!==(frame.documentId||null))return [];
  return cache.items.filter(x=>Date.now()-x.seen<TTL&&!blocked(x.url,settings)&&
    (sameUrl(x.page,frame.url)||xPage(x.page)&&xPage(frame.url)&&safeUrl(x.page).origin===safeUrl(frame.url).origin&&LumenMedia.xMediaKey?.(x.url)));
}
chrome.runtime.onMessage.addListener((message,sender,reply)=>{
  if(sender.id!==chrome.runtime.id)return false;
  if(message?.action==="ping"&&sender.url===chrome.runtime.getURL("popup.html")){
    send("ping").then(reply);return true;
  }
  if(message?.action==="diagnostics"&&sender.url===chrome.runtime.getURL("popup.html")){
    (async()=>{
      const [tab]=await chrome.tabs.query({active:true,lastFocusedWindow:true});
      if(!tab?.id)return [];
      const frames=await chrome.webNavigation.getAllFrames({tabId:tab.id})||[];
      const results=await Promise.allSettled(frames.map(frame=>chrome.tabs.sendMessage(tab.id,
        {action:"diagnosePlayers"},{frameId:frame.frameId})));
      return results.flatMap(result=>result.status==="fulfilled"&&Array.isArray(result.value)?result.value:[]);
    })().then(reply,()=>reply([]));
    return true;
  }
  if(!sender.tab)return false;
  if(message?.action==="candidates"){ordered(()=>candidates(sender)).then(reply,()=>reply([]));return true;}
  if(["download","inspect"].includes(message?.action)){
    (async()=>{
      const settings=await options();
      const failure=message=>({ok:false,message});
      if(!settings.videoButton||blocked(message.url,settings)||excluded(sender.url,settings.excludedHosts)||
         (sender.tab.url&&excluded(sender.tab.url,settings.excludedHosts)))return failure("Video detection disabled on this site.");
      let source;
      const frame=await frameFor(sender.tab.id,sender.frameId);
      if(!currentPage(frame,sender)||excluded(frame.url,settings.excludedHosts))
        return failure("The browser page changed. Reopen the video menu.");
      if(message.network===true){
        const list=await ordered(()=>candidates(sender));
        source=list.find(x=>x.url===message.url);
      }
      // The content script can independently observe the identical URL in
      // Resource Timing. Preserve that provenance if the network cache rotates.
      if(!source&&message.timing===true){
        if(settings.networkDetection&&xPage(frame.url)&&LumenMedia.isXVideoSource(message.url))
          source=classify(message.url,[],"xmlhttprequest");
      }
      if(!source&&message.network!==true&&message.timing!==true)source=classify(message.url,[],"media");
      if(!source)return failure("This source is no longer available.");
      const stream=source.kind!=="direct";
      if(message.action==="inspect"&&!stream)return failure("This video is a direct file.");
      const choice=message.quality;
      if(choice&&(!stream||!Number.isInteger(choice.index)||choice.index<0||choice.index>=512||
          !Number.isInteger(choice.height)||choice.height<0||choice.height>16384||
          !Number.isSafeInteger(choice.rate)||choice.rate<0))return failure("Invalid quality choice.");
      const filename=message.action==="download"&&typeof message.filename==="string"?message.filename.slice(0,144):"";
      return send(message.action,message.url,stream,filename,choice&&{index:choice.index,height:choice.height,rate:choice.rate,seconds:choice.seconds,estimatedBytes:choice.estimatedBytes});
    })().then(reply,()=>reply({ok:false,message:"Could not contact Lumen."}));
    return true;
  }
  return false;
});

// Only surrender the browser job after durable desktop acceptance.
chrome.downloads.onCreated.addListener(async item=>{
  if(item.state!=="in_progress"||item.paused||item.incognito||item.byExtensionId)return;
  const settings=await options();
  const url=item.finalUrl||item.url;
  const name=(item.filename||"").split(/[\\/]/).pop().slice(0,255);
  if(!settings.intercept||blocked(url,settings,name)||blocked(item.url,settings,name)||
     (item.referrer&&excluded(item.referrer,settings.excludedHosts)))return;
  let paused=false;
  try{
    await chrome.downloads.pause(item.id);
    paused=true;
    const accepted=await send("intercept",url,false,name);
    if(accepted?.ok){
      await chrome.downloads.cancel(item.id);
      paused=false;
    }
  }catch{/* A completed or cancelled browser item can no longer be controlled. */}
  finally{
    if(paused)await chrome.downloads.resume(item.id).catch(()=>{});
  }
});
