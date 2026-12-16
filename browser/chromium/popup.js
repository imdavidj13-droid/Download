const $=id=>document.getElementById(id);
async function check(){
  $("status").textContent="Checking connection…";
  try{const result=await chrome.runtime.sendMessage({action:"ping"});$("status").textContent=result?.message||"No response.";}catch{$("status").textContent="Lumen unavailable.";}
}
const switches={intercept:"intercept",video:"videoButton",network:"networkDetection"};
for(const id of Object.keys(switches))$(id).disabled=true;
chrome.storage.local.get({videoButton:true,networkDetection:true,excludedHosts:[],intercept:false,excludedTypes:[]}).then(s=>{$("intercept").checked=s.intercept;$("types").value=s.excludedTypes.join(", ");$("video").checked=s.videoButton;$("network").checked=s.networkDetection;$("excluded").value=s.excludedHosts.join("\n");for(const id of Object.keys(switches))$(id).disabled=false;});
for(const [id,key] of Object.entries(switches))$(id).addEventListener("change",async()=>{
  try{await chrome.storage.local.set({[key]:$(id).checked});}catch{$("status").textContent="Could not save preference.";}
});
chrome.storage.session.get("lastResult").then(s=>{$("last").textContent=s.lastResult||"";});
$("check").addEventListener("click",check);
$("save").addEventListener("click",async()=>{
  const hosts=$("excluded").value.split(/\r?\n/).map(x=>x.trim().toLowerCase()).filter(Boolean);
  if(hosts.some(x=>!/^[a-z0-9.-]+$/.test(x)||x.startsWith(".")||x.endsWith("."))){$("status").textContent="Enter domain names without URLs or paths.";return;}
  const types=$("types").value.toLowerCase().split(/[,\s]+/).map(t=>t.replace(/^\./,"")).filter(Boolean);
  if(types.some(t=>!/^[a-z0-9]{1,16}$/.test(t))){$("status").textContent="Enter file extensions only.";return;}
  await chrome.storage.local.set({excludedTypes:[...new Set(types)],excludedHosts:[...new Set(hosts)]});
  $("status").textContent="Preferences saved.";
});
check();

chrome.storage.local.get({diagnostics:false}).then(s=>{$("diagnostics").checked=s.diagnostics;});
$("diagnostics").addEventListener("change",async()=>{
  await chrome.storage.local.set({diagnostics:$("diagnostics").checked});
  $("diagnostic-report").textContent="";
});
$("diagnose").addEventListener("click",async()=>{
  const output=$("diagnostic-report");
  if(!$("diagnostics").checked){output.textContent="Enable diagnostics to inspect this tab.";return;}
  try{
    const report=await chrome.runtime.sendMessage({action:"diagnostics"});
    output.textContent=report?.join("\n\n")||"No content script replied. Check extension site access and reload the page.";
  }catch{output.textContent="Could not inspect this tab.";}
});
