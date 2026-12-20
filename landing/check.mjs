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
const assets = ["index.html","example.js","style.css","wordmark.svg","crest.svg","shakuhachi.webp","preview.mjs","../README.md"];
const data=assets.map(p=>readFileSync(new URL("./"+p,import.meta.url)));
const media=["launcher.jpg","launcher.mp4"];
const seal = createHash("sha256").update(Buffer.concat([...data,...media.map(p=>readFileSync(new URL(p,import.meta.url)))])).digest("hex");
const report = {seal, bytes:data.slice(0,6).reduce((n,f)=>n+f.length,0), errors:[], sizes:[], blocked:[], checks:[]};
const HOST = "http://127.0.0.1:4289";
const allowed = ["/", "/README.md", ...[...assets.slice(0,6),...media].map(a=>"/"+a)];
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
  let reloading=false;
  page.on("requestfailed",r=>{
    // Reloading the paused reduced-motion demo cancels its in-flight media range.
    if(reloading && r.url()===HOST+"/launcher.mp4" && r.failure()?.errorText==="net::ERR_ABORTED"){
      report.cancelledRange=r.headers().range || "video";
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
  const copy=await el(".copy").textContent();
  check("spoken launcher and direct launch",copy.includes("open launcher") && copy.includes("launch Chrome") && !/type a name/i.test(copy));
  check("site choice and confirmation",/open a website.*example\.com.*Yes/i.test(await el("#description").textContent()));
  check("Reddit and the supported subreddit",/open reddit.*open the codex subreddit.*r\/codex/i.test(await el("#description").textContent()));
  const film=el("video");
  const button=el(".film button");
  check("single silent film without player or loop",await film.count()===1 && await film.evaluate(v=>v.muted && !v.controls && !v.autoplay && !v.loop && v.paused && v.preload==="none"));
  await page.keyboard.press("Tab");
  check("skip focus first",await page.evaluate(()=>document.activeElement.classList.contains("skip")));
  await page.keyboard.press("Tab");
  check("single keyboard-accessible GitHub header link",await el("header a").count()===1 &&
    await el("header a").evaluate(a=>a===document.activeElement && a.href==="https://github.com/simpleending/batto" &&
      a.textContent.trim()==="GitHub" && !!a.querySelector('svg[aria-hidden="true"] path')));
  await el("#try").click();
  await frame();
  check("motion preference holds poster",page.url().endsWith("#example") && await film.evaluate(v=>v.paused && v.currentTime===0));
  report.playback=[];
  await button.focus();
  await page.keyboard.press("Space");
  const playing=()=>page.waitForFunction(()=>{const v=document.querySelector("video");return v.currentTime>0&&!v.paused;},null,{timeout:8000});
  await playing();
  await page.keyboard.press("Enter");
  check("keyboard pauses",await film.evaluate(v=>v.paused&&!v.controls));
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
  check("media dimensions and duration",info[0]===1440 && info[1]===900 && Math.abs(info[2]-44)<.02);
  await page.evaluate(()=>scrollTo(0,0));
  await page.waitForFunction(()=>document.querySelector("video").paused);
  await el("#try").click();
  await playing();
  await page.waitForFunction(()=>document.querySelector("video").ended,null,{timeout:56000});
  check("complete playback without error",await film.evaluate(v=>!v.error && v.currentTime>=43.98));
  await page.evaluate(()=>scrollTo(0,0));
  await frame();
  await el("#try").click();
  await frame();
  check("no auto replay",await film.evaluate(v=>v.ended&&v.paused&&!v.controls));
  await button.click();
  await playing();
  check("manual replay",await film.evaluate(v=>v.currentTime<2));
  check("public guide",await el(".readme").getAttribute("href")==="https://github.com/simpleending/batto#readme");
  check("release archive",await el(".actions a.primary").getAttribute("href")==="https://github.com/simpleending/batto/releases/latest/download/BATTO-Windows-x64.zip");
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
  await mobile.locator("video").tap();
  check("tap pauses the film",await mobile.evaluate(()=>document.querySelector("video").paused && !document.querySelector("video").controls));
  await mobile.close();
  const plain=await browser.newPage({javaScriptEnabled:false,viewport:{width:390,height:844},serviceWorkers:"block"});
  await plain.route("**/*",route=>new URL(route.request().url()).origin===HOST ? route.continue():route.abort());
  await plain.goto(HOST+"/");
  check("HTML fallback",await plain.locator("video[poster]:not([controls])").count()===1 && await plain.locator("#description").count()===1);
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
