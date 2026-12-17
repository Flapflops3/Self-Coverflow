// Offline WebView protocol regression. No Apple Music commands leave this page.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 try{
  const p=await browser.newPage({viewport:{width:472,height:306},reducedMotion:'reduce'});
  const errors=[];
  p.on('pageerror',e=>errors.push(e.message));
  await p.route('https://**/*',r=>r.abort());
  await p.addInitScript(()=>{
   window.chrome=window.chrome||{};const w=window.chrome.webview=new EventTarget();
   window.sent=[];w.postMessage=x=>sent.push(x);
   window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));
   localStorage.setItem('scope','all');localStorage.setItem('driveSoundEnabled','false');
  });
  const lang=process.argv[2]||'en';
  await p.goto('file:///'+path.resolve('dist/build-windows',lang==='zh'?'':'English','app/index.html').replaceAll('\\','/'));
  const run=fn=>p.evaluate(fn);
  await run(()=>{
   emit({type:'source',source:'apple',onlineSearch:true,checkAppleProgress:true});
   emit({type:'library',albums:[{title:'Local',artist:'Example',id:'local-a',storeId:'11',tracks:[],favorite:false}]});
   showSearch();query.value='Example';query.dispatchEvent(new Event('input'));commitQuery();
   emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[{key:'12',name:'Example'}],albums:[]});
   window.discs=['First','Second','Third'].map((title,i)=>({title,artist:'Example',storeId:String(100+i),id:'am-'+(100+i),tracks:[],market:'hk'}));
   emit({type:'lookup',provider:'apple',kind:'discs',serial:submitted.serial,albums:discs});
  });
  const hold=async i=>{
   await p.evaluate(i=>select(i),i);await p.waitForTimeout(405);
   const card=p.locator('#covers [data-id="am-'+(100+i)+'"]');await card.hover();
   await p.mouse.down({button:'right'});await p.waitForTimeout(1620);await p.mouse.up({button:'right'});
  };
  await hold(0);await hold(1);
  assert.deepEqual(await run(()=>sent.filter(s=>s.startsWith('albumSave:'))),['albumSave:apple:1:add:am-100','albumSave:apple:2:add:am-101']);
  const marked=()=>run(()=>Array.from(document.querySelectorAll('#covers .saved-album'),e=>e.dataset.id).sort());
  assert.deepEqual(await marked(),[]);
  // Membership is authoritative even when the star flag stays false.
  await run(()=>{
   window.newRow={...discs[1],id:'B',favorite:false,tracks:[{title:'Intro'}]};
   emit({type:'library',albums:[newRow,{...discs[2],id:'unrelated',storeId:'777',favorite:false}]});
  });
  assert.deepEqual(await marked(),['B']);
  assert.equal(await run(()=>inAccount(visible[index])),true);
  await run(()=>emit({type:'albumSaved',serial:2,provider:'apple',saved:true}));
  assert.equal(await run(()=>$('status').textContent===ui.save.inLibrary),true);
  await run(()=>emit({type:'library',albums:[{...newRow}]}));
  assert.deepEqual(await marked(),['B']);
  const corner=await p.locator('#covers [data-id="B"]').evaluate(e=>{
   const css=getComputedStyle(e,'::after');
   return [css.backgroundColor,css.clipPath,css.borderRadius,css.width===css.height,
     parseFloat(css.top)>0&&parseFloat(css.right)>0,css.display!=='none'&&parseFloat(css.width)>0];
  });
  assert.deepEqual(corner,['rgb(48, 199, 106)','none','50%',true,true,true]);
  await run(()=>{
   emit({type:'library',albums:[{...discs[1],id:'B',favorite:true}]});
   emit({type:'albumSaved',serial:2,provider:'apple',saved:true});
  });
  assert.deepEqual(await run(()=>[visible[index].id,pendingSaves.size,...visible.map(inAccount)]),['B',1,false,true,false]);
  assert.equal(await run(()=>inAccount({...discs[1],storeId:'777',id:'am-777'})),false);
  await run(()=>{
   emit({type:'library',albums:[...all,{...discs[0],id:'A',favorite:false}]});
   emit({type:'albumSaved',serial:1,provider:'apple',saved:true});
   emit({type:'albumSaved',serial:2,provider:'apple',saved:false});
  });
  assert.deepEqual(await run(()=>[pendingSaves.size,savePending,...visible.map(inAccount)]),[0,null,true,true,false]);
  assert.equal(await run(()=>$('status').textContent.includes('First')),true);
  await run(()=>{
   startPlay(visible[index]);
   const state={albumId:'B',title:'Intro',album:'Second',artist:'Example',available:true,playing:true};
   emit({type:'media',state});emit({type:'playbackCheck',playing:true,id:'B'});
   emit({type:'albumProgress',serial:playSerial-1,id:'B'});
   emit({type:'albumProgress',serial:playSerial,id:'A'});
  });
  assert.ok(await run(()=>pendingPlay?.waitForProgress&&$('status').classList.contains('pending')));
  await run(()=>emit({type:'albumProgress',serial:playSerial,id:'B'}));
  assert.equal(await run(()=>!!pendingPlay),false);
  await run(()=>{
   startPlay(visible[index]);emit({type:'playFailed',serial:playSerial,message:'Progress unavailable'});
   emit({type:'media',state:{...media}});
  });
  assert.equal(await run(()=>$('status').textContent),'Progress unavailable');
  await hold(2);
  await run(()=>{
   const third={...discs[2],id:'C',storeId:'0',favorite:false};
   emit({type:'library',albums:[...all,third]});
   emit({type:'albumSaved',serial:3,provider:'apple',error:'unconfirmed'});
   emit({type:'library',albums:all.map(a=>({...a}))});
  });
  assert.deepEqual(await marked(),['A','B','C']);
  assert.equal(await run(()=>nodes.get('C').getAttribute('aria-description')),lang==='zh'?'已加入资料库':'Added to library');
  await run(()=>emit({type:'library',albums:all.filter(a=>a.id!=='C')}));
  assert.deepEqual(await marked(),['A','B']);
  await hold(2);
  await run(()=>{
   emit({type:'source',source:'spotify'});
   emit({type:'albumSaved',serial:4,provider:'apple',saved:true});
  });
  assert.deepEqual(await run(()=>[pendingSaves.size,appleByLocalId.size,appleByStore.size]),[0,0,0]);
  // With reduced motion the new selection and visible order are final
  // immediately. Only a matching library snapshot authorizes an exit.
  await run(()=>{
   emit({type:'source',source:'apple',onlineSearch:true});
   const catalog=[...discs,{...discs[2],title:'Fourth',id:'am-103',storeId:'103'}];
   emit({type:'library',albums:catalog.map((a,i)=>({...a,id:'ABCD'[i],favorite:false}))});
   const albums=linkedDiscs(catalog);
   showResults(albums,albums[1],'Example',++lookupSeq);
   window.removeRow=(id,confirm=true)=>{
    askLibraryRemoval(all.find(a=>a.id===id),nodes.get(id));
    $('removalConfirm').click();
    const serial=savePending.serial;
    if(confirm)emit({type:'library',albums:all.filter(a=>a.id!==id)});
    emit({type:'albumSaved',serial,provider:'apple',saved:false});
    emit({type:'library',albums:all.map(a=>({...a}))});
    return [visible[index]?.id,...visible.map(a=>a.id)];
   };
  });
  assert.deepEqual(await run(()=>removeRow('B',false)),['B','A','B','C','D']);
  assert.deepEqual(await run(()=>removeRow('B')),['C','A','C','D']);
  assert.deepEqual(await run(()=>removeRow('A')),['C','C','D']);
  assert.deepEqual(await run(()=>{select(1);return removeRow('D');}),['C','C']);
  assert.deepEqual(await marked(),['C']);
  assert.equal(await run(()=>covers.querySelectorAll('.cover').length),1);
  // Apple Music can keep the paused track after the last album disappears.
  // Neither the old local ID nor a subsequent unmatched media notification
  // should put a temporary Now Playing cover back on the shelf.
  assert.deepEqual(await run(()=>{
   const paused={albumId:'C',title:'Track',album:'Third',artist:'Example',available:true,paused:true,playing:false};
   emit({type:'media',state:paused});
   removeRow('C');
   const counts=[visible.length];
   for(const albumId of ['C',null]){
    emit({type:'media',state:{...paused,albumId}});
    emit({type:'library',albums:[]});
    counts.push(visible.length,covers.querySelectorAll('.cover').length);
   }
   return counts;
  }),[0,0,0,0,0]);
  assert.deepEqual(errors,[]);
  console.log('PASS concurrent album saves, remapping, late replies, playback progress, source change, failed and confirmed removals, neighbor selection');
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
