"use strict";
const assert=require("node:assert/strict");
const {chromium}=require("playwright-core");
const {readFileSync}=require("node:fs");
const {join,resolve}=require("node:path");
const {spawn}=require("node:child_process");
const {createInterface}=require("node:readline");
const {performance}=require("node:perf_hooks");
const {DocumentBridge}=require("./document.cjs");
const html=readFileSync(join(__dirname,"../windows/tests/page.html"),"utf8");
const getProof=p=>p.evaluate(()=>({focus:document.activeElement.id,y:scrollY,status:document.querySelector("#proof").textContent}));
const nextFrame=p=>p.evaluate(()=>new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done()))));
const fixture=async p=>{await p.goto("about:blank");await p.setContent(html);await nextFrame(p)};
const summary=values=>{
  const sorted=values.slice().sort((a,b)=>a-b);
  return {n:sorted.length,p50:+((sorted[Math.floor((sorted.length-1)/2)]+sorted[Math.floor(sorted.length/2)])/2).toFixed(2),p95:+sorted[Math.ceil(sorted.length*.95)-1].toFixed(2),max:+sorted.at(-1).toFixed(2)};
};
async function checks(p,bridge) {
  let count=0;
  async function yes(action) {assert(await bridge.pin());assert(await bridge.run(action),action);count++}
  async function no(action) {assert.equal(await bridge.run(action),false,action);count++}
  const before=await getProof(p);
  await yes("scroll2");const y=(await getProof(p)).y;assert(y>before.y);
  await no("scroll2");
  await yes("scroll-1");assert((await getProof(p)).y<y && (await getProof(p)).y>before.y);
  await yes("scroll-2");assert.equal((await getProof(p)).y,0);
  await yes("composer");assert.equal((await getProof(p)).focus,"composer");
  await yes("search");assert.equal((await getProof(p)).focus,"search");
  for(const cmd of ["send","click","scroll3","type","composer;send","scroll-2"]) {assert(await bridge.pin());await no(cmd)}
  assert(await bridge.pin());assert.equal(await bridge.run("composer",Date.now()-50),false);count++;
  for (const op of ["replace","ambiguous","readonly","password","disabled","hidden","navigate","blur","url","relabel"]) {
    await fixture(p);
    assert((await bridge.pin())?.composer, "pin "+op);
    await p.evaluate(op=>{
      const editor=document.querySelector("#composer");
      if(op==="replace")editor.replaceWith(editor.cloneNode());
      if(op==="ambiguous")editor.after(editor.cloneNode());
      if(op==="readonly")editor.readOnly=true;
      if(op==="password")editor.setAttribute("autocomplete","current-password");
      if(op==="disabled")editor.disabled=true;
      if(op==="hidden")editor.hidden=true;
      if(op==="blur")window.dispatchEvent(new Event("blur"));
      if(op==="url")location.hash="different";
      if(op==="relabel")editor.setAttribute("aria-label","Password");
    },op);
    if(op==="navigate")await p.reload();
    await no("composer");
    if(op!=="navigate"){const proof=await getProof(p);assert.notEqual(proof.focus,"composer");assert(proof.status.endsWith("-0-0"))}
  }
  await fixture(p);
  assert(await bridge.pin());
  const other=await p.context().newPage();
  await fixture(other);
  await other.bringToFront();
  const moved=await p.evaluate(()=>document.hidden || !document.hasFocus());
  await p.bringToFront();
  if(!moved)throw Error("No actual tab departure in this browser");
  await no("composer");
  assert.equal((await getProof(other)).focus,"");assert.equal((await getProof(p)).focus,"");
  assert((await bridge.pin())?.composer);
  await other.bringToFront();
  await no("scroll2");
  assert.equal((await getProof(other)).y,0);
  await p.bringToFront();
  assert((await bridge.pin())?.search);
  await p.keyboard.press("Escape");
  await no("search");
  assert((await bridge.pin())?.composer);
  await p.reload();
  await fixture(p);
  await no("composer");
  await other.close();
  await p.evaluate(()=>{document.body.style.height="400px";const area=document.createElement("section");area.setAttribute("role","feed");area.style="height:300px;overflow:auto";area.innerHTML="<div style='height:1400px'>Test</div>";document.body.appendChild(area)});
  await yes("scroll1");
  assert((await p.evaluate(()=>document.querySelector("section").scrollTop))>0);
  await p.evaluate(()=>{const old=document.querySelector("#composer");const div=document.createElement("div");div.contentEditable="true";div.setAttribute("aria-label","Message composer");div.id="rich";old.replaceWith(div)});
  await yes("composer");assert.equal((await getProof(p)).focus,"rich");
  await fixture(p);
  const {protocol}=require("./browse.cjs");
  const dispatch=protocol(p.context());
  const msg=(id,verb)=>dispatch(id+" "+verb+" "+(Date.now()+650));
  assert.notEqual(await msg(1,"pin"),"no");
  assert.notEqual(await msg(2,"pin"),"no");
  assert.equal(await msg(1,"composer"),"no");
  assert.equal(await msg(2,"send"),"no");
  assert.equal(await msg(2,"check"),"ok");
  assert.equal(await msg(2,"search"),"ok");
  assert.equal(await msg(2,"search"),"no");
  count+=7;
  await fixture(p);
  console.log(JSON.stringify({checks:count}));
}

async function measure(p,bridge,exe,runs) {
  const child=spawn(resolve(exe),["pipe"],{stdio:["pipe","pipe","inherit"],windowsHide:true});
  const lines=createInterface({input:child.stdout})[Symbol.asyncIterator]();
  const read=async()=>{const r=await lines.next();assert(!r.done);return r.value};
  const samples=[];
  try {
    assert.equal(await read(),"READY");
    for(let i=0;i<runs;i++) {
      const n=[0,1,2,3][i%4];
      const action=["scroll2","composer","scroll-2","search"][n];
      const start=performance.now();
      const pin=await bridge.pin();assert(pin&&pin.composer&&pin.search&&pin.scroll);
      const bound=performance.now();
      const before=await getProof(p);
      child.stdin.write(n+"\n");
      assert.equal(await read(),"RELEASE");
      const released=performance.now();
      const [id,cmd,decode,duration]= (await read()).split(" ");
      assert.equal(+id,n);assert.equal(cmd,action);
      const dispatch=performance.now();
      assert(await bridge.run(cmd));
      const done=performance.now();
      await nextFrame(p);
      const result=await getProof(p);
      if(n%2===0)assert((result.y-before.y)*(n===0?1:-1)>0);
      else assert.equal(result.focus,action);
      assert(result.status.endsWith("-0-0"));
      samples.push({action,bind:bound-start,clip:+duration,decode:+decode,dom:done-dispatch,
        releaseToVerified:Math.max(+decode,dispatch-released)+done-dispatch});
      if(i%4===3)console.log(JSON.stringify(samples.slice(-4),(_k,v)=>typeof v==="number"?+v.toFixed(2):v));
    }
    for(const key of ["bind","decode","dom","releaseToVerified"])console.log(key,summary(samples.map(x=>x[key])));
    for(const kind of ["scroll","focus"])console.log(kind,summary(samples.filter(x=>x.action.startsWith("scroll")===(kind==="scroll")).map(x=>x.releaseToVerified)));
  } finally {child.stdin.end()}
}
async function workspace(p,exe) {
  const {serve,browserPid}=require("./browse.cjs");
  const pid=await browserPid(p.context().browser());
  const options={windowsHide:true,stdio:["pipe","pipe","pipe"]};
  const child=exe==="linux"
    ? spawn("/usr/bin/python3",[join(__dirname,"../linux/synthetic.py"),process.argv[4]],options)
    : spawn(resolve(exe),["--workspace",String(pid)],options);
  const times=[];
  const lines=createInterface({input:child.stderr});
  lines.on("line",line=>{
    console.log(line);
    const match=/^TIME (\S+) (\S+) (\S+)$/.exec(line);
    if(match)times.push({action:match[1],decode:+match[2],verified:+match[3]});
  });
  await Promise.all([serve(child,p.context()),new Promise((ok,fail)=>{
    child.once("error",fail);child.once("exit",code=>code===0?ok():fail(Error("Native driver "+code)));
  })]);
  assert.equal(times.length,exe==="linux"?16:24);
  for(const prefix of ["scroll","focus","all"]){
    const set=times.filter(x=>prefix==="all" || x.action.startsWith("scroll")===(prefix==="scroll"));
    console.log(prefix,summary(set.map(x=>x.verified)));
  }
  await nextFrame(p);
  const proof=await getProof(p);
  assert.equal(proof.focus,"search");assert.equal(proof.y,0);
  const n=times.length/2;
  assert.match(proof.status,new RegExp("^proof-search-0-"+n+"-"+n+"-[0-9]+-0-0$"));
}
(async()=>{
  const b=await chromium.launch({headless:true,channel:"chromium",chromiumSandbox:true,args:["--disable-background-networking","--disable-extensions","--no-first-run"]});
  try {
    const c=await b.newContext({offline:true,serviceWorkers:"block",permissions:[],acceptDownloads:false});
    const welcome=require("node:url").pathToFileURL(join(__dirname,"welcome.html")).href;
    let requests=0;
    await c.route("**/*",route=>{if(route.request().url()===welcome)return route.continue();requests++;return route.abort()});
    const p=await c.newPage();
    const bridge=new DocumentBridge(c);
    await p.goto(welcome);
    assert(await bridge.pin());
    assert(await bridge.run("scroll2"));
    assert((await bridge.pin())?.composer);
    assert(await bridge.run("composer"));
    assert.equal((await p.evaluate(()=>document.activeElement.id)),"draft");
    assert((await bridge.pin())?.search);
    assert(await bridge.run("search"));
    assert.equal((await p.evaluate(()=>document.activeElement.id)),"search");
    console.log("Practice page passed scroll, composer and search");
    await fixture(p);
    await checks(p,bridge);
    if(process.argv[3]==="workspace")await workspace(p,process.argv[2]);
    else if(process.argv[2])await measure(p,bridge,process.argv[2],Number(process.argv[3])||12);
    assert.equal(requests,0);console.log({browser:b.version(),requests,final:await getProof(p)});
  }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
