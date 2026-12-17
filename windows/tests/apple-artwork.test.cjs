// Exercise the staged renderer with a fake library, fake art.local and no network.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
const {pathToFileURL}=require('node:url');
const svg=n=>'<svg xmlns="http://www.w3.org/2000/svg" width="'+n+'" height="'+n+'"><rect width="100%" height="100%"/></svg>';
const image=n=>'data:image/svg+xml,'+encodeURIComponent(svg(n));
const row=(id,storeId,cover)=>({id,storeId,cover,title:'Album '+id,artist:'Test Artist',favorite:false,tracks:[]});
const original='ABCDEF0123456789',changed='ABCDEF0123456790',store='66884422';

async function test(browser,lang){
 const p=await browser.newPage({viewport:{width:550,height:306},reducedMotion:'reduce'});
 const errors=[];
 p.on('pageerror',e=>errors.push(e.message));
 p.setDefaultTimeout(5000);
 await p.route(/^https?:/,r=>r.request().url()==='https://art.local/good.jpg'?
   r.fulfill({contentType:'image/svg+xml',headers:{'Access-Control-Allow-Origin':'*'},body:svg(301)}):r.abort());
 await p.addInitScript(()=>{
   window.chrome=window.chrome||{};
   const w=window.chrome.webview=new EventTarget();
   window.sent=[];w.postMessage=x=>sent.push(x);
   window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));
   window.requests=()=>sent.filter(s=>s.startsWith('lookup:apple:libraryArt:')).map(s=>{
     const [, , ,serial,ids]=s.split(':');
     return {serial:Number(serial),ids:decodeURIComponent(ids).split(',').filter(Boolean)};
   });
   localStorage.setItem('driveSoundEnabled','false');localStorage.setItem('scope','all');
 });
 await p.goto(pathToFileURL(path.resolve('dist/build-windows',lang==='zh'?'':'English','app/index.html')).href);
 const emit=x=>p.evaluate(data=>emit(data),x);
 const library=(...albums)=>emit({type:'library',albums});
 const source=name=>emit({type:'source',source:name,onlineSearch:true});
 const loaded=(id,n)=>p.waitForFunction(([id,n])=>nodes.get(id)?.querySelector('img')?.naturalWidth===n,[id,n]);
 const request=async id=>{
   await p.waitForFunction(id=>requests().some(r=>r.ids.includes(id)),id);
   const result=await p.evaluate(id=>requests().find(r=>r.ids.includes(id)),id);
   assert.ok(Number.isInteger(result.serial));
   return result.serial;
 };
 const reply=(serial,storeId,n)=>emit({type:'libraryArt',provider:'apple',serial,covers:[{storeId,url:image(n)}]});

 await source('apple');
 await library(row(original,store),row('B1','0'),row('B2'),row('B3','88112233','good.jpg'));
 const serial=await request(store);
 await loaded('B3',301);
 assert.deepEqual(await p.evaluate(()=>requests().flatMap(r=>r.ids)),[store]);
 await reply(serial,store,402);
 await loaded(original,402);
 assert.deepEqual(await p.evaluate(()=>[!!searchView,all.length,all[0].favorite,!!covers.querySelector('.saved-album')]),[false,4,false,false]);

 // An artwork file name can arrive before its contents. Keep the known web cover.
 await library(row(changed,store));
 await loaded(changed,402);
 await library(row(changed,store,'broken.jpg'));
 await loaded(changed,402);
 await library(row(changed,store,'good.jpg'));
 await loaded(changed,301);
 // A failed local read with no warm cover must also fetch artwork.
 const missing='77448822';
 await library(row(changed,missing,'lost.jpg'));
 const stale=await request(missing);
 await library(row(changed,'11992233'));
 await reply(stale,missing,403);
 const next=await request('11992233');
 assert.equal(await p.locator('#covers img').count(),0,'local ID reuse must not transfer artwork');
 await source('spotify');
 await library(row(changed,'11992233'));
 await reply(next,'11992233',404);
 assert.equal(await p.locator('#covers img').count(),0,'late Apple reply leaked into another player');

 // Escape before the newly added record appears in the next library refresh.
 await source('apple');
 await library(row('B3','88112233','good.jpg'));
 await p.evaluate(()=>{
   showSearch();query.value='After the Rain';query.dispatchEvent(new Event('input'));commitQuery();
   emit({type:'lookup',kind:'find',provider:'apple',serial:submitted.serial,artists:[],
     albums:[{id:'am-88996611',storeId:'88996611',title:query.value,artist:'Demo',market:'hk',tracks:[]}]});
 });
 await p.waitForFunction(()=>sent.some(s=>s.startsWith('lookup:apple:art:')&&s.endsWith(':am-88996611')));
 await emit({type:'lookupArt',provider:'apple',serial:await p.evaluate(()=>searchView.serial),covers:[{id:'am-88996611',url:image(405)}]});
 await loaded('am-88996611',405);
 await p.keyboard.press('Escape');
 await p.waitForFunction(()=>!searchView);
 await library({...row(original,'88996611'),title:'After the Rain',artist:'Demo'});
 await loaded(original,405);
 await p.waitForTimeout(350);
 assert.equal(await p.evaluate(()=>requests().some(r=>r.ids.includes('88996611'))),false,'catalog cache should avoid another fetch');
 assert.equal(await p.evaluate(()=>sent.some(s=>s.startsWith('albumSave:'))),false);
 assert.deepEqual(errors,[]);
 await p.close();
 console.log(lang,'PASS missing, broken and recovered local art, stable store IDs, stale replies, search artwork after Escape');
}
(async()=>{
 const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
 try{for(const lang of ['zh','en'])await test(browser,lang);}
 finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
