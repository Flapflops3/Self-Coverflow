// Synthetic providers and media sessions. All external image requests fail locally.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
const {pathToFileURL}=require('node:url');
const image=n=>'data:image/svg+xml,'+encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" width="'+n+'" height="'+n+'"><rect width="100%" height="100%"/></svg>');
const record=(id,localArtwork='')=>({id,title:'Album '+id,artist:'Test Artist',tracks:[],localArtwork});
const providers=[
 ['netease','cloudmusic','ne-123','ne-234','ne-345','https://p1.music.126.net/gone.jpg'],
 ['qqweb','qq','qq-aaa123','qq-bbb123','qq-ccc123','https://y.gtimg.cn/gone.jpg'],
 ['kgweb','kugou','kg-321','kg-single-'+'a'.repeat(32),'kg-543','https://imge.kugou.com/gone.jpg']
];
async function test(browser,lang){
 const p=await browser.newPage({viewport:{width:472,height:306},reducedMotion:'reduce'});
 const errors=[];
 p.on('pageerror',e=>errors.push(e.message));
 p.setDefaultTimeout(5000);
 await p.route(/^https?:/,r=>r.abort());
 await p.addInitScript(()=>{
   window.chrome=window.chrome||{};
   const w=window.chrome.webview=new EventTarget();
   window.sent=[];w.postMessage=s=>sent.push(s);
   window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));
   window.requests=()=>sent.filter(s=>s.includes(':libraryArt:')).map(s=>{
     const [,provider,,serial,ids]=s.split(':');
     return {provider,serial:Number(serial),ids:decodeURIComponent(ids).split(',').filter(Boolean)};
   });
   localStorage.setItem('scope','all');localStorage.setItem('driveSoundEnabled','false');
 });
 const open=dir=>p.goto(pathToFileURL(path.resolve(dir,lang==='zh'?'':'English','app/index.html')).href);
 await open('dist/build-windows');
 const emit=x=>p.evaluate(data=>emit(data),x);
 const source=name=>emit({type:'source',source:name,onlineSearch:name!=='spotify' && name!=='files'});
 const library=(...albums)=>emit({type:'library',albums});
 const request=async(provider,id)=>{
   const match=await p.waitForFunction(([name,key])=>requests().findLast(x=>x.provider===name && x.ids.includes(key)),[provider,id]);
   const result=await match.jsonValue();await match.dispose();
   assert.ok(Number.isInteger(result.serial));
   return result;
 };
 const reply=({provider,serial},id,n)=>emit({type:'libraryArt',provider,serial,covers:[{id,url:image(n)}]});
 const loaded=(id,n)=>p.waitForFunction(([id,n])=>nodes.get(id)?.querySelector('img')?.naturalWidth===n,[id,n]);
 for(const [direct,desktop,first,second,third,broken] of providers){
   await source(direct);
   // A library refresh can lose a good URL without changing the album.
   await library(record(first,image(201)));
   await loaded(first,201);
   await library(record(first),record(second,broken));
   await loaded(first,201);
   const repair=await request(direct,second);
   assert.deepEqual(repair.ids,[second]);
   await reply({...repair,serial:repair.serial-1},second,299);
   assert.notEqual(await p.evaluate(id=>sleeveArt(all.find(a=>a.id===id)),second),image(299),'expired repair applied');
   await reply(repair,second,202);
   await loaded(second,202);
   await library(record(second));
   await loaded(second,202);
   await library(record(third));
   const stale=await request(direct,third);
   // A desktop search uses the same provider-specific album ID but a different source.
   await source(desktop);
   await p.evaluate(album=>{
     openArtist({key:'12345',name:album.artist},true);
     emit({type:'lookup',provider:source,kind:'discs',serial:submitted.serial,albums:[album]});
   },record(third));
   const current=await request(desktop,third);
   await reply(stale,third,203);
   assert.equal(await p.locator('#covers img').count(),0,'late response crossed player boundary');
   await reply(current,third,204);
   await loaded(third,204);
   assert.deepEqual(await p.evaluate(()=>[!!searchView,all.length,visible.length]),[true,0,1]);
   await p.evaluate(()=>leaveResults());
   await p.waitForFunction(()=>!searchView);
 }
 const prior=await p.evaluate(()=>requests().length);
 // No catalog IDs in Windows media sessions. The same album may lose its
 // thumbnail temporarily, and the next album must never inherit it.
 const media=(title,album,artwork)=>emit({type:'media',state:{available:true,paused:true,title,album,artist:'Example',albumArtist:'Example',artwork}});
 for(const name of ['cloudmusic','qq','kugou','spotify']){
   await source(name);
   await media('Song 1','First',image(303));
   await media('Song 2','First',null);
   assert.equal(await p.evaluate(()=>sleeveArt(currentAlbum())),image(303));
   if(name==='spotify'){
     await emit({type:'size',mode:'classic'});
     await emit({type:'dock',bottom:true});
     await emit({type:'foldShelf'});
     await p.waitForFunction(()=>!compactShelf.transitioning && document.querySelector('#miniSleeve img').naturalWidth===303);
     await p.evaluate(()=>$('toBottom').click());
     await emit({type:'bottomSlot',entering:true,attached:true,native:true,x:208,y:264,side:36,left:64,top:8,width:318,height:231,
       carry:false,pillX:112,pillY:202,pillWidth:244,pillHeight:48});
     await p.waitForFunction(()=>bottomShelf.active && document.querySelector('#bottomCover img').naturalWidth===303);
   }
   await media('Song 3','Second',null);
   assert.ok(!await p.evaluate(()=>sleeveArt(currentAlbum())),'previous cover leaked into another album');
   if(name==='spotify')assert.equal(await p.locator('#bottomCover img').getAttribute('src'),null);
 }
 assert.equal(await p.evaluate(()=>requests().length),prior);
 assert.equal(await p.evaluate(()=>sent.some(s=>s.startsWith('albumSave:')||s.startsWith('open:'))),false);
 await open('dist/build-windows-local');
 const file={albumArtist:'Band',artist:'Band',album:'First',disc:1};
 await emit({type:'fileLibrary',tracks:[
   {...file,id:'T1',title:'Intro',number:1},
   {...file,id:'T2',title:'Outro',number:2,art:image(404)},
   {...file,id:'T3',album:'Second',title:'No cover',number:1}
 ]});
 await loaded(JSON.stringify(['Band','First']),404);
 await p.waitForTimeout(300);
 assert.equal(await p.evaluate(()=>sent.some(s=>s.startsWith('lookup:')||s.startsWith('filePlay:'))),false);
 assert.deepEqual(errors,[]);
 await p.close();
 console.log(lang,'PASS direct and desktop artwork recovery, source isolation, offline files, media session, Mini and Bottom');
}
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 try{for(const lang of ['zh','en'])await test(browser,lang);}
 finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
