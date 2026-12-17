// Exercise the WebView end of a lost taskbar slot without moving the user's mouse.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 try{
  for(const [mode,width,scale,motion] of [['classic',472,1,'no-preference'],['half',860,1.25,'reduce'],['wide',1440,1.5,'no-preference'],['mini',472,1.5,'no-preference']]){
   const p=await browser.newPage({viewport:{width,height:306},deviceScaleFactor:scale,reducedMotion:motion});
   const errors=[];p.on('pageerror',e=>errors.push(e.message));
   await p.route('https://**/*',r=>r.abort());
   await p.addInitScript(()=>{
    window.chrome=window.chrome||{};const w=window.chrome.webview=new EventTarget();
    window.sent=[];w.postMessage=x=>sent.push(x);
    window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));
    localStorage.setItem('scope','all');localStorage.setItem('driveSoundEnabled','false');
   });
   await p.goto('file:///'+path.resolve(process.argv[2]||'dist/build-windows/English/app','index.html').replaceAll('\\','/'));
   await p.evaluate(m=>{
    emit({type:'source',source:m==='wide'?'spotify':'apple',onlineSearch:true});
    emit({type:'library',albums:[{id:'abc',artist:'Studio',title:'Record',tracks:[]}]});
    emit({type:'size',mode:m==='mini'?'classic':m});
    if(m==='mini'){emit({type:'dock',bottom:true});emit({type:'foldShelf'});}
    window.geometry=()=>{
     const main=document.querySelector('main'),r=main.getBoundingClientRect();
     return [document.body.dataset.mode,main.classList.contains('mini'),r.left,r.top,r.width,r.height,main.style.transform,main.style.transformOrigin];
    };
   },mode);
   await p.waitForFunction(()=>!compactShelf.transitioning);
   const before=await p.evaluate(()=>geometry());
   assert.equal(before[1],mode==='mini');
   await p.evaluate(()=>$('toBottom').click());
   assert.ok(await p.evaluate(()=>sent.includes('bottom:enter:native')));
   await p.evaluate(carry=>{
    window.slotData={type:'bottomSlot',entering:true,attached:true,native:true,x:208,y:264,side:36,left:64,top:8,width:318,height:231,carry,pillX:112,pillY:202,pillWidth:244,pillHeight:48};
    emit(slotData);
   },mode==='classic');
   await p.waitForFunction(()=>$('bottomDock').dataset.settled==='true',null,{timeout:3000});
   assert.ok(await p.evaluate(()=>bottomShelf.active && document.querySelector('main').inert));
   // A repeated entry notification cannot overwrite the original transform.
   await p.evaluate(()=>emit(slotData));
   if(mode==='classic'){
    await p.evaluate(()=>emit({type:'miniLyrics',lines:['One','Two'],first:0,key:'song1'}));
    await p.keyboard.press('Escape');
    await p.waitForFunction(()=>$('bottomCover').getAttribute('aria-expanded')==='false');
    await p.evaluate(()=>{
     emit({type:'miniLyrics',lines:['Three','Four'],first:1,key:'song2'});
     emit({type:'bottomActivate',toggle:true});
    });
    assert.deepEqual(await p.evaluate(()=>[$('bottomLines').querySelector('.current')?.textContent,sent.filter(s=>s==='miniLyrics:on').length]),['Four',1]);
   }
   if(mode==='half'){
    await p.evaluate(()=>startPlay(visible[index]));
    assert.ok(await p.evaluate(()=>$('bottomCover').classList.contains('loading')));
    await p.evaluate(()=>endPending());
    assert.equal(await p.evaluate(()=>$('bottomCover').classList.contains('loading')),false);
   }
   if(mode==='wide'){
    await p.evaluate(()=>{
     emit({type:'media',state:{title:'Song A',lyrics:'A'}});
     emit({type:'bottomActivate'});
     emit({type:'media',state:{title:'Song B',lyrics:'B'}});
    });
    assert.equal(await p.evaluate(()=>$('bottomLines').textContent),'B');
   }
   await p.evaluate(()=>{emit({type:'bottomExit'});emit({type:'bottomExit'});});
   await p.waitForFunction(()=>sent.includes('bottom:leave'),null,{timeout:3000});
   await p.evaluate(()=>emit({type:'bottomClosed'}));
   await p.evaluate(()=>emit({...slotData,entering:false}));
   assert.deepEqual(await p.evaluate(()=>geometry()),before);
   assert.deepEqual(await p.evaluate(()=>[bottomShelf.active,document.querySelector('main').inert,$('bottomDock').hidden,sent.filter(s=>s==='bottom:leave').length,albumHolds.size]),[false,false,true,1,0]);
   assert.deepEqual(errors,[]);console.log('PASS restore',mode,scale,motion);await p.close();
  }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
