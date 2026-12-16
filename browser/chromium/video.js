// Direct media and document-scoped network candidates. No protected media extraction.
(()=>{
  const known=new Map(), protectedPlayers=new WeakSet();
  let diagnostics=false;
  let family=null,menuVideo=null,menuIdentity=null;
  const associations=new WeakMap(),xBindings=new WeakMap();
  const observedTiming=new Map();
  let lastTimingScan=0;
  const sourceTTL=30*60*1000;
  try{performance.setResourceTimingBufferSize(2000);}catch{}
  const reasons=new WeakMap();
  const xSite=["x.com","twitter.com","www.x.com","www.twitter.com"].includes(location.hostname);
  let types=[],enabled=false,excluded=[],network=true,candidates=[],scheduled=false,menu=null,loading=false;
  const root=document.createElement("div");root.style.cssText="position:fixed;inset:0;pointer-events:none;z-index:2147483646";
  const shadow=root.attachShadow({mode:"closed"});
  const style=document.createElement("style");
  style.textContent="button{pointer-events:auto;border:1px solid #ffffff26;background:#21243a;color:#fff;font:600 12px/1.4 system-ui;padding:7px 11px;border-radius:6px;box-shadow:0 2px 8px #0005;cursor:pointer}button:focus-visible{outline:2px solid #c4b5fd;outline-offset:2px}button:disabled{opacity:.6;cursor:default}.anchor{position:absolute;white-space:nowrap;background:#7435c5;border-radius:10px;padding:8px 13px}.anchor:hover{background:#8b4de0}.menu button:hover{background:#39295f}.menu{position:absolute;pointer-events:auto;width:290px;max-height:320px;overflow:auto;background:#141725;color:#f4f3f9;border:1px solid #444052;border-radius:14px;padding:14px;font:12px/1.5 system-ui;box-shadow:0 6px 20px #0006}.menu button{display:block;width:100%;margin-top:6px;text-align:left;overflow-wrap:anywhere;box-shadow:none}.menu p{margin:5px 0;color:#b8bdcc}.menu strong{font-size:13px}";
  shadow.append(style);document.documentElement.append(root);
  function workerMedia(v){return typeof MediaSourceHandle!=="undefined"&&v.srcObject instanceof MediaSourceHandle;}
  function protectedVideo(v){return !!v.mediaKeys||!!v.srcObject&&!workerMedia(v)||protectedPlayers.has(v);}
  function direct(v){
    if(protectedVideo(v))return null;
    const u=LumenMedia.safeUrl(v.currentSrc||v.src||"");
    if(!u||excluded.some(h=>u.hostname===h||u.hostname.endsWith("."+h))||types.includes(/\.([a-z0-9]+)$/i.exec(u.pathname)?.[1]?.toLowerCase()))return null;
    const ownKind=LumenMedia.classify(u.href,[],"media");
    const kind=ownKind||candidates.find(c=>c.url===u.href&&c.kind==="direct");
    return kind?{url:u.href,...kind,name:LumenMedia.label(u.href,kind.format)+(v.videoHeight&&kind.kind==="direct"?" · "+v.videoWidth+"×"+v.videoHeight:""),network:!ownKind}:null;
  }
  function excludedHere(){return excluded.some(h=>location.hostname===h||location.hostname.endsWith("."+h));}
  function closeMenu(){menu?.remove();menu=null;menuVideo=null;menuIdentity=null;}
  async function fetchCandidates(){
    if(loading||!enabled||!network||excludedHere()){if(!enabled||!network||excludedHere())candidates=[];return;}
    loading=true;
    try{const list=await chrome.runtime.sendMessage({action:"candidates"});if(Array.isArray(list))candidates=list;}catch{/* A sleeping worker is not proof that a known source vanished. */}
    finally{loading=false;schedule();}
  }
  function visible(v){const r=v.getBoundingClientRect();return r.width>=140&&r.height>=80&&r.bottom>40&&r.top<innerHeight-40&&r.right>0&&r.left<innerWidth;}
  function posterKey(v){
    const own=LumenMedia.xMediaKey(v.poster)||LumenMedia.xMediaKey(v.getAttribute("poster"))||LumenMedia.xMediaKey(v.currentSrc);
    if(own)return own;
    const container=v.closest('[data-testid="videoPlayer"], [data-testid="videoComponent"]');
    const urls=[];
    if(container){
    for(const img of container.querySelectorAll("img"))urls.push(img.currentSrc,img.src);
    // Some X layouts use a poster background instead of an img element.
    for(const node of [container,...container.querySelectorAll('[style*="background-image"]')]){
      const css=node.style.backgroundImage;
      for(const match of css.matchAll(/url\(["']?([^"')]+)["']?\)/g))urls.push(match[1]);
    }
    }
    const keys=new Set(urls.map(LumenMedia.xMediaKey).filter(Boolean));
    if(keys.size>1){xBindings.delete(v);return null;}
    if(keys.size===1)return [...keys][0];
    // Posters are often removed once playback begins. Retain the previously
    // verified ID only for the same media object and the same timeline post.
    const binding=xBindings.get(v),source=v.currentSrc||v.src||v.srcObject;
    if(binding&&source&&binding.source===source&&binding.post===postIdentity(v))return binding.key;
    return null;
  }
  function postIdentity(v){
    const article=v.closest("article");
    return article?.querySelector('a[href*="/status/"] time')?.closest("a")?.getAttribute("href")||article||null;
  }
  function identity(v){return JSON.stringify([location.origin,v.currentSrc||v.src||"",posterKey(v)]);}
  function allowedSource(c){
    const url=LumenMedia.safeUrl(c.url);
    return url&&!excluded.some(h=>url.hostname===h||url.hostname.endsWith("."+h))&&
      !types.includes(/\.([a-z0-9]+)$/i.exec(url.pathname)?.[1]?.toLowerCase());
  }
  function timingSources(){
    if(!xSite)return [];
    const now=Date.now();
    if(now-lastTimingScan>=750){
    lastTimingScan=now;
    for(const entry of performance.getEntriesByType("resource")){
      if(!LumenMedia.xMediaKey(entry.name)||entry.responseStatus>=400||!LumenMedia.isXVideoSource(entry.name))continue;
      const type=LumenMedia.classify(entry.name,[],"xmlhttprequest");
      if(!type||!allowedSource({url:entry.name}))continue;
      // Use the original request timestamp; polling must not renew old URLs.
      const seen=performance.timeOrigin+entry.startTime;
      if(now-seen<sourceTTL)observedTiming.set(entry.name,{url:entry.name,...type,timing:true,seen});
    }
    }
    for(const [url,item] of observedTiming)if(now-item.seen>=sourceTTL||!allowedSource(item))observedTiming.delete(url);
    while(observedTiming.size>256)observedTiming.delete(observedTiming.keys().next().value);
    return [...observedTiming.values()];
  }
  function sources(v){
    if(protectedVideo(v)){associations.delete(v);xBindings.delete(v);return [];}
    const own=direct(v);
    if(own)return [{...own,network:!!own.network,bytes:candidates.find(c=>c.url===own.url)?.bytes}];
    if(!network)return [];
    const id=identity(v);
    const previous=associations.get(v);
    if(previous&&previous.identity!==id)associations.delete(v);
    if(xSite){
      const key=posterKey(v);
      // Exact media IDs are sufficient even when the player has paused, ended
      // or is waiting for metadata. Never guess from unrelated timeline posts.
      if(!key)return [];
      const found=[...timingSources(),...candidates.filter(c=>LumenMedia.isXVideoSource(c.url)&&Date.now()-c.seen<sourceTTL).map(c=>({...c,network:true}))];
      const merged=new Map();
      for(const item of found){
        if(LumenMedia.xMediaKey(item.url)!==key||!allowedSource(item))continue;
        const prior=merged.get(item.url);
        merged.set(item.url,{...prior,...item,timing:!!(prior?.timing||item.timing),network:!!(prior?.network||item.network)});
      }
      const matched=[...merged.values()];
      const source=v.currentSrc||v.src||v.srcObject;
      if(matched.length&&source)xBindings.set(v,{key,source,post:postIdentity(v)});
      return matched;
    }
    if(!(v.currentSrc.startsWith("blob:")||workerMedia(v)))return [];
    const players=[...document.querySelectorAll("video")].filter(player=>player.isConnected);
    if(players.length!==1)return [];
    const manifests=candidates.filter(c=>c.kind!=="direct"&&allowedSource(c));
    let result=[];
    if(manifests.length===1)result=[{...manifests[0],network:true}];
    else if(manifests.length>=2&&manifests.length<=6){
      const signature=JSON.stringify([location.href,v.currentSrc,...manifests.map(source=>source.url).sort()]);
      if(family?.signature!==signature||family.video!==v){
        family={video:v,signature,items:[]};
        void resolveFamily(family,manifests);
      }
      result=family.items;
    }
    if(result.length){associations.set(v,{identity:id,urls:result});return result;}
    // A temporarily empty cache must not link a recycled player to old media.
    // Reuse only still-observed URLs for the unchanged single player.
    const saved=associations.get(v);
    return saved?.identity===id?saved.urls.filter(c=>manifests.some(m=>m.url===c.url)):[];
  }
  function metadata(seconds,bytes,estimated){
    const parts=[];
    if(Number.isFinite(seconds)&&seconds>0){
      const whole=Math.round(seconds);
      const minutes=Math.floor(whole/60);
      parts.push(minutes+":"+String(whole%60).padStart(2,"0"));
    }
    if(Number.isFinite(bytes)&&bytes>0){
      const value=bytes>=1e9?(bytes/1e9).toFixed(2)+" GB":(bytes/1e6).toFixed(bytes>=1e7?0:2)+" MB";
      parts.push((estimated?"≈ ":"")+value);
    }
    return parts.join(" · ");
  }
  function ask(action,item,quality,filename){
    return chrome.runtime.sendMessage({action,url:item.url,network:item.network,timing:item.timing,quality,filename});
  }
  async function resolveFamily(group,manifests){
    try{
      const inspected=[];
      for(const source of manifests){
        if(family!==group)return;
        const item={...source,network:true};
        const reply=await ask("inspect",item);
        if(!reply?.ok||!reply.qualities?.length)return;
        inspected.push({...item,qualities:reply.qualities});
      }
      // A master and its child playlists share the same track identities.
      // A second independent video or unresolved playlist stays ambiguous.
      const root=inspected.find(item=>{
        const tracks=new Set(item.qualities.flatMap(quality=>[quality.trackKey,quality.audioKey]).filter(Boolean));
        return inspected.every(candidate=>candidate.qualities.every(quality=>tracks.has(quality.trackKey)));
      });
      if(family===group&&root)group.items=[root];
    }catch{/* No verified association. */}
    finally{schedule();}
  }
  async function openMenu(video,button){
    closeMenu();
    const list=sources(video);
    if(!list.length)return;
    const panel=document.createElement("div");panel.className="menu";
    panel.setAttribute("aria-label","Download video quality");
    const title=document.createElement("strong");title.textContent="Download video";panel.append(title);
    const hint=document.createElement("p");hint.setAttribute("role","status");
    hint.textContent="Checking available qualities…";panel.append(hint);
    const options=document.createElement("div");panel.append(options);
    const dismiss=document.createElement("button");dismiss.textContent="Close";dismiss.addEventListener("click",closeMenu);panel.append(dismiss);
    const r=button.getBoundingClientRect();
    panel.style.left=Math.max(4,Math.min(innerWidth-294,r.right-290))+"px";
    panel.style.top=Math.max(4,Math.min(innerHeight-325,r.bottom+5))+"px";
    shadow.append(panel);menu=panel;menuVideo=video;menuIdentity=identity(video);
    const rows=[], seen=new Map();
    let failure="", masterLoaded=false;
    const depth=item=>new URL(item.url).pathname.split("/").length;
    const master=item=>/master/i.test(new URL(item.url).pathname)?0:1;
    const ordered=list.slice().sort((a,b)=>Number(a.kind==="direct")-Number(b.kind==="direct")||master(a)-master(b)||depth(a)-depth(b));
    for(const item of ordered.slice(0,8)){
      if(menu!==panel)return;
      if(item.kind==="direct"){
        const dimensions=/\/(\d+)x(\d+)\//.exec(new URL(item.url).pathname);
        const height=item.network||item.timing?Number(dimensions?.[2])||0:video.videoHeight;
        rows.push({item,height,format:item.format,detail:metadata(video.duration,item.bytes,false)});
        continue;
      }
      if(masterLoaded&&item.kind==="hls"&&master(item)!==0)continue;
      try{
        const reply=item.qualities?{ok:true,qualities:item.qualities}:await ask("inspect",item);
        if(!reply?.ok)failure=reply?.message||"No supported stream was found.";
        if(item.kind==="hls"&&reply?.qualities?.some(quality=>quality.height>0))masterLoaded=true;
        for(const quality of reply?.qualities||[]){
          if(!quality.height&&rows.some(row=>row.quality?.audioKey===quality.trackKey))continue;
          const id=quality.trackKey;
          const row={item,quality,height:quality.height,format:"MP4",detail:metadata(quality.seconds??video.duration,quality.estimatedBytes,true)};
          const prior=seen.get(id);
          if(prior!=null){
            if((quality.audioKey&&!rows[prior].quality?.audioKey)||(!rows[prior].quality?.audioKey&&quality.height>rows[prior].height))rows[prior]=row;
            continue;
          }
          if(id)seen.set(id,rows.length);
          rows.push(row);
        }
      }catch{failure="Open Lumen and check browser integration.";}
    }
    if(menu!==panel||protectedVideo(video))return;
    rows.sort((a,b)=>b.height-a.height||(b.quality?.rate||0)-(a.quality?.rate||0));
    hint.textContent=rows.length?"Choose quality":failure||"No downloadable quality was found.";
    reasons.set(video,rows.length?rows.length+" downloadable choices":hint.textContent);
    for(const row of rows){
      const control=document.createElement("button");
      control.type="button";
      control.textContent=(row.height?row.height+"p":"Original quality")+" · "+row.format+(row.quality?.rate?" · "+Math.round(row.quality.rate/1000)+" kbps":"")+(row.detail?" · "+row.detail:"");
      control.addEventListener("click",async event=>{
        if(!event.isTrusted||protectedVideo(video)||!sources(video).some(s=>s.url===row.item.url))return;
        control.disabled=true;
        try{const article=video.closest("article");
          const post=article?.querySelector('[data-testid="tweetText"]')?.textContent?.trim();
          const filename=(post||(!xSite?document.title:"")||"Video").slice(0,120)+(row.format==="MP4"?".mp4":row.format==="WebM"?".webm":row.format==="MOV"?".mov":".ogv");
          const reply=await ask("download",row.item,row.quality,filename);hint.textContent=reply?.message||"No response.";}
        catch{hint.textContent="Lumen unavailable.";}
        finally{control.disabled=false;}
      });
      options.append(control);
    }
  }
  function diagnose(){
    if(!diagnostics)return [];
    const videos=[...document.querySelectorAll("video")].slice(0,20);
    if(!videos.length)return ["Content script active. No video elements in this frame."];
    return videos.map((v,index)=>{
      const list=sources(v);
      const reason=!enabled?"Floating button disabled":excludedHere()?"Website excluded":
        protectedVideo(v)?"Protected media or unsupported live object":document.fullscreenElement?"Fullscreen hides the overlay":
        !visible(v)?"Player outside the visible area":!v.readyState&&!list.length?"Waiting for video metadata":
        !network&&!direct(v)?"Network detection disabled":
        list.length?(reasons.get(v)||list.length+" associated sources. Open the button to check qualities."):
        xSite&&!posterKey(v)?"Missing X player media ID":candidates.length?"Requests seen, but no unique source matches this player":"No supported media requests observed";
      return "Video "+(index+1)+": "+reason+(list.length?"\n"+list.map(item=>item.url).join("\n"):"");
    });
  }
  function refresh(){
    scheduled=false;
    if(!root.isConnected)document.documentElement.append(root);
    const allowed=enabled&&!excludedHere()&&!document.fullscreenElement;
    for(const [v,b] of known)if(!v.isConnected||!allowed||!visible(v)||!sources(v).length){b.remove();known.delete(v);}
    if(!allowed){closeMenu();return;}
    if(menuVideo&&(!menuVideo.isConnected||!visible(menuVideo)||protectedVideo(menuVideo)||identity(menuVideo)!==menuIdentity||!sources(menuVideo).length))closeMenu();
    for(const v of document.querySelectorAll("video")){
      if(!visible(v)||!sources(v).length||protectedVideo(v))continue;
      let b=known.get(v);
      if(!b){
        b=document.createElement("button");b.className="anchor";b.type="button";b.textContent="↓ Download video";
        b.addEventListener("click",e=>{if(e.isTrusted){e.preventDefault();e.stopPropagation();openMenu(v,b);}});
        shadow.append(b);known.set(v,b);
      }
      const r=v.getBoundingClientRect();b.style.top=Math.max(4,r.top+8)+"px";b.style.left=Math.max(4,Math.min(innerWidth-160,r.right-156))+"px";
    }
    if(menu&&menuVideo&&known.has(menuVideo)){
      const r=known.get(menuVideo).getBoundingClientRect();
      menu.style.left=Math.max(4,Math.min(innerWidth-294,r.right-290))+"px";
      menu.style.top=Math.max(4,Math.min(innerHeight-325,r.bottom+5))+"px";
    }
  }
  function schedule(){if(!scheduled){scheduled=true;requestAnimationFrame(refresh);}}
  function updateSettings(s){diagnostics=s.diagnostics===true;types=s.excludedTypes||[];enabled=s.videoButton!==false;network=s.networkDetection!==false;excluded=Array.isArray(s.excludedHosts)?s.excludedHosts:[];closeMenu();candidates=[];observedTiming.clear();lastTimingScan=0;family=null;schedule();fetchCandidates();}
  const defaults={diagnostics:false,videoButton:true,networkDetection:true,excludedHosts:[],excludedTypes:[]};
  chrome.storage.local.get(defaults).then(updateSettings);
  chrome.storage.onChanged.addListener((changes,area)=>{if(area!=="local")return;if("diagnostics" in changes)diagnostics=changes.diagnostics.newValue===true;
    if(Object.keys(changes).some(key=>["videoButton","networkDetection","excludedHosts","excludedTypes"].includes(key)))chrome.storage.local.get(defaults).then(updateSettings);});
  chrome.runtime.onMessage.addListener((message,sender,reply)=>{
    if(message?.action==="mediaChanged")fetchCandidates();
    if(message?.action==="diagnosePlayers"&&sender.id===chrome.runtime.id){reply(diagnose());}
  });
  document.addEventListener("encrypted",e=>{if(e.target instanceof HTMLMediaElement){protectedPlayers.add(e.target);associations.delete(e.target);xBindings.delete(e.target);if(menuVideo===e.target)closeMenu();schedule();}},true);
  for(const event of ["play","playing","loadedmetadata","pause","emptied","ended","durationchange"])document.addEventListener(event,e=>{
    if(event==="emptied"){associations.delete(e.target);xBindings.delete(e.target);if(menuVideo===e.target)closeMenu();}
    schedule();if(["play","playing","loadedmetadata","durationchange"].includes(event))fetchCandidates();
  },true);
  new MutationObserver(records=>{if(records.some(r=>r.target!==root))schedule();}).observe(document.documentElement,{childList:true,subtree:true,attributes:true,attributeFilter:["src","poster","style"]});
  addEventListener("scroll",schedule,{capture:true,passive:true});
  addEventListener("resize",schedule,{passive:true});
  document.addEventListener("fullscreenchange",()=>{closeMenu();schedule();});
  setInterval(()=>{if(enabled&&document.querySelector("video")){schedule();fetchCandidates();}},2000);
  schedule();
})();
