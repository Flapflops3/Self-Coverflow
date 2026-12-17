// Run against the two Windows builds. No native playback or account access.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
const {pathToFileURL}=require('node:url');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 const errors=[];
 try {
  async function page(local){
   const p=await browser.newPage({viewport:{width:472,height:306},reducedMotion:'reduce'});
   p.on('pageerror',e=>errors.push(e.message));
   await p.route(/^https?:/,r=>r.abort());
   await p.addInitScript(()=>{
    window.chrome=window.chrome||{};const w=window.chrome.webview=new EventTarget();
    window.sent=[];w.postMessage=x=>sent.push(x);
    window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));
    localStorage.setItem('scope','all');localStorage.setItem('driveSoundEnabled','false');
    window.searchFor=text=>{showSearch();query.value=text;query.dispatchEvent(new Event('input'));commitQuery();};
   });
   await p.clock.install();
   await p.goto(pathToFileURL(path.resolve('dist/build-windows'+(local?'-local':''),process.argv[2]==='zh'?'':'English','app/index.html')).href);
   return p;
  }
  const l=await page(true);
  const result=await l.evaluate(()=>{
   const song={albumArtist:'Band',album:'Disc: Two',artist:'Band',disc:1};
   window.files=[{...song,id:'T1',title:'Intro',number:1},{...song,id:'T2',title:'Solo',number:2}];
   emit({type:'fileLibrary',tracks:files});searchFor('Solo');
   emit({type:'fileState',generation:0,state:'playing'});
   const waiting=!!pendingPlay;
   emit({type:'fileState',generation:1,state:'playing'});
   return [sent.includes('filePlay:1:T2'),waiting,!!pendingPlay,media.trackId,$('next').disabled];
  });
  assert.deepEqual(result,[true,true,false,'T2',false],'file playback confirmation');
  assert.deepEqual(await l.evaluate(()=>{
   showSearch();query.value='Solo';query.dispatchEvent(new Event('input'));
   highlightResult(results.findIndex(r=>r.album?.tracks[r.trackIndex]?.id==='T2'),true);
   emit({type:'fileLibrary',tracks:[{...files[0],id:'T0',number:0,title:'Overture'},...files]});
   const ids=visible[index].tracks.map(t=>t.id);
   const selected=media.trackId;
   commitQuery();
   const command=sent.filter(v=>v.startsWith('filePlay:')).at(-1);
   emit({type:'fileState',generation:2,state:'playing'});
   emit({type:'fileLibrary',tracks:[]});
   return [ids,selected,command,visible.length,!!searchView,!!media.available];
  }),[['T0','T1','T2'],'T2','filePlay:2:T2',0,false,false],'rescan reconciles search and playing track');
  await l.evaluate(()=>{emit({type:'fileLibrary',tracks:files});startPlay(visible[index],0);});
  await l.clock.fastForward(46000);
  assert.deepEqual(await l.evaluate(()=>[!!pendingPlay,$('status').textContent.includes('Apple Music')]),[false,false]);
  await l.close();
  const p=await page(false);
  assert.deepEqual(await p.evaluate(()=>{
   emit({type:'source',source:'apple',onlineSearch:true,checkAppleProgress:true});
   const a={id:'local',title:'Album',artist:'Test',tracks:[{title:'Song'}]};
   emit({type:'library',albums:[a]});startPlay(a,0);
   const serial=pendingPlay.serial;
   emit({type:'media',state:{available:true,albumId:a.id,playing:true,title:'Song'}});
   emit({type:'albumProgress',serial:serial-1,id:a.id});
   const before=!!pendingPlay;
   emit({type:'albumProgress',serial,id:a.id});
   return [before,!!pendingPlay];
  }),[true,false],'Apple track waits for matching native confirmation');
  assert.deepEqual(await p.evaluate(()=>{
   openArtist({key:'77',name:'Test'},true);
   const serial=submitted.serial;
   showSearch();
   emit({type:'lookup',provider:'apple',kind:'discs',serial,albums:[{id:'am-77',title:'Late'}]});
   return [!!searchView,sent.some(v=>v.startsWith('lookup:apple:cancel:')),sent.some(v=>v.startsWith('lookup:apple:abort:'))];
  }),[false,false,true],'reopening search keeps committed catalog usable');
  assert.deepEqual(await p.evaluate(()=>{
   emit({type:'source',source:'netease',onlineSearch:true});
   const base={type:'cloudLists',provider:'netease',signedIn:true};
   emit({...base,lists:[{id:'1',album:true}]});
   emit({...base,more:true,lists:[]});const before=savedAlbums.has('ne-1');
   const album={id:'ne-2',title:'Test'};
   savePending={serial:91,album,desired:true,provider:'netease'};
   pendingSaves.set(91,savePending);
   emit({...base,accountChanged:true,lists:[{id:'3',album:true}]});
   emit({type:'albumSaved',serial:91,provider:'netease',saved:true});
   return [before,[...savedAlbums],!!savePending,pendingSaves.size];
  }),[true,['ne-3'],false,0],'late save from previous account');
  await p.evaluate(()=>{
   window.latePlay=false;
   requestDisc({id:'ne-5',discKey:'5'},()=>latePlay=true);
   window.discId=discPending.serial;
  });
  await p.clock.fastForward(31000);
  assert.deepEqual(await p.evaluate(()=>{
   emit({type:'lookup',provider:'netease',kind:'tracks',serial:discId,albums:[{id:'ne-5',tracks:[{id:'s'}]}]});
   return [!!discPending,latePlay];
  }),[false,false],'late disc reply cannot start playback');
  assert.deepEqual(await p.evaluate(()=>{
   emit({type:'source',source:'apple',onlineSearch:true});
   emit({type:'library',albums:['A','B','C'].map(id=>({id,title:id,artist:'Test',tracks:[]}))});
   cursor=.37;pointerId=99;direction='lyrics';dragOrigin=dragTarget=cursor;
   endDrag({type:'pointercancel',pointerId:99});
   return [cursor,index];
  }),[0,0],'cancelling a pull during a glide settles on a cover');
  assert.deepEqual(errors,[]);
  console.log('PASS file selections, rescan, timeouts, Apple progress, artist cancellation, account boundaries and late replies');
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
