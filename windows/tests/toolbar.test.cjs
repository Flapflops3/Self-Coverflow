const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
const b=await chromium.launch({channel:'msedge',headless:true,args:['--mute-audio']});
try{
for(const lang of ['en','zh']){
const p=await b.newPage({viewport:{width:472,height:306},deviceScaleFactor:1.5});
await p.route('https://**/*',r=>r.abort());
await p.addInitScript(()=>{window.chrome=window.chrome||{};const w=window.chrome.webview=new EventTarget();w.postMessage=()=>{};window.emit=data=>w.dispatchEvent(new MessageEvent('message',{data}));});
await p.goto('file:///'+path.resolve(process.argv[2]||'dist/build-windows',lang==='en'?'English':'','app/index.html').replaceAll('\\','/'));
await p.evaluate(()=>{
 emit({type:'source',source:'apple',onlineSearch:true});
 emit({type:'library',albums:[{title:'Test',id:'abc',artist:'Studio',tracks:[]}]});
 emit({type:'runningPlayers',players:['apple','spotify','qq','cloudmusic']});
 mode='all'; updateList(false); showSearch();$('counter').textContent='23 / 465';
});
await p.waitForTimeout(350);
for(const width of [472,425,550,740,1280]){
 await p.setViewportSize({width,height:306});await p.waitForTimeout(240);
 const v=await p.evaluate(()=>{
 const ids=['filter','lookup','counter','playerControl','pin','toBottom','menu'];
 const sizes=ids.map(i=>$(i).getBoundingClientRect());
 const single=id=>{const r=new Range();r.selectNodeContents($(id));return r.getBoundingClientRect().height<26};
 return [single('filter'),single('counter'),sizes.every((r,i)=>r.width>0&&r.left>=0&&r.right<=innerWidth&&(!i||r.left>=sizes[i-1].right)),sizes[1].width>54, $('playerControl').hidden];
 });
 if(width===472)await p.screenshot({path:'dist/verification9/'+lang+'-bar.png',clip:{x:0,y:0,width:472,height:40}});
 console.log(lang,width,v);assert.deepEqual(v,[true,true,true,true,false]);
}
await p.close();
}
}finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1})