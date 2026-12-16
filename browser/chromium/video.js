// Isolated content script: direct media only. No cookies, page scripts or DRM access.
(() => {
  const known = new Map();
  let enabled = true;
  let excluded = [];
  let scheduled = false;
  const root = document.createElement("div");
  root.style.cssText = "position:fixed;inset:0;pointer-events:none;z-index:2147483646";
  const shadow = root.attachShadow({mode:"closed"});
  const style = document.createElement("style");
  style.textContent = "button{pointer-events:auto;position:absolute;border:1px solid #72639d;background:#201c2b;color:#fff;font:600 12px/1.4 system-ui;padding:7px 11px;border-radius:6px;box-shadow:0 2px 8px #0005;cursor:pointer;max-width:240px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}button:focus-visible{outline:2px solid #c4b5fd;outline-offset:2px}button:disabled{cursor:wait}";
  shadow.append(style);
  document.documentElement.append(root);
  function source(video) {
    if(video.mediaKeys || video.srcObject || video.disableRemotePlayback && video.currentSrc.startsWith("blob:")) return null;
    try {
      const value = new URL(video.currentSrc || video.getAttribute("src") || video.querySelector("source[src]")?.getAttribute("src") || "", document.baseURI);
      if(!["http:","https:"].includes(value.protocol) || value.username || value.password || !/\.(mp4|webm|mov|m4v|ogv)$/i.test(value.pathname)) return null;
      return value.href;
    } catch { return null; }
  }
  function excludedHere() {
    return excluded.some(domain => location.hostname === domain || location.hostname.endsWith("." + domain));
  }
  function refresh() {
    scheduled=false;
    if(!root.isConnected) document.documentElement.append(root);
    for(const [video,button] of known) {
      if(!video.isConnected || !enabled || excludedHere() || !source(video)) {button.remove();known.delete(video);}
    }
    if(!enabled || excludedHere() || document.fullscreenElement) { for(const b of known.values()) b.hidden=true; return; }
    for(const video of document.querySelectorAll("video")) {
      const url=source(video),r=video.getBoundingClientRect();
      if(!url || r.width<140 || r.height<80 || video.readyState===0) continue;
      let button=known.get(video);
      if(!button) {
        button=document.createElement("button");button.type="button";button.textContent="↓ Download video";
        button.addEventListener("click",async e=>{
          if(!e.isTrusted) return;
          e.preventDefault();e.stopPropagation();
          const url=source(video);if(!url)return;
          button.disabled=true;
          try {
            const result=await chrome.runtime.sendMessage({action:"download",url});
            button.textContent=result?.ok?"Confirm in Lumen":"Lumen unavailable";
            button.title=result?.message || "";
          } catch {button.textContent="Lumen unavailable";}
          setTimeout(()=>{button.disabled=false;button.textContent="↓ Download video";},2500);
        });
        shadow.append(button);known.set(video,button);
      }
      button.hidden=r.bottom<40||r.top>innerHeight-40||r.right<0||r.left>innerWidth;
      button.style.top=Math.max(4,r.top+8)+"px";
      button.style.left=Math.max(4,Math.min(innerWidth-160,r.right-156))+"px";
    }
    for(const [video,button] of known) {
      const r=video.getBoundingClientRect();if(r.width<140||r.height<80)button.hidden=true;
    }
  }
  function schedule(){if(!scheduled){scheduled=true;requestAnimationFrame(refresh);}}
  chrome.storage.local.get({videoButton:true,excludedHosts:[]}).then(s=>{enabled=s.videoButton;excluded=Array.isArray(s.excludedHosts)?s.excludedHosts:[];schedule();});
  chrome.storage.onChanged.addListener((changes,area)=>{if(area!=="local")return;if(changes.videoButton)enabled=changes.videoButton.newValue!==false;if(changes.excludedHosts)excluded=changes.excludedHosts.newValue||[];schedule();});
  new MutationObserver(records=>{if(records.some(r=>r.target!==root))schedule();}).observe(document.documentElement,{childList:true,subtree:true,attributes:true,attributeFilter:["src"]});
  addEventListener("scroll",schedule,{capture:true,passive:true});
  addEventListener("resize",schedule,{passive:true});
  document.addEventListener("loadedmetadata",schedule,true);
  document.addEventListener("fullscreenchange",schedule);
  schedule();
})();
