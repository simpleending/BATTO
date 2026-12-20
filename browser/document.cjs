"use strict";

// This function runs in an isolated Chromium world. Its object reference stays
// with this document. Only booleans, an epoch and the fixed acknowledgement leave.
function bindDocument(welcome) {
  let epoch = 0, pending = null;
  const retire = () => { ++epoch; pending = null; };
  for (const event of ["blur", "pagehide", "popstate", "hashchange"])
    window.addEventListener(event, retire);
  document.addEventListener("visibilitychange", retire);
  window.addEventListener("keydown",event=>{if(event.key==="Escape")retire()},true);
  const here = () => window.top === window && !document.hidden && document.hasFocus() &&
    (location.protocol === "https:" || location.href === welcome || location.href === "about:blank");
  const clean = text => (text || "").toLowerCase().trim().replace(/\s+/g," ");
  function visible(el) {
    if (!el || !el.isConnected || el.closest('[hidden],[inert],[aria-hidden="true"],[aria-disabled="true"]')) return false;
    const b = el.getBoundingClientRect();
    return b.width > 1 && b.height > 1 && b.bottom > 0 && b.top < innerHeight && b.right > 0 && b.left < innerWidth &&
      el.checkVisibility({opacityProperty:true,visibilityProperty:true});
  }
  function controls() {
    const matches = {composer:[], search:[]};
    const nodes = document.querySelectorAll("textarea,input,[contenteditable]");
    if (nodes.length > 128) return {};
    for (const node of nodes) {
      if (node instanceof HTMLInputElement && !["text","search"].includes(node.type)) continue;
      if (!(node instanceof HTMLInputElement || node instanceof HTMLTextAreaElement || node.isContentEditable)) continue;
      if (node.matches(":disabled,[readonly],[aria-readonly=true]") ||
          !["","off","on"].includes(clean(node.getAttribute("autocomplete"))) ||
          /password|passcode|card.number|security.code|one.time|cvv|\botp\b/i.test([node.id,node.getAttribute("name"),node.getAttribute("aria-label")].join(" ")) ||
          !visible(node)) continue;
      const label = clean(node.getAttribute("aria-label") || node.labels?.[0]?.textContent || node.getAttribute("placeholder"));
      if (["message composer","message","type a message","write a message","compose a message"].includes(label)) matches.composer.push(node);
      if (["search","search box","search this site"].includes(label) || (!label && node.type === "search")) matches.search.push(node);
    }
    return Object.fromEntries(Object.entries(matches).filter(([,list]) => list.length === 1).map(([kind,list]) => [kind,list[0]]));
  }
  function scroller() {
    const root = document.scrollingElement;
    const usable = node => node && node.scrollHeight > node.clientHeight + 1 &&
      (node === root || (visible(node) && /^(scroll|auto|overlay)$/.test(getComputedStyle(node).overflowY)));
    // Prefer a scrolling region that already has focus. Otherwise require
    // the page itself or one unambiguous, visible primary region.
    for (let n=document.activeElement; n && n!==document.body; n=n.parentElement)
      if (usable(n) && !n.matches("input,textarea,[contenteditable]")) return n;
    if (usable(root)) return root;
    const areas = [...document.querySelectorAll("main,[role=main],[role=feed],[role=log],[role=region]")].filter(usable);
    return areas.length === 1 ? areas[0] : null;
  }
  return {
    pin() {
      pending = null;
      if (!here()) return null;
      const fields = controls();
      pending = {fields, region:scroller(), url:location.href, start:performance.now(), epoch};
      return {epoch, composer:!!fields.composer, search:!!fields.search, scroll:!!pending.region};
    },
    act(action, deadline) {
      const task=pending;
      if (action !== "check") pending=null;
      const live=()=>task && here() && task.epoch===epoch && task.url===location.href &&
        performance.now()-task.start < 35000 && Date.now() <= deadline;
      if (!live()) return false;
      if (action === "check") return true;
      if (action === "composer" || action === "search") {
        const field=task.fields[action];
        if (!field || controls()[action]!==field || !live()) return false;
        field.focus({preventScroll:true});
        return live() && field.isConnected && document.activeElement===field && controls()[action]===field;
      }
      const steps = {scroll2:2,"scroll-2":-2,scroll1:1,"scroll-1":-1};
      if (!Object.hasOwn(steps,action)) return false;
      const node=task.region, step=steps[action];
      if (!node || scroller()!==node || !live()) return false;
      const before=node.scrollTop;
      const pixels=Math.abs(step)===2 ? Math.max(1,Math.round(node.clientHeight*.85)) : Math.min(88,Math.ceil(node.clientHeight*.15));
      node.scrollBy({top:Math.sign(step)*pixels,behavior:"instant"});
      return live() && node.isConnected && (node.scrollTop-before)*step>0;
    }
  };
}

class DocumentBridge {
  constructor(context) {
    this.context=context;
    this.pages=new WeakMap();
    this.serial=0;
    this.turn=null;
    this.generation=0;
  }
  async attach(page) {
    const session=await this.context.newCDPSession(page);
    // Playwright emulates page focus by default. Demand the browser's actual state.
    await session.send("Emulation.setFocusEmulationEnabled",{enabled:false});
    const {frameTree:{frame}}=await session.send("Page.getFrameTree");
    const {executionContextId}=await session.send("Page.createIsolatedWorld",{frameId:frame.id,worldName:"BATTO navigation"});
    const welcome = require("node:url").pathToFileURL(require("node:path").join(__dirname,"welcome.html")).href;
    const {result,exceptionDetails}=await session.send("Runtime.evaluate",{
      contextId:executionContextId,expression:"("+bindDocument.toString()+")("+JSON.stringify(welcome)+")",returnByValue:false
    });
    if (exceptionDetails || !result.objectId) throw Error("Unavailable document");
    const id=++this.serial;
    const record={id, call:async(method,...params)=>{
      const out=await session.send("Runtime.callFunctionOn",{
        objectId:result.objectId, functionDeclaration:method==="pin"?"function(){return this.pin()}":"function(a,b){return this.act(a,b)}",
        arguments:params.map(value=>({value})),returnByValue:true,userGesture:false
      });
      if(out.exceptionDetails) throw Error("Document changed");
      return out.result.value;
    }};
    const expire=()=>{
      if(this.pages.get(page)===record)this.pages.delete(page);
      if(this.turn?.id===id)this.turn=null;
      page.off("framenavigated",nav);
      page.off("close",expire);
      session.detach().catch(()=>{});
    };
    const nav=f=>{if(f===page.mainFrame())expire()};
    page.on("framenavigated",nav);
    page.once("close",expire);
    this.pages.set(page,record);
    return record;
  }
  async pin() {
    const serial=++this.generation;
    this.turn=null;
    const pages=this.context.pages();
    if(pages.length>16) return null;
    const eligible=(await Promise.all(pages.map(async page=>{
      try {
        const record=this.pages.get(page)||await this.attach(page);
        const info=await record.call("pin");
        return info && this.pages.get(page)===record ? {...record,info} : null;
      } catch {return null}
    }))).filter(Boolean);
    if(eligible.length!==1||serial!==this.generation)return null;
    this.turn=eligible[0];
    const {id,info}=this.turn;
    return {...info,token:id+"."+info.epoch};
  }
  async run(action,deadline=Date.now()+700) {
    const turn=this.turn;
    if(action!=="check") this.turn=null;
    if(!turn || !/^(check|composer|search|scroll-?[12])$/.test(action) || !Number.isSafeInteger(deadline))return false;
    try {return (await turn.call("act",action,Math.min(deadline,Date.now()+700)))===true}
    catch {return false}
  }
}
module.exports={DocumentBridge};
