const {spawnSync}=require("node:child_process");
const path=require("node:path"),assert=require("node:assert/strict");
const folder=process.argv[2];
const exe=path.join(folder,"browser-host","Lumen.BrowserHost.exe");
function ping(...args){
  const body=Buffer.from(JSON.stringify({version:1,action:"ping"}));
  const header=Buffer.alloc(4);header.writeUInt32LE(body.length);
  const proc=spawnSync(exe,args,{input:Buffer.concat([header,body]),timeout:14000});
  if(proc.error)throw proc.error;
  assert.equal(proc.status,0);
  assert.equal(proc.stdout.readUInt32LE(),proc.stdout.length-4);
  return JSON.parse(proc.stdout.subarray(4));
}
assert(!ping("chrome-extension://aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa/").ok,"Unexpected extension accepted");
assert(ping("chrome-extension://cheepcdbikjiohcclkphgaideomgdpfc/").ok,"Chromium native ping failed");
assert(ping(path.join(folder,"firefox-host.json"),"lumen@download.local").ok,"Firefox native ping failed");
console.log("Verified native host pipe, registered identities and unknown origin rejection.");
