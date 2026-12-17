// Run against both staged shelves. Only fixture rows, synthetic artwork and
// in-page messages are used. The real player and its library are never opened.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const path=require('node:path');
const {pathToFileURL}=require('node:url');

async function test(browser,lang){
  const p=await browser.newPage({viewport:{width:550,height:306},reducedMotion:'no-preference'});
  const errors=[];
  p.on('pageerror',error=>errors.push(error.message));
  await p.route(/^https?:/,r=>r.abort());
  await p.addInitScript(()=>{
    window.chrome=window.chrome||{};
    const bridge=window.chrome.webview=new EventTarget();
    window.sent=[];
    bridge.postMessage=message=>sent.push(message);
    window.emit=data=>bridge.dispatchEvent(new MessageEvent('message',{data}));
    localStorage.setItem('driveSoundEnabled','false');
    localStorage.setItem('scope','all');
  });
  const edition=lang==='en'?'English':'';
  await p.goto(pathToFileURL(path.resolve('dist/build-windows',edition,'app/index.html')).href);
  await p.evaluate(()=>{
    const tile=document.createElement('canvas');
    tile.width=tile.height=180;
    const ctx=tile.getContext('2d');
    ctx.fillStyle='#e93018';ctx.fillRect(0,0,90,180);
    ctx.fillStyle='#174cdf';ctx.fillRect(90,0,90,180);
    const url=tile.toDataURL();
    window.dust=()=>[...document.querySelectorAll('canvas.sleeve-dust')];
    window.snapshot=albums=>emit({type:'library',albums});
    window.fixture=async(missing=false)=>{
      emit({type:'source',source:'apple',onlineSearch:true});
      snapshot(['A','B','C','D'].map((id,i)=>({
        id,title:'Album '+id,artist:'Test Artist',storeId:String(101+i),favorite:false,
        localArtwork:missing?'':url,tracks:[{title:'Song '+id}]
      })));
      await Promise.all([...covers.querySelectorAll('img')].map(img=>img.decode()));
    };
    window.ask=id=>askLibraryRemoval(all.find(a=>a.id===id),nodes.get(id));
    window.removeTestRow=id=>{
      ask(id);
      $('removalConfirm').click();
      const serial=savePending.serial;
      window.exitStarted=performance.now();
      snapshot(all.filter(a=>a.id!==id));
      emit({type:'albumSaved',provider:'apple',serial,saved:false});
    };
    window.frameTick=()=>new Promise(resolve=>requestAnimationFrame(resolve));
    window.waitForExit=async()=>{
      while(performance.now()-exitStarted<1050 && (dust().length || covers.querySelector('.cover:not([data-id])')))
        await frameTick();
      return [dust().length,covers.querySelectorAll('.cover:not([data-id])').length];
    };
  });
  await p.evaluate(()=>fixture());
  // Closing the dialog and a failed native action must both leave the card.
  assert.deepEqual(await p.evaluate(()=>{
    const id=visible[index].id;
    ask(id);$('removalCancel').click();
    const result=[dust().length,sent.filter(s=>s.startsWith('albumSave:')).length];
    ask(id);$('removalConfirm').click();
    result.push(dust().length);
    snapshot(all.map(a=>({...a})));
    emit({type:'albumSaved',provider:'apple',serial:savePending.serial,error:'libraryUnconfirmed'});
    return [...result,dust().length,nodes.has(id),visible.length];
  }),[0,0,0,0,true,4]);

  // Inspect the same frame that receives the authoritative library refresh.
  // Sample a real painted frame inside the page to avoid driver timing races.
  const result=await p.evaluate(async()=>{
    const album=visible[index],card=nodes.get(album.id);
    const box=card.getBoundingClientRect();
    removeTestRow(album.id);
    const canvas=dust()[0];
    if(!canvas)return {created:false};
    const count=dust().length;
    const hit=document.elementFromPoint(box.x+box.width/2,box.y+box.height/2);
    const noGhost=!nodes.has(album.id) && !card.contains(hit) && hit!==canvas &&
      (!card.isConnected || card.inert || card.disabled || getComputedStyle(card).pointerEvents==='none') &&
      getComputedStyle(canvas).pointerEvents==='none';
    snapshot(all.map(a=>({...a})));
    const once=dust().length===1 && dust()[0]===canvas;
    const sample=document.createElement('canvas');
    sample.width=sample.height=96;
    const context=sample.getContext('2d',{willReadFrequently:true});
    let colored=false;
    const start=performance.now();
    while(canvas.isConnected && performance.now()-start<650 && !colored){
      await frameTick();
      if(!canvas.width || !canvas.height || !canvas.getBoundingClientRect().width)continue;
      context.clearRect(0,0,96,96);
      context.drawImage(canvas,0,0,96,96);
      const pixels=context.getImageData(0,0,96,96).data;
      for(let i=0;i<pixels.length;i+=4){
        if(pixels[i+3]>8 && Math.abs(pixels[i]-pixels[i+2])>70){colored=true;break;}
      }
    }
    return {created:true,count,noGhost,once,colored,next:visible[index]?.id};
  });
  assert.deepEqual(result,{created:true,count:1,noGhost:true,once:true,colored:true,next:'B'});
  assert.deepEqual(await p.evaluate(()=>waitForExit()),[0,0]);
  assert.deepEqual(await p.evaluate(()=>{
    snapshot(all.map(a=>({...a})));
    return [dust().length,...visible.map(a=>a.id)];
  }),[0,'B','C','D']);

  for(const action of ['select','switch']){
    await p.evaluate(()=>fixture());
    assert.deepEqual(await p.evaluate(action=>{
      removeTestRow(visible[index].id);
      const count=dust().length;
      if(action==='select')select(index+1);
      else emit({type:'source',source:'spotify'});
      return [count,dust().length,covers.querySelectorAll('.cover:not([data-id])').length];
    },action),[1,0,0],action+' should interrupt a running exit');
  }
  await p.evaluate(()=>fixture(true));
  assert.deepEqual(await p.evaluate(async()=>{
    const broken=new Image();
    broken.src='data:image/png;base64,AQID';
    await broken.decode().catch(()=>{});
    nodes.get(visible[index].id).append(broken);
    removeTestRow(visible[index].id);
    return [visible.length,...await waitForExit()];
  }),[3,0,0]);
  await p.emulateMedia({reducedMotion:'reduce'});
  await p.evaluate(()=>fixture());
  assert.deepEqual(await p.evaluate(()=>{
    removeTestRow(visible[index].id);
    return [dust().length,visible.length,covers.querySelectorAll('.cover').length];
  }),[0,3,3]);
  assert.equal(await p.evaluate(()=>sent.some(s=>s.startsWith('open:'))),false);
  assert.deepEqual(errors,[]);
  await p.close();
  console.log(lang,'PASS confirmed cover particles, cancellation, failure, duplicate refresh, cleanup, interruption, missing art and reduced motion');
}

(async()=>{
  const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
  try{for(const lang of ['en','zh'])await test(browser,lang);}
  finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
