// Offline, including time spent in Apple's own dialog. No account commands.
const { chromium }=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
const {pathToFileURL}=require('node:url');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 try{
  for(const lang of ['en','zh']){
   const p=await browser.newPage({viewport:{width:472,height:306}});
   const errors=[];p.on('pageerror',e=>errors.push(e.message));
   await p.route(/^https?:/,r=>r.abort());
   await p.addInitScript(()=>{
    window.chrome=window.chrome||{};
    const bridge=window.chrome.webview=new EventTarget();
    window.sent=[];bridge.postMessage=s=>sent.push(s);
    window.emit=data=>bridge.dispatchEvent(new MessageEvent('message',{data}));
    localStorage.setItem('scope','all');localStorage.setItem('driveSoundEnabled','false');
   });
   await p.goto(pathToFileURL(path.resolve('dist/build-windows',lang==='zh'?'':'English','app/index.html')).href);
   await p.evaluate(()=>{
    emit({type:'source',source:'apple',onlineSearch:true});
    emit({type:'library',albums:[{id:'local',storeId:'124',title:'Shore',artist:'Early',tracks:[]}]});
    window.approve=(serial,waiting)=>emit({type:'libraryApproval',provider:'apple',serial,waiting});
    window.changes=()=>sent.filter(s=>s.startsWith('albumSave:'));
    window.views=()=>sent.filter(s=>s==='apple:reviewApproval').length;
    approve(0,true);
   });
   const status=p.locator('#status');
   assert.equal(await status.getAttribute('role'),'button');
   await status.click();
   const card=p.locator('#covers [data-id=local]');
   await card.click({button:'right'});
   assert.deepEqual(await p.evaluate(()=>[views(),!!saveHold,changes().length]),[2,false,0]);
   await p.evaluate(()=>{approve(0,false);showSearch()});
   await p.waitForTimeout(400);
   await p.locator('#albumQuery').focus();
   await card.hover();await p.mouse.down({button:'right'});
   await p.waitForTimeout(350);
   assert.equal(await p.evaluate(()=>!!saveHold),true,'input blur should not cancel a hold');
   await p.waitForTimeout(1250);await p.mouse.up({button:'right'});
   assert.equal(await p.evaluate(()=>!!removal),true);
   await p.clock.install();await p.locator('#removalConfirm').click();
   await p.evaluate(()=>approve(savePending.serial,true));
   await p.clock.fastForward(61000);
   await p.evaluate(()=>emit({type:'media',state:{title:'Elsewhere',album:'Other',artist:'A',paused:true,available:true}}));
   assert.equal(await p.evaluate(()=>savePending?.serial),1);
   assert.equal(await p.evaluate(()=>$('status').textContent===ui.save.approval),true);
   await status.press('Enter');
   await card.click({button:'right'});
   assert.deepEqual(await p.evaluate(()=>[views(),changes().length,!!saveHold]),[4,1,false]);
   await p.evaluate(()=>{approve(1,false);emit({type:'library',albums:[]});emit({type:'albumSaved',provider:'apple',serial:1,saved:false})});
   assert.deepEqual(await p.evaluate(()=>[!!removal,!!savePending,visible.length,!!$('status').getAttribute('role')]),[false,false,0,false]);
   await p.evaluate(()=>{approve(0,true);emit({type:'source',source:'spotify'});approve(0,true)});
   assert.equal(await status.getAttribute('role'),null);
   assert.deepEqual(errors,[]);
   console.log(lang,'PASS existing prompt, review action, input blur, 61s native wait, no repeated removal, confirmed sync and source reset');
   await p.close();
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
