const $=id=>document.getElementById(id);
async function check(){
  $("status").textContent="Checking connection…";
  try{const result=await chrome.runtime.sendMessage({action:"ping"});$("status").textContent=result?.message||"No response.";}catch{$("status").textContent="Lumen unavailable.";}
}
chrome.storage.local.get({videoButton:true,networkDetection:true,excludedHosts:[]}).then(s=>{$("video").checked=s.videoButton;$("network").checked=s.networkDetection;$("excluded").value=s.excludedHosts.join("\n");});
chrome.storage.session.get("lastResult").then(s=>{$("last").textContent=s.lastResult||"";});
$("check").addEventListener("click",check);
$("save").addEventListener("click",async()=>{
  const hosts=$("excluded").value.split(/\r?\n/).map(x=>x.trim().toLowerCase()).filter(Boolean);
  if(hosts.some(x=>!/^[a-z0-9.-]+$/.test(x)||x.startsWith(".")||x.endsWith("."))){$("status").textContent="Enter domain names without URLs or paths.";return;}
  await chrome.storage.local.set({videoButton:$("video").checked,networkDetection:$("network").checked,excludedHosts:[...new Set(hosts)]});
  $("status").textContent="Preferences saved.";
});
check();
