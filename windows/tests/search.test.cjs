// Run after windows/build.ps1 with Node + Playwright. All media and network access is stubbed.
const {chromium}=require('playwright'), assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true,args:['--mute-audio']});
 try{
 for(const lang of ['en','zh']){
 const page=await browser.newPage({viewport:{width:544,height:306}});
 const errs=[];
 page.on('pageerror',e=>{console.log(e.message);errs.push(e.message)});
 await page.route('**/*',r=>r.request().url().startsWith('file:')?r.continue():r.abort());
 await page.addInitScript(()=>{
   window.sent=[];const host=new EventTarget();window.chrome=window.chrome||{};window.chrome.webview=host;
   host.postMessage=s=>sent.push(s);
   window.emit=data=>host.dispatchEvent(new MessageEvent('message',{data}));
   localStorage.clear();localStorage.setItem('driveSoundEnabled','false');
 });
 await page.goto('file:///'+path.resolve('dist/build-windows',lang==='en'?'English':'','app/index.html').replaceAll('\\','/'));
 const run=fn=>page.evaluate(fn);
 const key=k=>page.keyboard.press(k);
 const type=async q=>{await run(()=>showSearch());await page.locator('#albumQuery').fill(q)};
 const shelf=()=>run(()=>[visible.map(x=>x.id),visible[index]?.id]);
 await run(()=>{
  emit({type:'source',source:'apple'});
  emit({type:'library',albums:['Here','Imagine','Mind Games','Other'].map((title,i)=>({id:'x'+i,title,artist:i===1||i===2?'John Lennon':'Someone',favorite:i===0||i===1,tracks:[{title:'A track '+i}]}))});
 });
 const before=await shelf();
 await type('John Lennon');assert.deepEqual(await shelf(),before);
 await page.locator('#albumMatches [role=option] small').first().click();
 assert.equal(await run(()=>query.disabled && $('searchPanel').hidden),true);
 assert.deepEqual(await shelf(),[['x1','x2'],'x1']);
 await run(()=>{emit({type:'media',state:{title:'Song',albumId:'x0',available:true}});emit({type:'idle',sequence:browseSequence})});
 assert.deepEqual(await shelf(),[['x1','x2'],'x1']);
 await key('Escape');assert.deepEqual(await shelf(),before);
 await type('Imagine');await page.locator('#albumMatches [role=option]').first().click();
 assert.deepEqual(await shelf(),before);
 await key('Enter');assert.equal((await shelf())[1],'x1');
 assert.equal(await run(()=>$('album').textContent),'Imagine');
 await type('');await key('Enter');assert.deepEqual(await shelf(),before);
 assert.equal(await run(()=>$('album').textContent),'Here');
 await type('Impossible');await key('Enter');assert.deepEqual(await shelf(),before);
 await key('Escape');
 await run(()=>{
  emit({type:'source',source:'netease',onlineSearch:true});
  emit({type:'library',albums:[{id:'ne-1',artist:'Studio Band',title:'Studio Band',tracks:[]}]});
 });
 const clickArtist=async()=>{
  await type('Studio B');
  await page.locator('#albumMatches [role=option]').nth(await run(()=>results.findIndex(r=>r.singer))).locator('strong').click();
 };
 await clickArtist();
 assert.ok(await run(()=>query.disabled && submitted.resolving && sent.some(s=>s.endsWith(':Studio%20Band'))));
 await run(()=>emit({type:'lookup',kind:'find',provider:source,serial:submitted.serial,artists:[{key:'99',name:'Other'},{key:'42',name:'Studio Band'}],albums:[]}));
 assert.ok(await run(()=>sent.at(-1).endsWith(':42')));
 await run(()=>emit({type:'lookup',kind:'discs',provider:source,serial:submitted.serial,albums:[{id:'ne-88',discKey:'88',title:'Disc'}]}));
 assert.deepEqual(await shelf(),[['ne-88'],'ne-88']);
 await key('Escape');await clickArtist();
 await run(()=>emit({type:'lookup',kind:'find',provider:source,serial:submitted.serial,error:true}));
 assert.equal(await run(()=>searchView?.q),'Studio Band');
 await key('Escape');await clickArtist();
 await run(()=>window.staleArtist=submitted.serial);await key('Escape');
 await run(()=>emit({type:'lookup',kind:'find',provider:source,serial:staleArtist,artists:[{key:'71',name:'Studio Band'}]}));
 assert.equal(await run(()=>submitted || searchView),null);
 assert.equal(await run(()=>sent.some(s=>s.startsWith('open:') || s.includes(':stream:'))),false);
 await run(()=>emit({type:'source',source:'netease'}));
 await type('周杰伦');
 await run(()=>query.dispatchEvent(new KeyboardEvent('keydown',{bubbles:true,key:'Enter',isComposing:true})));
 assert.equal(await run(()=>submitted),null);
 await key('Enter');
 // Idle and position updates can follow a command in the same frame.
 const lastLookup=()=>run(()=>sent.findLast(x=>x.startsWith('lookup:'))?.split(':')[2]);
 assert.equal(await lastLookup(),'find');
 await run(()=>{
   window.old=preview.serial;
   emit({type:'lookup',kind:'find',provider:source,serial:old,artists:[{key:'6452',name:'周杰伦'}],albums:[]});
 });
 assert.equal(await lastLookup(),'discs');
 await run(()=>emit({type:'lookup',kind:'discs',provider:source,serial:submitted.serial,albums:[{id:'ne-31',discKey:'31',title:'Record'}]}));
 assert.deepEqual(await shelf(),[['ne-31'],'ne-31']);
 assert.equal(await run(()=>sent.some(s=>s.includes(':stream:'))),false);
 await run(()=>openSelected());
 assert.equal(await lastLookup(),'tracks');
 await run(()=>emit({type:'lookup',kind:'tracks',provider:source,serial:discPending.serial,albums:[{id:'ne-31',tracks:[{id:'155',title:'Song'}]}]}));
 assert.ok(await run(()=>sent.at(-1).endsWith(':155')));
 await run(()=>emit({type:'netStream',serial:Number(sent.at(-1).split(':')[2]),error:true}));
 await type('换一首');await key('Enter');await key('Escape');
 await run(()=>emit({type:'lookup',kind:'find',provider:source,serial:old,albums:[{id:'late'}]}));
 assert.deepEqual((await shelf())[0],[]);
 await run(()=>emit({type:'source',source:'qqweb'}));
 await type('窗外的麻雀');await page.waitForTimeout(360);assert.equal(await run(()=>preview),null);await key('Enter');
 await run(()=>emit({type:'lookup',kind:'find',provider:source,serial:preview.serial,albums:[{id:'qq-1',title:'七里香',tracks:[{id:'10',title:'A'},{id:'11',title:'七里香',snippet:'窗外的麻雀'}]}]}));
 assert.ok((await page.locator('#artist').innerText()).includes('窗外的麻雀'));
 assert.equal(await run(()=>visible[0].hitIndex),1);
 await type('Same name');
 await page.waitForTimeout(350);assert.equal(await run(()=>preview),null);await key('Enter');
 await run(()=>emit({type:'lookup',kind:'find',provider:source,serial:preview.serial,artists:[{key:'abcde',name:'Same name'}],albums:[{id:'qq-2',artist:'Other',title:'Record',tracks:[{id:'12',title:'Same name'}]}]}));
 assert.equal(await run(()=>visible[0].id),'qq-2');
 assert.deepEqual((await shelf())[0],['qq-2']);
 await page.waitForTimeout(320);
 assert.equal(await run(()=>document.querySelectorAll('.outgoing-covers').length),0);
 await page.emulateMedia({reducedMotion:'reduce'});await key('Escape');
 assert.deepEqual((await shelf())[0],[]);
 assert.equal(await run(()=>document.querySelectorAll('.outgoing-covers').length),0);
 assert.deepEqual(errs,[]);await page.close();
 console.log(lang,'PASS: local and remote search, IME, preview, commit, album hydration, lyrics, restore, stale results, reduced motion');
 }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
