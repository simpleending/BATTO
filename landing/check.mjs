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
const seal = createHash("sha256").update(Buffer.concat(data)).digest("hex");
const report = {seal, bytes:data.slice(0,6).reduce((n,f)=>n+f.length,0), errors:[], sizes:[], blocked:[], checks:[]};
const HOST = "http://127.0.0.1:4289";
const allowed = ["/", "/README.md", ...assets.slice(0,6).map(a=>"/"+a)];
function check(name, ok){ report.checks.push({name,ok}); if(!ok)report.errors.push(name); }
let browser;
const server=preview(4289);
await once(server, "listening");
try {
  browser=await chromium.launch({headless:true, chromiumSandbox:true, args:["--disable-background-networking","--disable-sync","--no-first-run","--disable-extensions"]});
  const context=await browser.newContext({viewport:{width:1440,height:900}, serviceWorkers:"block"});
  await context.route("**/*", async route=>{
    const req=route.request(); const url=new URL(req.url());
    if(url.origin===HOST && allowed.includes(url.pathname) && !url.search && req.method()==="GET") return route.continue();
    report.blocked.push(url.origin); return route.abort();
  });
  const page=await context.newPage();
  page.setDefaultTimeout(2500);
  page.on("pageerror", e=>report.errors.push(e.message));
  page.on("console", m=>{ if(m.type()==="error" || m.type()==="warning")report.errors.push(m.text().slice(0,160)); });
  page.on("requestfailed",r=>report.errors.push("asset failed: "+r.url().slice(0,85)));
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
  await page.goto(HOST+"/");
  const frame=()=>page.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
  const save=async name=>await page.screenshot({path:dir+tag+"-"+name+".png",fullPage:true,animations:"disabled"});
  for(const [width,height] of [[1440,900],[1920,1080],[1280,800],[1024,768],[1009,720],[930,740],[768,1024],[737,970],[736,970],[640,900],[430,932],[390,844],[375,812],[361,780],[352,744],[320,640]]){
    await page.setViewportSize({width,height});
    await frame();
    const result=await page.evaluate(()=>{
      const rect=(q)=>document.querySelector(q).getBoundingClientRect();
      const tagline=rect(".tagline").height/parseFloat(getComputedStyle(document.querySelector(".tagline")).lineHeight);
      const hero=rect(".hero"), print=rect(".print"),copy=rect(".copy");
      const cmd=document.querySelector("#command"); const flags=cmd.textContent==="cargo run --locked --offline -- app" && cmd.children.length===2 && [...cmd.children].every(word=>word.clientHeight<parseFloat(getComputedStyle(cmd).fontSize)*1.7 && word.scrollWidth<=cmd.clientWidth+1);
      const small=[...document.querySelectorAll("button:not([hidden]), a:not(.skip), input")].filter(n=>n.offsetWidth<24 || n.offsetHeight<44).map(n=>n.id||n.innerText);
      return {flags,width:innerWidth, overflow:document.documentElement.scrollWidth-innerWidth, tagline:Math.round(tagline), heroBottom:Math.round(hero.bottom), art:Math.round(print.width),small, assets:[...document.querySelectorAll("img")].every(i=>i.naturalWidth>0)};
    });
    report.sizes.push(result);
    check("no broken command flags at "+width,result.flags);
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
  const eq=async (s,t)=>await el(s).textContent()===t;
  const state=async (s,t,enabled)=>await eq("#phase",s) && await eq("#target",t) && (await el("#confirm").isEnabled())===enabled;
  check("initial",await state("Ready","Page down",true));
  await page.keyboard.press("Tab");
  check("skip focus first",await page.evaluate(()=>document.activeElement.classList.contains("skip")));
  await el("#try").click();
  check("target focus",await page.evaluate(()=>document.activeElement.id==="phrase"));
  await el("#confirm").click();
  await el("[data-phrase='a little more']").click();
  check("same-direction follow up",await state("Ready","Down a bit",true));
  await el("#confirm").click();
  check("small scroll",await page.evaluate(()=>document.getElementById("demo").style.getPropertyValue("--position")==="90%"));
  await el("#confirm").click();
  await el("#reset").click();
  await el("#phrase").fill("open not");
  check("incomplete stays preview",await state("Preview","Notepad",false));
  await page.keyboard.type("epad");
  check("typing",await state("Ready","Notepad",true));
  await page.keyboard.press("Enter");
  check("enter does not confirm",await state("Ready","Notepad",true));
  await page.keyboard.press("Tab"); await page.keyboard.press("Enter");
  check("keyboard confirmation",await state("Selected","Notepad",true));
  check("no animation reduced motion",await page.evaluate(()=>getComputedStyle(document.querySelector("#target"),"::after").animationName==="none"));
  await page.keyboard.press("Enter");
  check("undo",await state("Ready","Notepad",true));
  await el("[data-phrase='open github']").click();
  check("correction",await state("Ready","GitHub",true));
  await el("#confirm").click(); check("selected",await state("Selected","GitHub",true));
  await save("selected");
  await el("[data-phrase='open chrome']").click();
  check("open browser",await state("Ready","Chrome",true));
  await el("#phrase").fill("launch chrome");
  check("launch synonym",await state("Ready","Chrome",true));
  await el("#phrase").fill("send this");
  check("unlisted action",await state("No match","Try open Chrome",false));
  await el("#phrase").fill("open notepad actually github");
  check("correction phrase",await state("Ready","GitHub",true));
  await el("#phrase").fill("<not-a-control>");
  check("unrecognized",await state("No match","Try open Chrome",false));
  await page.keyboard.press("Escape");
  check("escape",await state("Ready","Page down",true));
  await el("[data-phrase='open notepad']").click();
  check("complete",await state("Ready","Notepad",true));
  await el("#reset").click();
  check("reset",await state("Ready","Page down",true));
  // Test the failure path without writing the system clipboard.
  await page.evaluate(()=>Object.defineProperty(navigator,"clipboard",{value:{writeText:async()=>{throw Error("Denied in test");}}}));
  await el("#copy").click();
  check("copy denied selects command",await page.evaluate(()=>window.getSelection().toString()===document.querySelector("#command").textContent));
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
  await mobile.locator("[data-phrase='open notepad']").tap();
  await mobile.locator("#confirm").tap();
  check("touch demo",await mobile.locator("#phase").innerText()==="Selected");
  await mobile.close();
  const plain=await browser.newPage({javaScriptEnabled:false,viewport:{width:390,height:844},serviceWorkers:"block"});
  await plain.route("**/*",route=>new URL(route.request().url()).origin===HOST ? route.continue():route.abort());
  await plain.goto(HOST+"/");
  check("HTML fallback",await plain.locator("#static-example").isVisible() && !await plain.locator("#demo").isVisible());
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
