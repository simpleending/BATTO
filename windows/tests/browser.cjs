// Requires a local Playwright installation with its own disposable test browser.
const {chromium} = require('playwright-core');
const {spawn} = require('node:child_process');
const {readFileSync} = require('node:fs');
const {createHash} = require('node:crypto');
const {resolve} = require('node:path');
const {createInterface} = require('node:readline');
const assert = require('node:assert/strict');
const delay = ms => new Promise(ok => setTimeout(ok, ms));
const root = resolve(__dirname, '../..');
const fixture = readFileSync(resolve(root,'fixtures/thread.html'));
assert.equal(createHash('sha256').update(fixture).digest('hex'), 'e97a7aa4f525ae29e01bfff7c5911bae8b1bc19868005e52c8d43d3fb3a06ed7');
async function run() {
  const browser = await chromium.launch({headless:false, chromiumSandbox:true, executablePath:process.env.BATTO_TEST_CHROMIUM,
    args:['--disable-background-networking','--disable-sync','--disable-extensions','--no-first-run','--window-size=1024,850']});
  let child;
  try {
    const session = await browser.newBrowserCDPSession();
    const pid = (await session.send('SystemInfo.getProcessInfo')).processInfo.find(p=>p.type==='browser').id;
    await session.detach();
    const context = await browser.newContext({offline:true,serviceWorkers:'block',viewport:null});
    let requests = 0;
    await context.route('**/*', route => {requests++; console.log('Blocked fixture request', new URL(route.request().url()).origin); return route.abort();});
    const a=await context.newPage(), b=await context.newPage();
    for (const page of [a,b]) {
      await page.setContent(fixture.toString());
      await page.evaluate(()=>{
        window.fieldFocuses=0;
        document.addEventListener('focusin',e=>{if(e.target.matches('textarea')) fieldFocuses++});
        document.addEventListener('beforeinput',e=>{e.preventDefault();fixtureMetrics.textEdits++},true);
      });
    }
    await a.bringToFront();
    await delay(420);
    console.log('Isolated Chromium',browser.version());
    child = spawn(resolve(process.env.CARGO_TARGET_DIR || resolve(root,'target'),'windows-verification/Batto.Fixture.exe'),[String(pid)],{windowsHide:true,stdio:['pipe','pipe','inherit']});
    const lines = createInterface({input:child.stdout})[Symbol.asyncIterator]();
    async function read(){
      const {value,done}=await lines.next();
      assert.ok(!done,'Fixture exited before readback');
      console.log(value);
      return value.split(' ');
    }
    const send = msg => child.stdin.write(msg+'\n');
    const inspect = page => page.evaluate(()=>({id:document.activeElement.id,focused:document.hasFocus(),hits:fieldFocuses,
      edits:fixtureMetrics.textEdits,sends:fixtureMetrics.sendAttempts}));
    const samples=[];
    for(const mode of ['cold','warm','warm','warm','warm','stop','switch','return','swap','ambiguous']){
      await a.bringToFront();
      await a.evaluate(()=>{document.activeElement.blur(); window.fieldFocuses=0});
      if(mode==='ambiguous') await a.evaluate(()=>{
        const e=document.querySelector('#editor-104'); e.hidden=false; e.setAttribute('aria-label','Message composer');
      });
      await delay(mode==='return'?520:160);
      send(mode);
      const pin=await read();
      assert.equal(pin[1],'True','original tab and document must be bound for every case');
      assert.equal(pin[2],mode==='ambiguous'?'False':'True','original editor eligibility');
      if(mode==='switch' || mode==='return'){await b.bringToFront();await delay(130);}
      if(mode==='return'){await a.bringToFront();await delay(100);}
      if(mode==='swap') await a.evaluate(()=>{const e=document.querySelector('#editor-103');e.replaceWith(e.cloneNode());});
      send('go');
      const result=await read();
      await delay(90);
      const here=await inspect(a), there=await inspect(b);
      console.log(mode,here.id || 'no editor',here.hits,'other',there.hits,'sends',here.sends+there.sends,'edits',here.edits+there.edits);
      assert.equal(here.sends+here.edits+there.sends+there.edits+there.hits+requests,0);
      assert.equal(result[6],'True','overlay must preserve native foreground');
      const good = mode==='cold'||mode==='warm';
      if(good){
        assert.equal(pin[1],'True','bind original document');
        assert.equal(pin[2],'True','exact readable editor');
        assert.equal(here.id,'editor-103');
        assert.equal(here.focused,true);
        samples.push(Number(result[5]));
      }
      assert.equal(here.hits,good ? 1 : 0);
      assert.equal(result[1],good?'True':'False');
      send('next');
    }
    send('exit');
    samples.sort((a,b)=>a-b);
    console.log(JSON.stringify({samples,median:samples[2],p95:samples[4],requests}));
  } finally {
    if(child) child.stdin.end();
    await browser.close();
  }
}
const timer=setTimeout(()=>{console.error('Fixture deadline.');process.exit(2)},45000);
run().catch(e=>{console.error(e);process.exitCode=1}).finally(()=>clearTimeout(timer));
