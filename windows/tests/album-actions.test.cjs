// Offline copies of the album header controls. Every request is fulfilled locally.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path');
const src=fs.readFileSync(path.join(__dirname,'../src/AlbumFavorites.cs'),'utf8');
const script=src.split('string code=@"')[1].split('"+json.Serialize(key)')[0].replaceAll('""','"');
const cases=[
 ['https://music.163.com/#/album?id=32311','32311','<div id="content-operation"><a data-res-id="32311">收藏</a></div>'],
 ['https://y.qq.com/n/ryqq_v2/albumDetail/003DFRzD192KKD','003DFRzD192KKD','<div class="data__actions"><a class="mod_btn"><span>收藏</span></a></div>'],
 ['https://www.kugou.com/album/info/kttz46/','971783','<div data-album-id="971783"><button>收藏专辑</button></div>']
];
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true,args:['--mute-audio']});
 try{
  for(const [url,key,control] of cases){
   const page=await browser.newPage();
   const body=control+'<table><tr><td><a class="mod_btn">收藏</a></td></tr></table>';
   await page.route('**/*',r=>r.fulfill({contentType:'text/html; charset=utf-8',body:r.request().url()==='https://music.163.com/'?'<iframe id="g_iframe" src="/album?id=32311"></iframe>':body}));
   await page.goto(url);
   const target=page.frames().at(-1);
   await target.evaluate(()=>{
    window.clicks=0;
    document.addEventListener('click',e=>{
      if(e.target.closest('tr')){window.clicks=-100;return}
      const link=e.target.closest('a,button');
      link.innerText=link.innerText.startsWith('已')?link.innerText.slice(1):'已'+link.innerText;
      ++window.clicks;
    });
   });
   const use=(action,k=key)=>page.evaluate(script+JSON.stringify(k)+','+JSON.stringify(action)+')');
   if(url.startsWith('https://music.163.com/')){
    // This button opens the playlist picker. Never use it to save an album.
    assert.equal(await use('add'),'');
    assert.equal(await use('remove'),'');
    assert.equal(await target.evaluate(()=>window.clicks),0);
    await page.close();console.log('NetEase playlist picker untouched PASS');continue;
   }
   assert.equal(await use('read'),'no');
   assert.equal(await use('remove'),'');
   assert.equal(await use('add','12345'),'');
   assert.equal(await use('add'),'clicked');
   assert.equal(await use('read'),'yes');
   assert.equal(await use('add'),'');
   assert.equal(await use('remove'),'clicked');
   assert.equal(await use('read'),'no');
   await target.evaluate(()=>{const header=document.querySelector('div');header.after(header.cloneNode(true))});
   assert.equal(await use('add'),'');
   assert.equal(await target.evaluate(()=>window.clicks),2);
   await page.close();console.log(new URL(url).hostname,'PASS');
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
