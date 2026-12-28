import { createRequire } from "node:module";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { createHash } from "node:crypto";
import { once } from "node:events";
import { preview, readingPages } from "./preview.mjs";
import { checkGuideTools } from "./guide-checks.mjs";

const require = createRequire(import.meta.url);
const { chromium } = require("playwright-core");
const version = readFileSync(new URL("../windows/RELEASE_VERSION", import.meta.url), "utf8").trim();
if (!/^\d+\.\d+\.\d+\.\d+$/.test(version)) throw Error("invalid Windows release version");
const releaseBase = "https://github.com/simpleending/batto/releases";
const releaseNotes = releaseBase + "/tag/v" + version;
const releaseAssets = releaseBase + "/download/v" + version + "/BATTO-Windows-x64";
const tag=process.argv[2] || "v5";
if(!/^v[1-9][0-9]?$/.test(tag)) throw Error("bad tag");
const dir = fileURLToPath(new URL("./.qa/", import.meta.url));
mkdirSync(dir,{recursive:true});
const home = ["index.html","example.js","navigation.js","style.css","wordmark.svg","crest.svg","shakuhachi.webp","crane.webp","crane-small.webp","flute-small.webp"];
const assets = [...home,"commands.js","verify.js","guide-checks.mjs","preview.mjs","../README.md",
  ...readingPages.map(p=>p+".html"),"404.html","wind.svg","voice.png","scroll.png","sitemap.xml","robots.txt"];
const data=assets.map(p=>readFileSync(new URL("./"+p,import.meta.url)));
const media=["launcher.jpg","launcher.mp4","portrait.jpg","portrait.mp4","launcher-start.jpg","portrait-start.jpg"];
const seal = createHash("sha256").update(Buffer.concat([...data,...media.map(p=>readFileSync(new URL(p,import.meta.url)))])).digest("hex");
const report = {seal, bytes:data.slice(0,home.length).reduce((n,f)=>n+f.length,0), errors:[], sizes:[], blocked:[], checks:[]};
const HOST = "http://127.0.0.1:4289";
const allowed = ["/", "/README.md", "/commands.js", "/verify.js", ...readingPages.map(p=>"/"+p), "/wind.svg", "/voice.png","/scroll.png", ...[...home,...media].map(a=>"/"+a)];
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
    // A reload can supersede a pending range. Verify the decoded result below.
    if(reloading && r.headers().range && [HOST+"/launcher.mp4",HOST+"/portrait.mp4"].includes(r.url()) && r.failure()?.errorText==="net::ERR_ABORTED"){
      (report.cancelledRanges??=[]).push({during:"reload",range:r.headers().range});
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
  for(const [width,height] of [[1440,900],[1920,1080],[1280,720],[1024,768],[1009,720],[930,740],[768,1024],[737,970],[736,970],[640,900],[430,932],[390,844],[375,812],[361,780],[352,744],[320,640]]){
    await page.setViewportSize({width,height});
    await page.locator(".illustrations img").evaluateAll(images=>Promise.all(images.map(i=>i.decode())));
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
    check("center and illustrated margins "+width, await page.evaluate(()=>{
      const box=q=>document.querySelector(q).getBoundingClientRect();
      const left=box(".crane"),right=box(".print"),name=box("#name");
      return Math.abs(name.left+name.right-innerWidth)<2 && left.right<right.left &&
        Math.abs(left.bottom-right.bottom)<2 && (matchMedia("(max-width:46rem)").matches
          ? Math.min(left.top,right.top)>box(".first").bottom+5
          : left.right<box(".primary").left && right.left>box(".hero .start").right);
    }));
    if(width===1280 || width===390 || width===320)
      check("first command above fold "+width,await page.locator(".first").evaluate(e=>e.getBoundingClientRect().bottom<=innerHeight));
    if([1920,1440,1280,768,390,320].includes(width))await save(String(width));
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
  check("phone poster after resize",await film.evaluate(v=>v.poster.endsWith("/portrait.jpg") && v.currentSrc.endsWith("/portrait.mp4")));
  check("paper before playback",await film.evaluate(v=>getComputedStyle(v).backgroundColor===getComputedStyle(document.documentElement).backgroundColor));
  check("single silent film without player or loop",await film.count()===1 && await film.evaluate(v=>v.muted && !v.controls && !v.autoplay && !v.loop && v.paused && v.preload==="none"));
  check("separate command and voice help links",await el("main > nav a[href='/docs#commands']").isVisible() &&
    await el("main > nav a[href='/docs#help']").isVisible());
  check("no player or chapter controls",await el('#example :is(a,button,[role="button"],[tabindex],[controls],[data-at],track[kind="chapters"])').count()===0);
  check("noninteractive inline film with text alternative",await film.evaluate(v=>v.playsInline && v.getAttribute("aria-describedby")==="description" && getComputedStyle(v).pointerEvents==="none"));
  await page.keyboard.press("Tab");
  check("skip focus first",await page.evaluate(()=>document.activeElement.classList.contains("skip")));
  const sections = ["/docs", "/blog", "/releases", "/about"];
  const footerPaths = [...sections, "/terms", "/privacy"];
  for (const path of sections) {
    await page.keyboard.press("Tab");
    check("header tab to "+path, await page.evaluate(path =>
      document.activeElement.matches("header nav a") && document.activeElement.pathname === path, path));
  }
  await page.keyboard.press("Tab");
  check("single keyboard-accessible GitHub header link",await el("header .repo-link").count()===1 &&
    await el("header .repo-link").evaluate(a=>a===document.activeElement && a.href==="https://github.com/simpleending/batto" &&
      a.textContent.trim()==="GitHub" && !!a.querySelector('svg[aria-hidden="true"] path')));
  await page.keyboard.press("Tab");
  check("matching release badge above wordmark",await el(".release").evaluate((a,{url,version})=>
    a===document.activeElement && a.href===url &&
    a.textContent.trim().startsWith("v"+version+" ") && a.getBoundingClientRect().bottom<=document.querySelector("#name").getBoundingClientRect().top,
    {url:HOST+"/releases",version}));
  await page.evaluate(()=>document.querySelector("#example").scrollIntoView());
  await frame();
  check("motion preference holds poster", await film.evaluate(v=>v.paused && v.currentTime===0));
  report.playback=[];
  const playing=()=>page.waitForFunction(()=>{const v=document.querySelector("video");return v.currentTime>0&&!v.paused;},null,{timeout:8000});
  await page.evaluate(()=>scrollTo(0,0));
  await frame();
  await page.emulateMedia({reducedMotion:"no-preference"});
  reloading=true;
  await page.reload();
  reloading=false;
  await frame();
  check("no early play",await film.evaluate(v=>v.paused && !v.currentTime));
  check("motion uses the phone opening shot",await film.evaluate(v=>v.poster.endsWith("/portrait-start.jpg")));
  await film.evaluate(v=>window.scrollBy(0,v.getBoundingClientRect().top-innerHeight+v.clientHeight*.32));
  await page.waitForFunction(()=>document.querySelector("video").preload==="auto");
  check("partially visible film buffers without playing",await film.evaluate(v=>v.paused && v.currentTime===0));
  await film.scrollIntoViewIfNeeded();
  await playing();
  const info=await film.evaluate(v=>[v.videoWidth,v.videoHeight,v.duration]);
  report.playback.push(info);
  check("portrait dimensions and duration",info[0]===900 && info[1]===1220 && Math.abs(info[2]-47)<.02);
  await page.evaluate(()=>scrollTo(0,0));
  await page.waitForFunction(()=>document.querySelector("video").paused);
  await film.scrollIntoViewIfNeeded();
  await playing();
  await page.waitForFunction(()=>document.querySelector("video").ended,null,{timeout:56000});
  check("complete playback without error",await film.evaluate(v=>!v.error && v.currentTime>=46.98));
  await page.evaluate(()=>scrollTo(0,0));
  await frame();
  await page.evaluate(()=>document.querySelector("#example").scrollIntoView());
  await frame();
  check("no auto replay",await film.evaluate(v=>v.ended&&v.paused&&!v.controls));
  reloading=true;
  await page.setViewportSize({width:1440,height:900});
  await frame();
  check("keep the film on rotation after play",await film.evaluate(v=>v.currentTime>0 && v.currentSrc.endsWith("/portrait.mp4")));
  await page.reload();
  reloading=false;
  await film.scrollIntoViewIfNeeded();
  await playing();
  const wide=await film.evaluate(v=>[v.videoWidth,v.videoHeight,v.duration]);
  check("desktop opening shot",await film.evaluate(v=>v.poster.endsWith("/launcher-start.jpg")));
  report.playback.push(wide);
  check("landscape dimensions and duration",wide[0]===1440 && wide[1]===900 && Math.abs(wide[2]-47)<.02);
  await page.emulateMedia({reducedMotion:"reduce"});
  await page.waitForFunction(()=>document.querySelector("video").paused);
  check("motion preference stops active playback",await film.evaluate(v=>v.paused&&!v.ended));
  // Let the desktop film finish before tearing down its context mid-transfer.
  await page.emulateMedia({reducedMotion:"no-preference"});
  await playing();
  await page.waitForFunction(()=>document.querySelector("video").ended,null,{timeout:56000});
  check("complete landscape playback after resuming",await film.evaluate(v=>!v.error && v.currentTime>=46.98));
  check("public guide remains in the footer",await el("footer nav a[href='/docs']").isVisible());
  check("no repeat onboarding block on the landing",await el("#repository").count()===0 && !/Extract the ZIP|Nearby voices can trigger actions/i.test(await el("main").innerText()));
  check("latest release archive",await el(".actions a.primary").getAttribute("href")===releaseBase+"/latest/download/BATTO-Windows-x64.zip");
  check("download requirements",await el(".actions a.primary").getAttribute("aria-describedby")==="requirements" &&
    await el(".actions #requirements").textContent()==="Windows x64 · US English · Verify unsigned ZIP" &&
    await el("#requirements a").getAttribute("href")==="/releases#verify");
  const sitemap=await (await fetch(HOST+"/sitemap.xml")).text();
  const missing=await fetch(HOST+"/missing-page");
  check("missing page",missing.status===404 && (await missing.text()).includes("Page not found"));
  const paths=readingPages.map(s=>"/"+s);
  check("footer links",JSON.stringify(await page.locator("footer nav a").evaluateAll(links=>links.map(a=>a.pathname)))===JSON.stringify(footerPaths));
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
      const post = path.startsWith("/blog/");
      const current = post ? "header a[aria-current=location]" :
        ["/terms","/privacy"].includes(path) ? "footer a[aria-current=page]" : "header a[aria-current=page]";
      return one("h1") && one("main") && one(current) &&
        document.querySelector(current).pathname===(post?"/blog":path) &&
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
    if(path==="/docs") {
      check("docs latest Windows release",await reader.locator(".opening .primary").getAttribute("href")===releaseAssets+".zip");
      check("docs release links match Windows package",
        await reader.locator(".release-notes").getAttribute("href")===releaseNotes &&
        await reader.locator(".release-checksum").getAttribute("href")===releaseAssets+".zip.sha256" &&
        await reader.locator(".release-manifest").getAttribute("href")===releaseAssets+".manifest.json");
    }
    if (path==="/releases") {
      check("notes correspond to Windows version",await reader.locator("h2").first().textContent()==="v"+version &&
        await reader.locator(".opening .primary").getAttribute("href")===releaseAssets+".zip" &&
        await reader.locator("a[href='"+releaseNotes+"']").count()===1);
      check("release verification links", await reader.locator(".release-checksum").getAttribute("href")===releaseAssets+".zip.sha256" &&
        await reader.locator(".release-manifest").getAttribute("href")===releaseAssets+".manifest.json" &&
        /^[a-f0-9]{64}$/.test(await reader.locator(".digest").textContent()));
    }
    check(path+" footer", JSON.stringify(await reader.locator("footer nav a").evaluateAll(links=>links.map(a=>a.pathname)))===JSON.stringify(footerPaths));
    for(const width of [1440,1024,768,390,320]) {
      await reader.setViewportSize({width,height:width<600?844:900});
      const ok=await reader.evaluate(()=>document.documentElement.scrollWidth<=innerWidth &&
        [...document.querySelectorAll("a:not(.skip)")].every(a=>a.getBoundingClientRect().right<=innerWidth+1) &&
        [...document.images].every(i=>i.naturalWidth>0));
      check(path+" frame "+width,ok);
      if([1440,390,320].includes(width))await reader.screenshot({path:dir+tag+path.replaceAll("/","-")+"-"+width+".png",fullPage:true});
    }
    const topic=reader.locator(".index a").first();
    await topic.hover();
    check(path+" topic feedback",await topic.evaluate(a=>getComputedStyle(a, "::before").width==="6px"));
    await reader.keyboard.press("Tab");
    check(path+" skip",await reader.evaluate(()=>document.activeElement.classList.contains("skip")));
    await reader.keyboard.press("Enter");
    check(path+" skip target",reader.url().endsWith("#main"));
    const links=await reader.locator("main :is(a, input, button):visible, footer a").count();
    for(let i=0;i<links;i++) {
      await reader.keyboard.press("Tab");
      const visible=await reader.evaluate(()=>{
        const a=document.activeElement, rect=a.getBoundingClientRect();
        return a.matches("a, input, button") && rect.height>0 && rect.bottom>0 && rect.top<innerHeight && getComputedStyle(a).outlineStyle!=="none";
      });
      check(path+" visible keyboard stop "+i,visible);
    }
    if(process.env.BATTO_AXE) {
      await reader.evaluate(readFileSync(require.resolve("axe-core/axe.min.js"), "utf8"));
      const violations=await reader.evaluate(async()=> (await window.axe.run()).violations.map(v=>[v.id,v.impact,v.nodes.map(n=>n.target)]));
      report.pages.push({path,violations});
      check(path+" accessibility",!violations.some(v=>["critical","serious"].includes(v[1])));
    }
    await checkGuideTools(reader, path, version, check);
  }
  await reader.addInitScript(() => {
    addEventListener("pagereveal", async ({viewTransition}) => {
      if (!viewTransition) {
        window.routeMotion = 0;
        return;
      }
      await viewTransition.ready;
      const docs = document.querySelector("header a[href='/docs']");
      const { x, y, width, height } = docs.getBoundingClientRect();
      window.docsReachable = document.elementFromPoint(x+width/2, y+height/2) === docs;
      const animations = document.getAnimations();
      window.printMoves = ["heading", "sun", "marker"].every(name => animations.some(a =>
        a.effect.pseudoElement === "::view-transition-group("+name+")" && a.effect.getTiming().duration === 640));
      const motion = animations.find(a =>
        a.effect.pseudoElement === "::view-transition-group(scrolling)" ||
        (a.effect.pseudoElement === "::view-transition-new(page)" && a.animationName === "page-in"));
      window.routeMotion = motion?.effect.getTiming().duration ?? -1;
    });
  });
  for (const source of ["/", "/blog"]) {
    for (const reducedMotion of ["no-preference", "reduce"]) {
      await reader.emulateMedia({reducedMotion});
      await reader.goto(HOST+source);
      await reader.locator("main a[href='/blog/scrolling']").first().click();
      await reader.waitForURL(HOST+"/blog/scrolling");
      await reader.waitForFunction(() => "routeMotion" in window);
      const ms = await reader.evaluate(() => window.routeMotion);
      check(source+" article "+reducedMotion, reducedMotion === "reduce" ? ms === 0 : ms >= 200 && ms <= 260);
      if (reducedMotion === "no-preference") {
        check(source+" Docs clickable during transition", await reader.evaluate(() => window.docsReachable));
        await reader.waitForFunction(() => !document.activeViewTransition);
        await reader.locator("header a[href='/docs']").click();
        await reader.waitForURL(HOST+"/docs");
        await reader.waitForFunction(() => "routeMotion" in window);
        check("Docs page entrance", await reader.evaluate(() => window.routeMotion === 640 && window.docsReachable));
        await reader.waitForFunction(() => !document.activeViewTransition);
        await reader.goBack({waitUntil:"commit"});
        await reader.waitForURL(HOST+"/blog/scrolling", {waitUntil:"commit"});
        await reader.waitForFunction(() => "routeMotion" in window && !document.activeViewTransition);
        check("Back skips page motion", await reader.evaluate(() => window.routeMotion === 0));
      }
    }
  }
  for (const reducedMotion of ["no-preference", "reduce"]) {
    await reader.emulateMedia({reducedMotion});
    await reader.goto(HOST+"/");
    for (const path of [...sections, "/terms", "/privacy", "/"]) {
      const nav = sections.includes(path) ? "header" : "footer";
      await reader.locator(nav+" a[href='"+path+"']").click();
      await reader.waitForURL(HOST+path);
      await reader.waitForFunction(() => "routeMotion" in window && !document.activeViewTransition);
      const ms = await reader.evaluate(() => window.routeMotion);
      check(path+" page "+reducedMotion, ms === (reducedMotion === "reduce" ? 0 : 640));
      if (reducedMotion === "no-preference" && ["/blog", "/releases", "/about"].includes(path)) {
        check(path+" shared heading, sun and navigation", await reader.evaluate(() => window.printMoves));
      }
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
  check("only the matching poster is fetched",await mobile.evaluate(()=>performance.getEntriesByType("resource")
    .filter(e=>e.name.endsWith(".jpg")).map(e=>new URL(e.name).pathname).join(",")==="/portrait-start.jpg"));
  await mobile.screenshot({path:dir+tag+"-phone.png",fullPage:true});
  await mobile.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
  report.mobile=await mobile.evaluate(()=>window.battoMetrics);
  const phoneFilm=mobile.locator("video");
  await phoneFilm.scrollIntoViewIfNeeded();
  await mobile.waitForFunction(()=>document.querySelector("video").currentTime>0);
  const box=await phoneFilm.boundingBox();
  await mobile.touchscreen.tap(box.x+box.width/2,box.y+box.height/2);
  check("tap leaves film playing inline",await phoneFilm.evaluate(v=>!v.paused&&!v.controls&&v.playsInline&&!document.fullscreenElement));
  await mobile.emulateMedia({reducedMotion:"reduce"});
  await mobile.waitForFunction(()=>document.querySelector("video").paused);
  await mobile.screenshot({fullPage:true});
  await mobile.emulateMedia({reducedMotion:"no-preference"});
  await mobile.waitForFunction(()=>!document.querySelector("video").paused,null,{timeout:5000});
  check("visible film resumes when motion is restored",await phoneFilm.isVisible());
  await mobile.close();
  const plain=await browser.newPage({javaScriptEnabled:false,viewport:{width:390,height:844},serviceWorkers:"block"});
  await plain.route("**/*",route=>new URL(route.request().url()).origin===HOST ? route.continue():route.abort());
  await plain.goto(HOST+"/");
  check("HTML fallback",await plain.locator("video").isHidden() && await plain.locator("#description").count()===1 &&
    await plain.locator("#example img").evaluate(i=>i.naturalWidth===900 && i.clientWidth>0));
  await plain.locator(".hero .start").click();
  check("static first command",plain.url()===HOST+"/docs#start" && await plain.locator("#start").isVisible());
  check("commands readable without JavaScript", await plain.locator(".examples dt:visible").count()>=20 &&
    await plain.locator("#finder").isHidden());
  await plain.locator(".index a[href='#approval']").click();
  check("docs section links without JavaScript",plain.url()===HOST+"/docs#approval");
  await plain.locator("footer nav a[href='/privacy']").click();
  check("privacy from docs without JavaScript",plain.url()===HOST+"/privacy");
  await plain.locator("header .signature").click();
  check("return home without JavaScript",plain.url()===HOST+"/");
  await plain.locator("header nav a[href='/blog']").click();
  await plain.locator("#navigation h2 a").click();
  check("blog article without JavaScript", plain.url()===HOST+"/blog/scrolling");
  await plain.locator("header nav a[href='/releases']").click();
  check("versioned download without JavaScript", await plain.locator(".get-app .primary").getAttribute("href")===releaseAssets+".zip");
  check("manual verification without JavaScript", await plain.locator("#zip-check").isHidden() &&
    await plain.locator("#verify .digest").isVisible() && await plain.locator("#verify a[href='/docs#release']").isVisible());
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
