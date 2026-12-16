const HOST = "com.lumen.download";
function safeUrl(value) {
  if (typeof value !== "string" || value.length > 8192) return false;
  try { const u = new URL(value); return ["http:", "https:"].includes(u.protocol) && !u.username && !u.password; }
  catch { return false; }
}
async function send(action, url) {
  if (action === "download" && !safeUrl(url)) return {ok:false,message:"No supported direct HTTP(S) URL."};
  try { return await chrome.runtime.sendNativeMessage(HOST, {version:1,action,...(url ? {url} : {})}); }
  catch { return {ok:false,message:"Open Lumen and register the native host first."}; }
}
chrome.runtime.onInstalled.addListener(() => {
  chrome.contextMenus.removeAll(() => chrome.contextMenus.create({id:"lumen-download",title:"Download with Lumen",contexts:["link","video","audio"]}));
});
chrome.contextMenus.onClicked.addListener(async info => {
  if(info.menuItemId !== "lumen-download") return;
  const result = await send("download", info.linkUrl || info.srcUrl);
  await chrome.storage.session.set({lastResult:result.message});
  await chrome.action.setBadgeText({text:result.ok?"OK":"!"});
});
chrome.runtime.onMessage.addListener((message,sender,reply) => {
  if(sender.id !== chrome.runtime.id) return false;
  if(message?.action === "ping" && sender.url === chrome.runtime.getURL("popup.html")) {
    send("ping").then(reply); return true;
  }
  if(message?.action === "download" && sender.tab && sender.frameId === 0) {
    send("download",message.url).then(reply); return true;
  }
  return false;
});
