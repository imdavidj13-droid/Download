// Direct media and document-scoped network candidates. No protected media extraction.
(()=>{
  const known=new Map(), protectedPlayers=new WeakSet();
  let types=[],enabled=false,excluded=[],network=true,candidates=[],scheduled=false,menu=null,loading=false;
  const root=document.createElement("div");root.style.cssText="position:fixed;inset:0;pointer-events:none;z-index:2147483646";
  const shadow=root.attachShadow({mode:"closed"});
  const style=document.createElement("style");
  style.textContent="button{pointer-events:auto;border:1px solid #ffffff26;background:#21243a;color:#fff;font:600 12px/1.4 system-ui;padding:7px 11px;border-radius:6px;box-shadow:0 2px 8px #0005;cursor:pointer}button:focus-visible{outline:2px solid #c4b5fd;outline-offset:2px}button:disabled{opacity:.6;cursor:default}.anchor{position:absolute;white-space:nowrap;background:#7435c5;border-radius:10px;padding:8px 13px}.anchor:hover{background:#8b4de0}.menu button:hover{background:#39295f}.menu{position:absolute;pointer-events:auto;width:290px;max-height:320px;overflow:auto;background:#141725;color:#f4f3f9;border:1px solid #444052;border-radius:14px;padding:14px;font:12px/1.5 system-ui;box-shadow:0 6px 20px #0006}.menu button{display:block;width:100%;margin-top:6px;text-align:left;overflow-wrap:anywhere;box-shadow:none}.menu p{margin:5px 0;color:#b8bdcc}.menu strong{font-size:13px}";
  shadow.append(style);document.documentElement.append(root);
  function protectedVideo(v){return !!v.mediaKeys||!!v.srcObject||protectedPlayers.has(v);}
  function direct(v){
    if(protectedVideo(v))return null;
    const u=LumenMedia.safeUrl(v.currentSrc||v.src||"");
    if(!u||excluded.some(h=>u.hostname===h||u.hostname.endsWith("."+h))||types.includes(/\.([a-z0-9]+)$/i.exec(u.pathname)?.[1]?.toLowerCase()))return null;
    const kind=LumenMedia.classify(u.href,[],"media");
    return kind?{url:u.href,...kind,name:LumenMedia.label(u.href,kind.format)+(v.videoHeight&&kind.kind==="direct"?" · "+v.videoWidth+"×"+v.videoHeight:""),network:false}:null;
  }
  function excludedHere(){return excluded.some(h=>location.hostname===h||location.hostname.endsWith("."+h));}
  function closeMenu(){menu?.remove();menu=null;}
  async function fetchCandidates(){
    if(loading||!enabled||!network||excludedHere()){if(!enabled||!network||excludedHere())candidates=[];return;}
    loading=true;
    try{const list=await chrome.runtime.sendMessage({action:"candidates"});candidates=Array.isArray(list)?list:[];}catch{candidates=[];}
    finally{loading=false;schedule();}
  }
  function visible(v){const r=v.getBoundingClientRect();return r.width>=140&&r.height>=80&&r.bottom>40&&r.top<innerHeight-40&&r.right>0&&r.left<innerWidth;}
  function canOfferNetwork(v){
    // Network candidates identify the page, not a specific video. Only display
    // this entry point if there is one visible, playing, unprotected player.
    if(direct(v)||!network||!candidates.length||protectedVideo(v)||v.paused||v.ended)return false;
    const playing=[...document.querySelectorAll("video")].filter(x=>visible(x)&&!x.paused&&!x.ended&&!direct(x));
    return playing.length===1&&playing[0]===v;
  }
  function sources(v){
    const own=direct(v);
    const result=own?[own]:[];
    if(canOfferNetwork(v))for(const c of candidates)if(!result.some(x=>x.url===c.url))result.push({...c,network:true});
    return result;
  }
  function openMenu(video,button){
    closeMenu();
    if(protectedVideo(video))return;
    const list=sources(video);if(!list.length)return;
    const panel=document.createElement("div");panel.className="menu";
    const title=document.createElement("strong");title.textContent="Lumen  ·  Download video";panel.append(title);
    const hint=document.createElement("p");hint.textContent="Choose a source. Page sources may belong to another player.";panel.append(hint);
    for(const item of list){
      const control=document.createElement("button");control.type="button";
      control.textContent=item.format+" · "+item.name+(item.network?" (page source)":"");
      if(item.kind!=="direct")control.textContent+=" · choose quality in Lumen";
      control.addEventListener("click",async e=>{
        if(!e.isTrusted||protectedVideo(video)||!sources(video).some(x=>x.url===item.url&&x.kind===item.kind))return;
        control.disabled=true;
        try{const result=await chrome.runtime.sendMessage({action:"download",url:item.url,network:item.network});hint.textContent=result?.message||"No response.";}catch{hint.textContent="Lumen unavailable.";}
        finally{control.disabled=false;}
      });
      panel.append(control);
    }
    const dismiss=document.createElement("button");dismiss.textContent="Close";dismiss.addEventListener("click",closeMenu);panel.append(dismiss);
    const r=button.getBoundingClientRect();
    panel.style.left=Math.max(4,Math.min(innerWidth-294,r.right-290))+"px";
    panel.style.top=Math.max(4,Math.min(innerHeight-325,r.bottom+5))+"px";
    shadow.append(panel);menu=panel;
  }
  function refresh(){
    scheduled=false;
    if(!root.isConnected)document.documentElement.append(root);
    const allowed=enabled&&!excludedHere()&&!document.fullscreenElement;
    for(const [v,b] of known)if(!v.isConnected||!allowed||!visible(v)||!sources(v).length){b.remove();known.delete(v);}
    if(!allowed){closeMenu();return;}
    for(const v of document.querySelectorAll("video")){
      if(!visible(v)||!sources(v).length||v.readyState===0||protectedVideo(v))continue;
      let b=known.get(v);
      if(!b){
        b=document.createElement("button");b.className="anchor";b.type="button";b.textContent="↓ Download video";
        b.addEventListener("click",e=>{if(e.isTrusted){e.preventDefault();e.stopPropagation();openMenu(v,b);}});
        shadow.append(b);known.set(v,b);
      }
      const r=v.getBoundingClientRect();b.style.top=Math.max(4,r.top+8)+"px";b.style.left=Math.max(4,Math.min(innerWidth-160,r.right-156))+"px";
    }
  }
  function schedule(){if(!scheduled){scheduled=true;requestAnimationFrame(refresh);}}
  function updateSettings(s){types=s.excludedTypes||[];enabled=s.videoButton!==false;network=s.networkDetection!==false;excluded=Array.isArray(s.excludedHosts)?s.excludedHosts:[];closeMenu();candidates=[];schedule();fetchCandidates();}
  const defaults={videoButton:true,networkDetection:true,excludedHosts:[],excludedTypes:[]};
  chrome.storage.local.get(defaults).then(updateSettings);
  chrome.storage.onChanged.addListener((changes,area)=>{if(area==="local")chrome.storage.local.get(defaults).then(updateSettings);});
  chrome.runtime.onMessage.addListener(message=>{if(message?.action==="mediaChanged")fetchCandidates();});
  document.addEventListener("encrypted",e=>{if(e.target instanceof HTMLMediaElement){protectedPlayers.add(e.target);closeMenu();schedule();}},true);
  for(const event of ["play","playing","loadedmetadata","pause","emptied","ended"])document.addEventListener(event,()=>{closeMenu();schedule();if(event==="play"||event==="playing"||event==="loadedmetadata")fetchCandidates();},true);
  new MutationObserver(records=>{if(records.some(r=>r.target!==root))schedule();}).observe(document.documentElement,{childList:true,subtree:true,attributes:true,attributeFilter:["src"]});
  addEventListener("scroll",()=>{closeMenu();schedule();},{capture:true,passive:true});
  addEventListener("resize",()=>{closeMenu();schedule();},{passive:true});
  document.addEventListener("fullscreenchange",()=>{closeMenu();schedule();});
  setInterval(()=>{if(enabled&&document.querySelector("video"))fetchCandidates();},5000);
  schedule();
})();
