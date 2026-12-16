const fs=require("node:fs");
const dir="artifacts/Download/firefox";
fs.cpSync("browser/chromium",dir,{recursive:true});
const m=JSON.parse(fs.readFileSync(dir+"/manifest.json"));
delete m.key;
delete m.minimum_chrome_version;
m.browser_specific_settings={gecko:{id:"lumen@download.local",strict_min_version:"140.0",data_collection_permissions:{required:["none"]}}};
m.background={scripts:["media-detector.js","background.js"]};
fs.writeFileSync(dir+"/manifest.json",JSON.stringify(m,null,2));
for(const name of ["background.js","video.js","popup.js"]){
  const path=dir+"/"+name;
  const script=fs.readFileSync(path,"utf8").replace('importScripts("media-detector.js");','').replaceAll("chrome.","browser.");
  fs.writeFileSync(path,script);
}
