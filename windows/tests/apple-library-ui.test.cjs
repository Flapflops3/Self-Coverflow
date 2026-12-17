// Run against compiled shelves with an isolated, offline Apple Music protocol.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
const {pathToFileURL}=require('node:url');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 try{
  for(const lang of ['zh','en']){
   const p=await browser.newPage({viewport:{width:472,height:306},reducedMotion:'no-preference'});
   const errors=[];
   p.on('pageerror',e=>errors.push(e.message));
   await p.route(/^https?:/,r=>r.abort());
   await p.addInitScript(()=>{
    window.chrome=window.chrome||{};const w=window.chrome.webview=new EventTarget();
    window.sent=[];w.postMessage=x=>sent.push(x);
    window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));
    localStorage.setItem('scope','all');localStorage.setItem('driveSoundEnabled','false');
   });
   await p.goto(pathToFileURL(path.resolve('dist/build-windows',lang==='zh'?'':'English','app/index.html')).href);
   await p.evaluate(()=>{
    window.library=(items)=>emit({type:'library',albums:items});
    window.snapshot={id:'id-1',storeId:'1024',title:'Midnight Express',artist:'Test Artist',favorite:false,tracks:[{title:'Lights'}]};
    emit({type:'source',source:'apple',onlineSearch:true});library([snapshot]);
    window.changes=()=>sent.filter(s=>s.startsWith('albumSave:'));
    window.marks=()=>[...covers.querySelectorAll('.saved-album')].map(card=>card.dataset.id);
    window.events=[];covers.addEventListener('animationstart',e=>{if(e.animationName.startsWith('corner-'))events.push(e.animationName)});
    window.disc={...snapshot,id:'am-1024',market:'hk'};
    window.artistSearch=()=>{
     showSearch();query.value='Test Artist';query.dispatchEvent(new Event('input'));
     const artistIndex=results.findIndex(x=>x.singer);
     if(artistIndex>=0)matches.children[artistIndex].click();
     else commitQuery(); // No local suggestion remains after removing the only album.
     emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[{key:'46',name:'Test Artist'}],albums:[]});
     emit({type:'lookup',provider:'apple',kind:'discs',serial:submitted.serial,albums:[disc]});
    };
   });
   assert.deepEqual(await p.evaluate(()=>marks()),[]);
   await p.evaluate(()=>artistSearch());
   await p.waitForTimeout(340);
   assert.deepEqual(await p.evaluate(()=>marks()),['id-1']);
   const hold=async()=>{
    const card=p.locator('#covers .cover').first();await card.hover();
    await p.mouse.down({button:'right'});await p.waitForTimeout(1560);await p.mouse.up({button:'right'});
   };
   await hold();await p.waitForTimeout(280);
   assert.equal(await p.evaluate(()=>document.activeElement.id),'removalCancel');
   assert.deepEqual(await p.evaluate(()=>changes()),[]);
   await p.screenshot({path:'dist/verification9/am-confirm-'+lang+'.png'});
   await p.keyboard.press('Enter');
   assert.deepEqual(await p.evaluate(()=>[!!removal,!!searchView,...changes()]),[false,true]);
   await hold();
   await p.evaluate(()=>library([{...snapshot,storeId:'9999'}]));
   assert.deepEqual(await p.evaluate(()=>[!!removal,...changes()]),[false]);
   await p.evaluate(()=>library([snapshot]));
   await p.waitForTimeout(360);await hold();await p.locator('#removalConfirm').click();
   assert.deepEqual(await p.evaluate(()=>[...marks(),...changes()]),['id-1','albumSave:apple:1:removeConfirmed:id-1']);
   await p.evaluate(()=>{
    // The normal path has no second confirmation. Only the library read can clear the mark.
    library([{...snapshot,favorite:true}]);library([snapshot]);
   });
   assert.deepEqual(await p.evaluate(()=>[...marks(),pendingSaves.size]),['id-1',1]);
   // The old cover can animate out but cannot be clicked or replaced by a
   // catalog-only card. A repeated snapshot must not replay the exit.
   assert.equal(await p.evaluate(()=>{
    library([]);emit({type:'albumSaved',serial:1,provider:'apple',saved:false});
    const exit=covers.querySelector('.cover:not([data-id])');
    return !!exit && !covers.querySelector('[data-id]') &&
     !!(exit.inert || exit.disabled || getComputedStyle(exit).pointerEvents==='none');
   }),true);
   await p.waitForTimeout(650);
   await p.evaluate(()=>library([]));
   assert.deepEqual(await p.evaluate(()=>[visible.length,covers.querySelectorAll('.cover').length,...events]),[0,0,'corner-out']);
   await p.evaluate(()=>artistSearch());
   await p.waitForTimeout(340);
   assert.deepEqual(await p.evaluate(()=>[visible[index].id,...marks()]),['am-1024']);
   await hold();
   assert.deepEqual(await p.evaluate(()=>[!!removal,changes().at(-1),...marks()]),[false,'albumSave:apple:2:add:am-1024']);
   await p.evaluate(()=>{
    library([{...snapshot,id:'id-2'}]);
    emit({type:'albumSaved',serial:2,provider:'apple',saved:true});
    library([{...snapshot,id:'id-2'}]);
   });
   await p.waitForTimeout(350);
   assert.deepEqual(await p.evaluate(()=>[...marks(),...events]),['id-2','corner-out','corner-in']);
   await p.keyboard.press('Escape');await p.waitForTimeout(310);
   assert.deepEqual(await p.evaluate(()=>marks()),[]);
   await p.evaluate(()=>artistSearch());
   assert.deepEqual(await p.evaluate(()=>[...marks(),...events]),['id-2','corner-out','corner-in']);
   await p.waitForTimeout(310);await hold();
   await p.evaluate(()=>emit({type:'source',source:'spotify'}));
   assert.deepEqual(await p.evaluate(()=>[!!removal,pendingSaves.size,changes().length]),[false,0,2]);
   assert.deepEqual(errors,[]);
   console.log(lang,'PASS unstarred library album, artist click, cancel, edition change, exit without a placeholder, re-search, re-add, animation once and source switch');
   await p.close();
  }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
