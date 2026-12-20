import { createRequire } from "node:module";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { createHash } from "node:crypto";
import { once } from "node:events";
import { preview } from "./preview.mjs";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright-core");
const tag=process.argv[2] || "v5";
if(!/^v[1-9][0-9]?$/.test(tag)) throw Error("bad tag");
const dir = fileURLToPath(new URL("./.qa/", import.meta.url));
mkdirSync(dir,{recursive:true});
const assets = ["index.html","example.js","style.css","wordmark.svg","crest.svg","shakuhachi.webp","preview.mjs","../README.md",
  "about.html","docs.html","privacy.html","terms.html","404.html","wind.svg","voice.png","scroll.png","sitemap.xml","robots.txt"];
const data=assets.map(p=>readFileSync(new URL("./"+p,import.meta.url)));
const media=["launcher.jpg","launcher.mp4","portrait.jpg","portrait.mp4"];
const seal = createHash("sha256").update(Buffer.concat([...data,...media.map(p=>readFileSync(new URL(p,import.meta.url)))])).digest("hex");
const report = {seal, bytes:data.slice(0,6).reduce((n,f)=>n+f.length,0), errors:[], sizes:[], blocked:[], checks:[]};
const HOST = "http://127.0.0.1:4289";
const allowed = ["/", "/README.md", "/about", "/docs", "/terms", "/privacy", "/wind.svg", "/voice.png","/scroll.png", ...[...assets.slice(0,6),...media].map(a=>"/"+a)];
function check(name, ok){ report.checks.push({name,ok}); if(!ok)report.errors.push(name); }
let browser;
const server=preview(4289);
await once(server, "listening");
try {
  browser=await chromium.launch({headless:true, chromiumSandbox:true, args:["--disable-background-networking","--disable-sync","--no-first-run","--disable-extensions"]});
  const context=await browser.newContext({viewport:{width:1440,height:900}, serviceWorkers:"block"});
  await context.route("**/*", async route=>{
    const req=route.request(); const url=new URL(req.url());
    if(media.includes(url.pathname.slice(1)) && !url.pathname.endsWith(".jpg") && !report.playback) report.errors.push("unexpected preload");
    if(url.origin===HOST && allowed.includes(url.pathname) && !url.search && req.method()==="GET") return route.continue();
    report.blocked.push(url.origin); return route.abort();
  });
  const page=await context.newPage();
  page.setDefaultTimeout(2500);
  page.on("pageerror", e=>report.errors.push(e.message));
  page.on("console", m=>{ if(m.type()==="error" || m.type()==="warning")report.errors.push(m.text().slice(0,160)); });
  let reloading=false, jumping=false;
  page.on("requestfailed",r=>{
    // A seek or reload can supersede a pending range. Verify the decoded result below.
    if((reloading||jumping) && r.headers().range && [HOST+"/launcher.mp4",HOST+"/portrait.mp4"].includes(r.url()) && r.failure()?.errorText==="net::ERR_ABORTED"){
      (report.cancelledRanges??=[]).push({during:reloading?"reload":"chapter seek",range:r.headers().range});
      return;
    }
    report.errors.push("asset failed: "+r.url().slice(0,85)+" "+r.failure()?.errorText);
  });
  await page.addInitScript(()=>{
    window.tests={};
    for(const type of ["largest-contentful-paint","layout-shift"]) {
      if(!PerformanceObserver.supportedEntryTypes.includes(type))continue;
      new PerformanceObserver(list=>{
        for(const e of list.getEntries()){
          if(type==="layout-shift" && !e.hadRecentInput)window.tests.shift=(window.tests.shift||0)+e.value;
          if(type==="largest-contentful-paint")window.tests.paint=e.startTime;
        }
      }).observe({type,buffered:true});
    }
  });
  await page.emulateMedia({reducedMotion:"reduce"});
  await page.goto(HOST+"/");
  const frame=()=>page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
  const save=async name=>await page.screenshot({path:dir+tag+"-"+name+".png",fullPage:true,animations:"disabled"});
  for(const [width,height] of [[1440,900],[1920,1080],[1280,800],[1024,768],[1009,720],[930,740],[768,1024],[737,970],[736,970],[640,900],[430,932],[390,844],[375,812],[361,780],[352,744],[320,640]]){
    await page.setViewportSize({width,height});
    await frame();
    const result=await page.evaluate(()=>{
      const rect=(q)=>document.querySelector(q).getBoundingClientRect();
      const tagline=rect(".tagline").height/parseFloat(getComputedStyle(document.querySelector(".tagline")).lineHeight);
      const hero=rect(".hero"), print=rect(".print");
      const small=[...document.querySelectorAll("button:not([hidden]), a:not(.skip), input")].filter(n=>n.getClientRects().length && (n.offsetWidth<24 || n.offsetHeight<44)).map(n=>n.id||n.innerText);
      return {width:innerWidth, overflow:document.documentElement.scrollWidth-innerWidth, tagline:Math.round(tagline), heroBottom:Math.round(hero.bottom), art:Math.round(print.width),small, assets:[...document.querySelectorAll("img")].every(i=>i.naturalWidth>0)};
    });
    report.sizes.push(result);
    check("frame "+width,result.overflow===0 && !result.small.length && result.assets);
    if([1440,1280,390,320].includes(width))await save(String(width));
  }
  if (process.env.BATTO_AXE) {
    const axe = readFileSync(require.resolve("axe-core/axe.min.js"), "utf8");
    await page.evaluate(axe);
    const violations = await page.evaluate(async () => (await window.axe.run()).violations.map(v=>[v.id,v.impact,v.nodes.map(n=>n.target)]));
    report.violations = violations;
    check("accessibility",!violations.some(v=>v[1]==="serious"||v[1]==="critical"));
  }
  await page.setViewportSize({width:390,height:844});
  await page.emulateMedia({reducedMotion:"reduce"});
  const el=s=>page.locator(s);
  const copy=await el(".hero").textContent();
  check("spoken launcher and direct launch",/open launcher/i.test(copy) && /launch Chrome/i.test(await el("#description").textContent()) && !/type a name/i.test(copy));
  check("first command in hero",await el(".hero a[href='/docs#start']").isVisible());
  check("site choice and confirmation",/open a website.*example\.com.*Yes/i.test(await el("#description").textContent()));
  check("Reddit and the supported subreddit",/open reddit.*open the codex subreddit.*r\/codex/i.test(await el("#description").textContent()));
  const film=el("video");
  const button=el(".film button");
  check("phone poster after resize",await film.evaluate(v=>v.poster.endsWith("/portrait.jpg") && v.currentSrc.endsWith("/portrait.mp4")));
  check("paper before playback",await film.evaluate(v=>getComputedStyle(v).backgroundColor===getComputedStyle(document.documentElement).backgroundColor));
  check("single silent film without player or loop",await film.count()===1 && await film.evaluate(v=>v.muted && !v.controls && !v.autoplay && !v.loop && v.paused && v.preload==="none"));
  check("separate video control",await button.getAttribute("aria-controls")==="demo" && await button.locator("video").count()===0);
  await page.keyboard.press("Tab");
  check("skip focus first",await page.evaluate(()=>document.activeElement.classList.contains("skip")));
  await page.keyboard.press("Tab");
  check("single keyboard-accessible GitHub header link",await el("header a").count()===1 &&
    await el("header a").evaluate(a=>a===document.activeElement && a.href==="https://github.com/simpleending/batto" &&
      a.textContent.trim()==="GitHub" && !!a.querySelector('svg[aria-hidden="true"] path')));
  await page.evaluate(()=>document.querySelector("#example").scrollIntoView());
  await frame();
  check("motion preference holds poster", await film.evaluate(v=>v.paused && v.currentTime===0));
  report.playback=[];
  await button.focus();
  await page.keyboard.press("Space");
  const playing=()=>page.waitForFunction(()=>{const v=document.querySelector("video");return v.currentTime>0&&!v.paused;},null,{timeout:8000});
  await playing();
  await page.keyboard.press("Enter");
  check("keyboard pauses",await film.evaluate(v=>v.paused&&!v.controls));
  for (const cue of await el(".cues button").all()) {
    await cue.focus();
    jumping=true;
    await page.keyboard.press("Enter");
    const time=Number(await cue.getAttribute("data-at"));
    await page.waitForFunction(t=>{
      const v=document.querySelector("video");
      return !v.seeking && !v.paused && v.currentTime>=t && v.currentTime<t+2;
    },time);
    check("chapter "+time,await cue.getAttribute("aria-current")==="true");
    const sample=await film.evaluate(v=>{
      const canvas=document.createElement("canvas"),ctx=canvas.getContext("2d");
      ctx.drawImage(v,0,0);
      const pixel=[...ctx.getImageData(5,5,1,1).data];
      const paper=getComputedStyle(document.documentElement).backgroundColor.match(/\d+/g).map(Number);
      return {pixel,paper};
    });
    check("paper edge "+time,sample.pixel[3]===255 && sample.paper.every((n,i)=>Math.abs(n-sample.pixel[i])<=2));
    const end=Number(await cue.getAttribute("data-hold"));
    if (end) {
      // Landing on the result performs a second seek, which can replace the first range.
      await page.waitForFunction(()=>{const v=document.querySelector("video");return v.paused && !v.seeking && !v.error && v.readyState>=2;},null,{timeout:8000});
      check("holds result at "+end,await film.evaluate((v,end)=>Math.abs(v.currentTime-end)<.03,end));
    }
    jumping=false;
  }
  for(const [t,phrase] of [[6.8,"Launch Chrome"],[24,"Open the Codex subreddit"],[37,"Open example dot com"]]) {
    jumping=true;
    await film.evaluate((v,t)=>{ v.pause(); v.currentTime=t; },t);
    await page.waitForFunction(p=>!document.querySelector("video").seeking && document.querySelector(".caption q").textContent===p,phrase);
    jumping=false;
    check("caption "+phrase,await el(".cues [aria-current]").count()===0);
  }
  check("four film chapters",await el(".cues button").count()===4);
  await page.evaluate(()=>scrollTo(0,0));
  await frame();
  await page.emulateMedia({reducedMotion:"no-preference"});
  await page.evaluate(()=>history.replaceState(null, "", "/"));
  reloading=true;
  await page.reload();
  reloading=false;
  await frame();
  check("no early play",await film.evaluate(v=>v.paused && !v.currentTime));
  await el("#try").click();
  await playing();
  const info=await film.evaluate(v=>[v.videoWidth,v.videoHeight,v.duration]);
  report.playback.push(info);
  check("portrait dimensions and duration",info[0]===900 && info[1]===1220 && Math.abs(info[2]-47)<.02);
  await page.evaluate(()=>scrollTo(0,0));
  await page.waitForFunction(()=>document.querySelector("video").paused);
  await el("#try").click();
  await playing();
  await page.waitForFunction(()=>document.querySelector("video").ended,null,{timeout:56000});
  check("complete playback without error",await film.evaluate(v=>!v.error && v.currentTime>=46.98));
  await page.evaluate(()=>scrollTo(0,0));
  await frame();
  await page.evaluate(()=>document.querySelector("#example").scrollIntoView());
  await frame();
  check("no auto replay",await film.evaluate(v=>v.ended&&v.paused&&!v.controls));
  await button.click();
  await playing();
  check("manual replay",await film.evaluate(v=>v.currentTime<2));
  await button.click();
  reloading=true;
  await page.setViewportSize({width:1440,height:900});
  await frame();
  check("keep the film on rotation after play",await film.evaluate(v=>v.currentTime>0 && v.currentSrc.endsWith("/portrait.mp4")));
  await page.reload();
  reloading=false;
  await el("#try").click();
  await playing();
  const wide=await film.evaluate(v=>[v.videoWidth,v.videoHeight,v.duration]);
  report.playback.push(wide);
  check("landscape dimensions and duration",wide[0]===1440 && wide[1]===900 && Math.abs(wide[2]-47)<.02);
  await button.click();
  check("public guide",await el(".readme").getAttribute("href")==="/docs");
  check("release archive",await el(".actions a.primary").getAttribute("href")==="https://github.com/simpleending/batto/releases/latest/download/BATTO-Windows-x64.zip");
  check("download requirements",await el(".actions a.primary").getAttribute("aria-describedby")==="requirements" &&
    await el(".actions #requirements").textContent()==="Windows x64 · US English speech");
  const sitemap=await (await fetch(HOST+"/sitemap.xml")).text();
  const missing=await fetch(HOST+"/missing-page");
  check("missing page",missing.status===404 && (await missing.text()).includes("Page not found"));
  const guides=["about","docs","terms","privacy"];
  const paths=guides.map(s=>"/"+s);
  check("footer links",JSON.stringify(await page.locator("footer nav a").evaluateAll(links=>links.map(a=>a.pathname)))===JSON.stringify(paths));
  const reader=await context.newPage();
  reader.on("pageerror",e=>report.errors.push(e.message));
  reader.on("console",m=>{if(m.type()==="error")report.errors.push(m.text().slice(0,160));});
  report.pages=[];
  for(const path of paths) {
    const response=await reader.goto(HOST+path);
    check(path+" served",response.status()===200);
    check(path+" indexed",sitemap.includes("<loc>https://trybatto.vercel.app"+path+"</loc>"));
    check(path+" structure",await reader.evaluate(path=>{
      const one=q=>document.querySelectorAll(q).length===1;
      return one("h1") && one("main") && one("header a[aria-current=page]") &&
        document.querySelector("header a[aria-current=page]").pathname===path &&
        document.querySelector("link[rel=canonical]").href==="https://trybatto.vercel.app"+path &&
        document.querySelector("header .repo-link").href==="https://github.com/simpleending/batto" &&
        [...document.querySelectorAll("a[href^='#']")].every(a=>document.getElementById(a.hash.slice(1)));
    },path));
    check(path+" metadata",await reader.evaluate(()=>document.title.includes(document.querySelector("h1").textContent)
      && document.querySelector('meta[name="description"]').content.length>55
      && document.querySelector('meta[property="og:image"]').content.startsWith("https://trybatto.vercel.app/")
      && document.documentElement.lang==="en" && !!document.querySelector('link[rel="icon"]')));
    if(path==="/about")check("About links directly to first command",await reader.locator(".opening a[href='/docs#start']").isVisible());
    if(path==="/about"||path==="/docs"){
      await reader.locator("figure img").scrollIntoViewIfNeeded();
      await reader.locator("figure img").evaluate(img=>img.decode());
      check(path+" Windows capture",await reader.locator("figure img").evaluate(img=>!!img.alt && img.naturalWidth===Number(img.getAttribute("width"))));
      await reader.evaluate(()=>scrollTo(0,0));
    }
    if(path==="/docs")check("first command and outcome",await reader.locator("#start").evaluate(s=>/open launcher/i.test(s.innerText)&&/panel appears/i.test(s.innerText)));
    if(path==="/docs")check("docs latest Windows release",
      await reader.locator(".opening .primary").getAttribute("href")===await el(".actions .primary").getAttribute("href"));
    for(const width of [1440,1024,768,390,320]) {
      await reader.setViewportSize({width,height:width<600?844:900});
      const ok=await reader.evaluate(()=>document.documentElement.scrollWidth<=innerWidth &&
        [...document.querySelectorAll("a:not(.skip)")].every(a=>a.getBoundingClientRect().right<=innerWidth+1) &&
        [...document.images].every(i=>i.naturalWidth>0));
      check(path+" frame "+width,ok);
      if([1440,390,320].includes(width))await reader.screenshot({path:dir+tag+path.replace("/","-")+"-"+width+".png",fullPage:true});
    }
    const topic=reader.locator(".index a").first();
    await topic.hover();
    check(path+" topic feedback",await topic.evaluate(a=>getComputedStyle(a, "::before").width==="6px"));
    await reader.keyboard.press("Tab");
    check(path+" skip",await reader.evaluate(()=>document.activeElement.classList.contains("skip")));
    await reader.keyboard.press("Enter");
    check(path+" skip target",reader.url().endsWith("#main"));
    const links=await reader.locator("main a, footer a").count();
    for(let i=0;i<links;i++) {
      await reader.keyboard.press("Tab");
      const visible=await reader.evaluate(()=>{
        const a=document.activeElement, rect=a.getBoundingClientRect();
        return a.tagName==="A" && rect.height>0 && rect.bottom>0 && rect.top<innerHeight && getComputedStyle(a).outlineStyle!=="none";
      });
      check(path+" visible keyboard stop "+i,visible);
    }
    if(process.env.BATTO_AXE) {
      await reader.evaluate(readFileSync(require.resolve("axe-core/axe.min.js"), "utf8"));
      const violations=await reader.evaluate(async()=> (await window.axe.run()).violations.map(v=>[v.id,v.impact,v.nodes.map(n=>n.target)]));
      report.pages.push({path,violations});
      check(path+" accessibility",!violations.some(v=>["critical","serious"].includes(v[1])));
    }
  }
  await reader.close();
  await context.close();
  const mobile=await browser.newPage({viewport:{width:390,height:844},isMobile:true,hasTouch:true,serviceWorkers:"block"});
  await mobile.route("**/*",route=> new URL(route.request().url()).origin===HOST ? route.continue():route.abort());
  const cdp=await mobile.context().newCDPSession(mobile);
  await cdp.send("Emulation.setCPUThrottlingRate",{rate:4});
  await mobile.addInitScript(()=>{
    window.battoMetrics={cls:0};
    new PerformanceObserver(list=>{for(const e of list.getEntries())window.battoMetrics.lcp=e.startTime;}).observe({type:"largest-contentful-paint",buffered:true});
    new PerformanceObserver(list=>{for(const e of list.getEntries())if(!e.hadRecentInput)window.battoMetrics.cls+=e.value;}).observe({type:"layout-shift",buffered:true});
  });
  await mobile.goto(HOST+"/");await mobile.evaluate(()=>document.fonts.ready);
  await mobile.screenshot({path:dir+tag+"-phone.png",fullPage:true});
  await mobile.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
  report.mobile=await mobile.evaluate(()=>window.battoMetrics);
  await mobile.locator("#try").tap();
  check("touch film link",mobile.url().endsWith("#example") && await mobile.locator("video").count()===1);

  await mobile.waitForFunction(()=>document.querySelector("video").currentTime>0);
  await mobile.locator(".film button").tap();
  check("tap pauses the film",await mobile.evaluate(()=>document.querySelector("video").paused && !document.querySelector("video").controls));
  await mobile.close();
  const plain=await browser.newPage({javaScriptEnabled:false,viewport:{width:390,height:844},serviceWorkers:"block"});
  await plain.route("**/*",route=>new URL(route.request().url()).origin===HOST ? route.continue():route.abort());
  await plain.goto(HOST+"/");
  check("HTML fallback",await plain.locator("video[poster]:not([controls])").count()===1 && await plain.locator("#description").count()===1);
  await plain.locator(".hero .start").click();
  check("static first command",plain.url()===HOST+"/docs#start" && await plain.locator("#start").isVisible());
  await plain.locator(".index a[href='#approval']").click();
  check("docs section links without JavaScript",plain.url()===HOST+"/docs#approval");
  await plain.locator("header nav a[href='/privacy']").click();
  check("privacy from docs without JavaScript",plain.url()===HOST+"/privacy");
  await plain.locator("header .signature").click();
  check("return home without JavaScript",plain.url()===HOST+"/");
  await plain.close();
} catch(e) { report.errors.push(String(e).slice(0,400)); }
finally {
  try{await browser?.close();}finally{
    server.closeAllConnections();
    await new Promise(done=>server.close(done));
    writeFileSync(dir+tag+"-results.json", JSON.stringify(report,null,2));
    console.log(JSON.stringify({errors:report.errors,blocked:report.blocked,bytes:report.bytes,sizes:report.sizes.length,checks:report.checks.length,violations:report.violations,mobile:report.mobile}));
    if(report.errors.length || report.blocked.length)process.exitCode=1;
  }
}
