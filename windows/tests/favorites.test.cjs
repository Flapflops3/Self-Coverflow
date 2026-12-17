// Exercise the actual pointer sequence with a stub host; never modifies a test account.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 try{
 const page=await browser.newPage({viewport:{width:550,height:306}});
 const errors=[];
 page.on('pageerror',e=>{errors.push(e.message);console.error(e.message)});
 await page.route('https://**/*',r=>r.abort());
 await page.addInitScript(()=>{
   window.chrome=window.chrome||{};const w=window.chrome.webview=new EventTarget();
   window.sent=[];w.postMessage=s=>sent.push(s);
   window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));
   localStorage.clear();localStorage.setItem('driveSoundEnabled','false');localStorage.setItem('scope','all');
 });
 await page.goto('file:///'+path.resolve('dist/build-windows/English/app/index.html').replaceAll('\\','/'));
 const run=f=>page.evaluate(f),key=k=>page.keyboard.press(k);
 const enter=async q=>{await run(()=>showSearch());await page.locator('#albumQuery').fill(q)};
 await run(()=>{
   emit({type:'source',source:'apple',onlineSearch:true});
   emit({type:'library',albums:[{id:'AA1',storeId:'123',favorite:true,title:'Record',artist:'Singer',tracks:[{title:'Solo'}]},
     {id:'AA2',storeId:'124',favorite:false,title:'Elsewhere',artist:'Other',tracks:[]}]});
 });
 const count=()=>run(()=>sent.filter(x=>x.startsWith('albumSave:')).length);
 const badges=()=>page.locator('#covers .saved-album').count();
 const corner=async selector=>page.locator(selector).first().evaluate(e=>{
   const css=getComputedStyle(e,'::after');
   const inset=v=>parseFloat(v)>0&&parseFloat(v)<14;
   return css.clipPath==='none'&&css.borderRadius==='50%'&&css.width===css.height&&
     parseFloat(css.width)>=7&&parseFloat(css.width)<=12&&inset(css.top)&&inset(css.right)&&
     css.backgroundColor==='rgb(48, 199, 106)'&&css.pointerEvents==='none';
 });
 assert.equal(await badges(),0);
 await enter('Record');await page.waitForTimeout(700);
 assert.equal(await page.locator('#albumMatches .saved-album').count(),1);
 assert.ok(await corner('#albumMatches .saved-album'));
 await key('Enter');await page.waitForTimeout(335);
 assert.equal(await run(()=>sent.some(x=>x.includes(':find:'))),false);
 assert.equal(await badges(),2); // Both albums are in the library, only one is starred.
 assert.ok(await corner('#covers .saved-album'));
 const card=page.locator('#covers [data-id="AA1"]');
 const move=async()=>{const b=await card.boundingBox();await page.mouse.move(b.x+b.width/2,b.y+b.height/2)};
 const down=async()=>{await move();await page.mouse.down({button:'right'})};
 const up=()=>page.mouse.up({button:'right'});
 const base=await card.boundingBox();
 await down();await page.waitForTimeout(950);
 assert.ok(await run(()=>saveHold?.before));
 const factor=(await card.boundingBox()).width/base.width;
 console.log('scale after 950ms',factor);
 assert.ok(factor>1 && factor<=1.016);
 await up();await page.waitForTimeout(610);assert.equal(await count(),0);
 await down();await page.mouse.move(15,15);await page.waitForTimeout(50);
 assert.equal(await run(()=>!!saveHold),false);await up();
 await down();await page.waitForTimeout(1550);await up();
 assert.equal(await count(),0);
 assert.equal(await run(()=>document.activeElement.id),'removalCancel');
 await key('Escape');assert.equal(await count(),0);
 assert.ok(await run(()=>searchView && !removal));
 await down();await page.waitForTimeout(1550);await up();
 await page.locator('#removalConfirm').click();
 assert.equal(await count(),1);assert.equal(await badges(),2);
 assert.ok(await run(()=>sent.some(v=>v.endsWith(':removeConfirmed:AA1'))));
 await down();await up();
 assert.ok(await run(()=>$('status').textContent===ui.save.busy));
 assert.equal(await count(),1);
 // The native Apple Music library can take longer than a transient notice to sync.
 await page.waitForTimeout(3300);
 assert.ok(await run(()=>{status();return $('status').textContent===ui.save.checking}));
 assert.equal(await count(),1);assert.equal(await badges(),2);
 await run(()=>{
   window.beforeRemove=all[0];
   emit({type:'library',albums:all.slice(1)});
   emit({type:'albumSaved',provider:'apple',serial:savePending.serial,saved:false});
 });
 assert.ok(await run(()=>$('status').textContent===ui.save.fromLibrary+' · '+beforeRemove.title));
 assert.equal(await badges(),1);
 assert.deepEqual(await run(()=>[visible[index].id,...visible.map(a=>a.id)]),['AA2','AA2']);
 await page.locator('#covers .cover.dissolving').waitFor({state:'detached',timeout:2500});
 assert.equal(await page.locator('#covers .cover').count(),1);
 await enter('Record');await key('Enter');
 await run(()=>emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[],albums:[
   {...beforeRemove,id:'am-123',market:'hk'}, {...all[0],id:'am-124',market:'hk'}]}));
 await page.waitForTimeout(320);await page.locator('#covers [data-id="am-123"]').hover();
 await page.mouse.down({button:'right'});await page.waitForTimeout(1560);await up();
 assert.equal(await count(),2);assert.equal(await badges(),1);
 assert.ok(await run(()=>sent.some(v=>v.endsWith(':add:am-123'))));
 await run(()=>{
   emit({type:'library',albums:[{...beforeRemove,favorite:false},...all]});
   emit({type:'albumSaved',provider:'apple',serial:savePending.serial,saved:true});
 });
 assert.equal(await badges(),2);await key('Escape');assert.equal(await badges(),0);
 const lookups=await run(()=>sent.filter(x=>x.includes(':find:')).length);
 await enter('Solo');await key('Enter');
 assert.equal(await run(()=>sent.filter(x=>x.includes(':find:')).length),lookups);
 await key('Escape');await enter('Nothing here');await page.waitForTimeout(750);
 assert.equal(await run(()=>preview),null);await key('Enter');
 assert.ok(await run(()=>!!submitted?.serial));
 await run(()=>emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[],albums:[{id:'am-222',storeId:'222',title:'Nothing here',artist:'Singer',year:'2026',market:'hk',tracks:[]}]}));
 assert.equal(await page.locator('.catalog-only').count(),1);
 await page.waitForFunction(()=>sent.some(s=>s.startsWith('lookup:apple:art:')&&s.endsWith(':am-222')));
 await run(()=>emit({type:'lookupArt',provider:'apple',serial:searchView.serial-1,covers:[{id:'am-222',url:'https://is1-ssl.mzstatic.com/stale.jpg'}]}));
 assert.equal(await page.locator('#covers .catalog-only img').count(),0);
 await run(()=>emit({type:'lookupArt',provider:'apple',serial:searchView.serial,covers:[{id:'am-222',url:'data:image/svg+xml,%3Csvg xmlns="http://www.w3.org/2000/svg" width="600" height="600"/%3E'}]}));
 await page.waitForSelector('#covers .catalog-only img.web-art-ready',{timeout:3000});
 assert.equal(await run(()=>document.querySelector('#covers .catalog-only img').naturalWidth),600);
 assert.equal(await badges(),0);await key('Escape');
 await enter('Abbey Road');await key('Enter');
 await run(()=>emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[{name:'Abbey Road',key:'11'}],albums:[
   {id:'am-1474815798',storeId:'1474815798',title:'Abbey Road (2019 Mix)',artist:'The Beatles',market:'hk',clientMatch:true,tracks:[]}]}));
 assert.equal(await run(()=>visible[index].title),'Abbey Road (2019 Mix)');
 await enter('2019 Mix');
 assert.ok((await page.locator('#albumMatches').innerText()).includes('Abbey Road'));
 await page.locator('#searchToggle').click();
 assert.equal(await page.locator('#searchPanel').isVisible(),false);
 assert.equal(await page.locator('#albumMatches [role=option]').count(),0);
 await enter('Remastered');await key('Enter');
 await run(()=>emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[],albums:[
   {id:'am-23456',storeId:'23456',title:'Other',artist:'A',market:'hk',tracks:[]},
   {id:'am-1441164426',storeId:'1441164426',title:'Abbey Road (Remastered)',artist:'The Beatles',market:'hk',clientMatch:true,tracks:[]}]}));
 await page.waitForTimeout(350);
 await run(()=>select(1));await page.waitForTimeout(700);
 await run(()=>emit({type:'library',albums:[...all,{id:'LOCAL3',storeId:'0',title:'Abbey Road (Remastered)',artist:'The Beatles',favorite:true,tracks:[{title:'Come Together'}]}]}));
 assert.equal(await run(()=>visible[index].id),'LOCAL3');
 assert.equal(await badges(),1);
 assert.ok(await corner('#covers [data-id="LOCAL3"]'));
 await run(()=>{$('transport').click();endPending()});
 assert.ok(await run(()=>sent.some(s=>/^open:\d+:LOCAL3$/.test(s))));
 await run(()=>openSelected());assert.equal(await run(()=>pendingPlay.id),'LOCAL3');await run(()=>endPending());
 await enter('Come Together');
 assert.equal(await page.locator('#albumMatches .saved-album').count(),1);
 await run(()=>window.dispatchEvent(new Event('blur')));
 assert.equal(await page.locator('#searchPanel').isVisible(),false);
 await key('Escape');
 await enter('Client only');await key('Enter');
 const old=await run(()=>submitted.serial);
 await page.locator('#albumQuery').fill('Native album');
 assert.ok(await run(()=>sent.some(x=>x.startsWith('lookup:apple:abort:'))));
 await page.evaluate(serial=>emit({type:'lookup',provider:'apple',kind:'find',serial,artists:[],albums:[
   {id:'am-333',storeId:'333',title:'Stale',artist:'Singer',tracks:[]}]}),old);
 assert.equal(await run(()=>searchView),null);
 await key('Enter');
 await run(()=>emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[],albums:[
   {id:'am-client-ABC',storeId:'',title:'Native album',artist:'Singer',market:'cn',temporary:true,clientMatch:true,tracks:[]}]}));
 assert.equal(await run(()=>visible[index].title),'Native album');
 assert.equal(await badges(),0);await key('Escape');
 await enter('The lyric');await key('Enter');
 await run(()=>emit({type:'lookup',provider:'apple',kind:'find',serial:submitted.serial,artists:[],albums:[
   {id:'am-444',storeId:'444',title:'The record',artist:'Artist',market:'hk',
     tracks:[{id:'11',title:'Song',artist:'Artist',snippet:'The lyric'}]}]}));
 assert.ok((await page.locator('#artist').innerText()).includes('The lyric'));
 await key('Escape');
 await run(()=>{emit({type:'source',source:'qqweb',onlineSearch:true});emit({type:'cloudLists',signedIn:true,provider:'qqweb',lists:[{album:true,id:'abcde'}]})});
 await enter('Alpha');await key('Enter');
 await run(()=>emit({type:'lookup',provider:source,kind:'find',serial:submitted.serial,artists:[],albums:[{id:'qq-abcde',title:'Album',artist:'Other',tracks:[{id:'x',title:'Alpha'}]}]}));
 assert.equal(await badges(),1);await key('Escape');assert.equal(await badges(),0);
 // A NetEase artist search produces unfetched discs. Keep a confirmed album
 // marked through the playlists-only page and the subsequent albums page.
 await run(()=>{
   localStorage.setItem('netease.useSite','1');
   emit({type:'source',source:'netease',onlineSearch:true});
   emit({type:'cloudLists',provider:'netease',signedIn:true,lists:[]});
 });
 await enter('Studio Band');await key('Enter');
 await run(()=>{
   emit({type:'lookup',provider:'netease',kind:'find',serial:submitted.serial,artists:[{key:'101',name:'Studio Band'}],albums:[]});
   emit({type:'lookup',provider:'netease',kind:'discs',serial:submitted.serial,albums:[
     {id:'ne-491',discKey:'491',title:'Studio'}, {id:'ne-492',discKey:'492',title:'Live'}
   ]});
 });
 await page.waitForTimeout(550);
 const firstDisc=page.locator('#covers [data-id="ne-491"]');
 await firstDisc.hover();await page.mouse.down({button:'right'});await page.waitForTimeout(1630);await page.mouse.up({button:'right'});
 assert.equal(await run(()=>sent.findLast(m=>m.startsWith('albumSave:'))),'albumSave:netease:'+await run(()=>savePending.serial)+':add:ne-491');
 assert.equal(await badges(),0);
 await run(()=>{window.cornerEvents=[];covers.addEventListener('animationstart',e=>{
   if(e.animationName.startsWith('corner-'))cornerEvents.push([e.animationName,e.pseudoElement,e.target.dataset.id]);
 })});
 await run(()=>emit({type:'albumSaved',provider:'netease',serial:savePending.serial,saved:true}));
 assert.equal(await badges(),1);
 await run(()=>emit({type:'cloudLists',provider:'netease',signedIn:true,more:true,lists:[]}));
 assert.equal(await badges(),1);
 await run(()=>emit({type:'cloudLists',provider:'netease',signedIn:true,lists:[{id:'491',name:'Studio',album:true}]}));
 assert.equal(await badges(),1);assert.ok(await corner('#covers [data-id="ne-491"]'));
 await page.waitForTimeout(350);
 assert.deepEqual(await run(()=>cornerEvents),[['corner-in','::after','ne-491']]);
 assert.equal(await page.locator('.badge-in').count(),0);
 await key('Escape');assert.equal(await badges(),0);
 // Direct players use a stub host. No call goes to a real account.
 for(const [provider,id] of [['netease','ne-221'],['qqweb','qq-abcde'],['kgweb','kg-971783']]){
   await page.evaluate(([provider,id])=>{
     localStorage.setItem(provider+'.useSite','1');
     emit({type:'source',source:provider,onlineSearch:true});
     emit({type:'cloudLists',provider,signedIn:true,lists:[]});
     emit({type:'library',albums:[{id,title:'Studio version',artist:'A',tracks:[]}]});
   },[provider,id]);
   await enter('Studio version');await key('Enter');await page.waitForTimeout(350);
   assert.equal(await badges(),0);
   for(const saved of [true,false]){
     const target=page.locator('#covers [data-id="'+id+'"]');
     await target.hover();await page.mouse.down({button:'right'});await page.waitForTimeout(1560);await page.mouse.up({button:'right'});
     const cmd=await run(()=>sent.findLast(x=>x.startsWith('albumSave:')));
     assert.equal(cmd,'albumSave:'+provider+':'+await run(()=>savePending?.serial)+':'+(saved?'add':'remove')+':'+id);
     assert.equal(await badges(),saved?0:1);
     await page.evaluate(saved=>emit({type:'albumSaved',provider:source,serial:savePending.serial,saved}),saved);
     assert.equal(await badges(),saved?1:0);
     assert.equal(await page.locator('#cloudLists optgroup option').count(),saved?1:0);
     await page.waitForTimeout(220);
     if(provider==='netease'){
       assert.deepEqual(await run(()=>cornerEvents.at(-1)),[saved?'corner-in':'corner-out','::after',id]);
       if(!saved)assert.equal(await page.locator('.badge-out').count(),0);
     }
   }
   await key('Escape');assert.equal(await badges(),0);
 }
 assert.deepEqual(errors,[]);
 console.log('PASS local-first, artist/search-only checks, no early requests, hold, cancel, verified add and remove, source isolation');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
