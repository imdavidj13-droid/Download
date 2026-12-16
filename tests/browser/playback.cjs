const {chromium}=require("playwright");
const http=require("node:http"),fs=require("node:fs"),path=require("node:path");
const assert=require("node:assert/strict");
const {execFileSync}=require("node:child_process");
const {xMediaKey}=require("../../browser/chromium/media-detector.js");

async function run(){
  const dir=path.resolve("browser/chromium");
  const fixture=path.join(process.env.RUNNER_TEMP,"lumen.webm");
  execFileSync(process.env.LUMEN_TEST_FFMPEG,["-v","error","-f","lavfi","-i","color=blue:s=320x180:r=25","-t","4","-c:v","libvpx-vp9","-y",fixture]);
  const server=http.createServer((req,res)=>{
    if(req.url==="/clip.webm"){res.writeHead(200,{"Content-Type":"video/webm","Content-Length":fs.statSync(fixture).size});fs.createReadStream(fixture).pipe(res);}
    else if(req.url==="/index.m3u8"){res.writeHead(200,{"Content-Type":"application/vnd.apple.mpegurl"});res.end("#EXTM3U\n#EXTINF:4,\nclip.webm\n#EXT-X-ENDLIST");}
    else{res.writeHead(200,{"Content-Type":"text/html"});res.end('<video muted autoplay loop src="/clip.webm"></video>');}
  });
  await new Promise(ok=>server.listen(0,"127.0.0.1",ok));
  let ctx;
  try{
    ctx=await chromium.launchPersistentContext("",{channel:"chromium",headless:true,args:["--disable-extensions-except="+dir,"--load-extension="+dir]});
    const page=await ctx.newPage(),cdp=await ctx.newCDPSession(page);
    async function overlay(){
      const tree=await cdp.send("DOM.getDocument",{depth:-1,pierce:true});
      return JSON.stringify(tree).includes("↓ Download video");
    }
    await page.goto("http://127.0.0.1:"+server.address().port);
    const worker=ctx.serviceWorkers()[0]||await ctx.waitForEvent("serviceworker",{timeout:15000});
    assert(worker.url().includes("cheepcdbikjiohcclkphgaideomgdpfc"));
    await page.waitForFunction(()=>document.querySelector("video").currentTime>0);
    await page.waitForTimeout(800);
    assert(await overlay(),"Missing floating direct video button");
    await page.evaluate(async()=>{
      const video=document.querySelector("video");
      video.src=URL.createObjectURL(await (await fetch("/clip.webm")).blob());
      await video.play();
      await fetch("/index.m3u8");
    });
    await page.waitForTimeout(1800);
    assert(await worker.evaluate(async()=>Object.values(await chrome.storage.session.get(null)).some(v=>v.items?.some(x=>x.kind==="hls"))),"Missing network manifest");
    assert(await overlay(),"No overlay on playing blob video");
    await page.evaluate(()=>document.querySelector("video").pause());
    await page.waitForTimeout(2300);
    assert(await overlay(),"Network-backed download button disappeared while paused");
    await page.evaluate(()=>{const v=document.querySelector("video");v.loop=false;v.currentTime=Math.max(0,v.duration-0.25);return v.play();});
    await page.waitForFunction(()=>document.querySelector("video").ended);
    await page.waitForTimeout(800);
    assert(await overlay(),"Network-backed download button disappeared when the clip ended");
    console.log("Verified Chromium direct/blob playback, HLS detection, pause and end-state persistence.");
    const popup=await ctx.newPage();
    await popup.goto(new URL("popup.html",worker.url()).href);
    await popup.locator("#save").waitFor();
    const png=await popup.locator("body").screenshot();
    for(const chunk of png.toString("base64").match(/.{1,6000}/g))console.log("REVIEW_IMAGE Lumen-Browser.png "+chunk);
    await popup.close();
    try{
      if(process.env.LUMEN_LIVE_X!=="1")return;
      await page.goto("https://x.com/NASA/status/1592772202289430528",{waitUntil:"domcontentloaded",timeout:30000});
      await page.locator("article video").first().waitFor({timeout:20000});
      await page.locator("article video").first().evaluate(v=>{v.muted=true;return v.play()});
      await page.waitForTimeout(4000);
      const played=await page.locator("article video").first().evaluate(v=>v.currentTime>0);
      const button=await overlay();
      console.log("X playback:",played,"overlay:",button);
      assert(played,"Public X post did not play");
      assert(button,"No Lumen overlay during public X playback");
      const player=await page.locator("article video").first().evaluate(video=>({
        poster:video.poster||video.closest('[data-testid="videoPlayer"]')?.querySelector("img")?.currentSrc,
        duration:video.duration,
        resources:performance.getEntriesByType("resource").map(entry=>entry.name)
      }));
      const key=xMediaKey(player.poster);
      assert(key,"Playing X video has no identifiable media ID");
      const observed=await worker.evaluate(async()=>Object.values(await chrome.storage.session.get(null))
        .flatMap(value=>value.items||[]).map(item=>item.url));
      const manifests=[...new Set([...observed,...player.resources])]
        .filter(url=>xMediaKey(url)===key&&new URL(url).pathname.endsWith(".m3u8"))
        .sort((a,b)=>new URL(a).pathname.split("/").length-new URL(b).pathname.split("/").length);
      assert(manifests.length,"No associated HLS stream observed for the public X video");
      fs.writeFileSync(path.join(process.env.RUNNER_TEMP,"x-source.json"),
        JSON.stringify({url:manifests[0],duration:player.duration}));
    }catch(error){throw new Error("Public X verification failed: "+(error.message.match(/net::ERR_[A-Z_]+/)?.[0]||error.message.split("\n")[0]));}

  }finally{await ctx?.close();server.close();}
}
run().catch(e=>{console.error(e);process.exitCode=1;});
