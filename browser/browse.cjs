"use strict";
const {spawn}=require("node:child_process");
const {createInterface}=require("node:readline");
const {join}=require("node:path");
const {DocumentBridge}=require("./document.cjs");

// One channel per disposable browser. No listening port, web-exposed binding,
// remote attachment, saved profile, arbitrary script or URL from the host.
function protocol(context) {
  const pages=new DocumentBridge(context);
  let active=null;
  return async line=>{
    const request=/^([1-9]\d{0,9}) (pin|check|search|composer|scroll-?[12]) (\d{13})$/.exec(line);
    if(!request)return "no";
    const [,id,verb,stamp]=request;
    const until=Number(stamp);
    if(until<Date.now()||until>Date.now()+1000)return "no";
    if(verb==="pin"){
      active=null;
      const pin=await pages.pin();
      if(!pin || Date.now()>until)return "no";
      active=id;
      return pin.token+" "+Number(pin.composer)+Number(pin.search);
    }
    if(active!==id)return "no";
    if(verb!=="check")active=null;
    return await pages.run(verb,until)?"ok":"no";
  };
}

async function browserPid(browser) {
  const session=await browser.newBrowserCDPSession();
  try {
    const info=await session.send("SystemInfo.getProcessInfo");
    return info.processInfo.find(x=>x.type==="browser").id;
  } finally {await session.detach()}
}

async function serve(child,context) {
  const route=protocol(context);
  const input=createInterface({input:child.stdout,crlfDelay:Infinity});
  child.stdin.on("error",()=>input.close());
  for await(const line of input) {
    const result=await route(line).catch(()=>"no");
    if(child.stdin.destroyed)break;
    child.stdin.write(result+"\n");
  }
}

async function main(){
  if (process.argv.length===3 && process.argv[2]==="--check") {
    process.argv.length=2;
    require("./bench.cjs");
    return;
  }
  const {chromium}=require("playwright-core");
  if (process.argv.length!==2 || !["win32","linux"].includes(process.platform))
    throw Error("Start with node browser/browse.cjs on Windows or Linux.");
  const win=process.platform==="win32";
  const app=join(__dirname,"../artifacts/Batto.Windows.exe");
  if(win&&!require("node:fs").existsSync(app))throw Error("Place the built Batto.Windows.exe in artifacts first.");
  const browser=await chromium.launch({headless:false,chromiumSandbox:true,args:["--disable-extensions","--disable-sync","--no-first-run"]});
  try {
    const context=await browser.newContext({viewport:null,permissions:[],acceptDownloads:false,serviceWorkers:"block"});
    const page=await context.newPage();
    await page.goto(require("node:url").pathToFileURL(join(__dirname,"welcome.html")).href);
    const pid=String(await browserPid(browser));
    const child=spawn(win?app:"/usr/bin/python3",win?["--workspace",pid]:[join(__dirname,"../linux/panel.py")],{
      windowsHide:false,shell:false,stdio:["pipe","pipe","inherit"]});
    const finished=new Promise((done,fail)=>{
      child.once("error",fail);
      child.once("exit",code=>code===0?done():fail(Error("BATTO closed with status "+code)));
    });
    browser.once("disconnected",()=>child.stdin.end());
    console.log("Private BATTO browser. Use a new HTTPS tab or try the local test page. Quitting the launcher closes this temporary browser.");
    await Promise.all([serve(child,context),finished]);
  } finally {await browser.close()}
}
module.exports={protocol,serve,browserPid};
if(require.main===module)main().catch(err=>{console.error(err.message);process.exitCode=1});
