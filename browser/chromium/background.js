importScripts("media-detector.js");
const HOST="com.lumen.download", TTL=5*60*1000, MAX=20;
const {safeUrl,classify,label}=LumenMedia;
let serial=Promise.resolve();
function ordered(task){const next=serial.then(task);serial=next.catch(()=>{});return next;}
function key(tab){return "media:"+tab;}
async function read(tab){const k=key(tab);return (await chrome.storage.session.get(k))[k]||null;}
async function put(tab,value){await chrome.storage.session.set({[key(tab)]:value});}
async function options(){return chrome.storage.local.get({videoButton:true,networkDetection:true,excludedHosts:[],excludedTypes:[],intercept:false});}
function excluded(url,hosts){const u=safeUrl(url);return !u||hosts.some(h=>u.hostname===h||u.hostname.endsWith("."+h));}
function blocked(url,settings,name=""){
  const u=safeUrl(url);
  return !u||excluded(url,settings.excludedHosts)||[name,u.pathname].some(x=>settings.excludedTypes.includes(/\.([a-z0-9]+)$/i.exec(x)?.[1]?.toLowerCase()));
}
async function send(action,url,stream=false,filename=""){
  if(action==="download"&&!safeUrl(url))return {ok:false,message:"No supported direct HTTP(S) URL."};
  try{return await chrome.runtime.sendNativeMessage(HOST,{version:1,action,...(url?{url}:{}),...(stream?{stream:true}:{}),...(filename?{filename}:{})});}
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
  if(d.frameId!==0||d.tabId<0)return;
  ordered(()=>put(d.tabId,{documentId:d.documentId||null,page:d.url,items:[]})).catch(()=>{});
}
chrome.webNavigation.onCommitted.addListener(navigation);
chrome.webNavigation.onHistoryStateUpdated.addListener(navigation);
chrome.tabs.onRemoved.addListener(tab=>ordered(()=>chrome.storage.session.remove(key(tab))).catch(()=>{}));
chrome.tabs.onReplaced.addListener((added,removed)=>ordered(()=>chrome.storage.session.remove([key(added),key(removed)])).catch(()=>{}));
chrome.storage.onChanged.addListener((changes,area)=>{
  if(area!=="local"||!["videoButton","networkDetection","excludedHosts","excludedTypes"].some(k=>k in changes))return;
  ordered(async()=>{const all=await chrome.storage.session.get(null);await chrome.storage.session.remove(Object.keys(all).filter(k=>k.startsWith("media:")));}).catch(()=>{});
});
chrome.webRequest.onHeadersReceived.addListener(d=>{
  if(d.tabId<0||d.frameId!==0||!d.documentId||d.statusCode<200||d.statusCode>=300||d.method!=="GET")return;
  const type=classify(d.url,d.responseHeaders||[],d.type);
  if(!type)return;
  ordered(async()=>{
    const settings=await options();
    if(!settings.videoButton||!settings.networkDetection||blocked(d.url,settings))return;
    const frame=await chrome.webNavigation.getFrame({tabId:d.tabId,frameId:0}).catch(()=>null);
    if(!frame||frame.documentId!==d.documentId||excluded(frame.url,settings.excludedHosts))return;
    let current=await read(d.tabId);
    if(!current||current.documentId!==frame.documentId||current.page!==frame.url)current={documentId:frame.documentId,page:frame.url,items:[]};
    const now=Date.now();
    current.items=current.items.filter(x=>now-x.seen<TTL&&x.url!==d.url);
    current.items.unshift({url:d.url,...type,name:label(d.url,type.format),seen:now});
    current.items=current.items.slice(0,MAX);
    await put(d.tabId,current);
    // Content script re-queries the document-scoped cache; do not broadcast URLs.
    chrome.tabs.sendMessage(d.tabId,{action:"mediaChanged"},{documentId:frame.documentId}).catch(()=>{});
  }).catch(()=>{});
},{urls:["http://*/*","https://*/*"],types:["media","xmlhttprequest","other"]},["responseHeaders"]);
async function candidates(sender){
  const settings=await options();
  if(!settings.videoButton||!settings.networkDetection||sender.frameId!==0||!sender.documentId||!sender.tab||excluded(sender.url,settings.excludedHosts))return [];
  const frame=await chrome.webNavigation.getFrame({tabId:sender.tab.id,frameId:0}).catch(()=>null);
  if(!frame||frame.documentId!==sender.documentId||frame.url!==sender.url)return [];
  const cache=await read(sender.tab.id);
  if(!cache||cache.documentId!==sender.documentId||cache.page!==frame.url)return [];
  return cache.items.filter(x=>Date.now()-x.seen<TTL&&!blocked(x.url,settings));
}
chrome.runtime.onMessage.addListener((message,sender,reply)=>{
  if(sender.id!==chrome.runtime.id)return false;
  if(message?.action==="ping"&&sender.url===chrome.runtime.getURL("popup.html")){
    send("ping").then(reply);return true;
  }
  if(!sender.tab||sender.frameId!==0)return false;
  if(message?.action==="candidates"){ordered(()=>candidates(sender)).then(reply,()=>reply([]));return true;}
  if(message?.action==="download"){
    (async()=>{
      const settings=await options();
      if(!settings.videoButton||blocked(message.url,settings)||excluded(sender.url,settings.excludedHosts))return {ok:false,message:"Video detection disabled on this site."};
      if(message.network===true){
        const list=await ordered(()=>candidates(sender));
        const source=list.find(x=>x.url===message.url);
        if(!source)return {ok:false,message:"Source expired."};
        return send("download",message.url,source.kind!=="direct");
      }
      const source=classify(message.url,[],"media");
      if(!source)return {ok:false,message:"Unsupported video source."};
      return send("download",message.url,source.kind!=="direct");
    })().then(reply,()=>reply({ok:false,message:"Could not contact Lumen."}));return true;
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
