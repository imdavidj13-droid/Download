const $=id=>document.getElementById(id);
async function check(){
  $("status").textContent="Checking connection…";
  try{const result=await chrome.runtime.sendMessage({action:"ping"});$("status").textContent=result?.message||"No response.";}catch{$("status").textContent="Lumen unavailable.";}
}
chrome.storage.local.get({videoButton:true,networkDetection:true,excludedHosts:[],intercept:false,excludedTypes:[]}).then(s=>{$("intercept").checked=s.intercept;$("types").value=s.excludedTypes.join(", ");$("video").checked=s.videoButton;$("network").checked=s.networkDetection;$("excluded").value=s.excludedHosts.join("\n");});
chrome.storage.session.get("lastResult").then(s=>{$("last").textContent=s.lastResult||"";});
$("check").addEventListener("click",check);
$("save").addEventListener("click",async()=>{
  const hosts=$("excluded").value.split(/\r?\n/).map(x=>x.trim().toLowerCase()).filter(Boolean);
  if(hosts.some(x=>!/^[a-z0-9.-]+$/.test(x)||x.startsWith(".")||x.endsWith("."))){$("status").textContent="Enter domain names without URLs or paths.";return;}
  const types=$("types").value.toLowerCase().split(/[,\s]+/).map(t=>t.replace(/^\./,"")).filter(Boolean);
  if(types.some(t=>!/^[a-z0-9]{1,16}$/.test(t))){$("status").textContent="Enter file extensions only.";return;}
  await chrome.storage.local.set({intercept:$("intercept").checked,excludedTypes:[...new Set(types)],videoButton:$("video").checked,networkDetection:$("network").checked,excludedHosts:[...new Set(hosts)]});
  $("status").textContent="Preferences saved.";
});
check();
