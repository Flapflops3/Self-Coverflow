// Offline pointer regression against both staged Windows editions. No real
// playback, account, network or library is used, even if the gesture regresses.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const path=require('node:path');
const {pathToFileURL}=require('node:url');
const sources=['apple','netease','qqweb','kgweb','cloudmusic','qq','kugou','spotify','files'];

async function test(browser,lang){
  const reduce=lang==='zh';
  const p=await browser.newPage({viewport:{width:550,height:306},reducedMotion:reduce?'reduce':'no-preference'});
  const errors=[];
  p.on('pageerror',e=>errors.push(e.message));
  await p.route(/^https?:/,r=>r.abort());
  await p.addInitScript(()=>{
    window.chrome=window.chrome||{};
    const bridge=window.chrome.webview=new EventTarget();
    window.sent=[];
    // QQ plays a stream in the WebView instead of using the site clock.
    // Keep this clock deterministic, with no sound, sockets or decoders.
    window.Audio=class {
      paused=true;ended=false;readyState=4;currentTime=47;
      async play(){this.paused=false;this.onplaying?.();}
      pause(){this.paused=true;this.onpause?.();}
      removeAttribute(){} load(){}
    };
    bridge.postMessage=s=>sent.push(s);
    window.emit=data=>bridge.dispatchEvent(new MessageEvent('message',{data}));
    window.pullState=()=>[source,media.albumId,media.position,media.playing,visible[index].id,
      window.catalogPlayer?.time,!!pendingPlay,!!compactShelf.locksAlbums,document.body.dataset.mode];
    localStorage.setItem('scope','all');
    localStorage.setItem('driveSoundEnabled','false');
    for(const provider of ['netease','qqweb','kgweb'])localStorage.setItem(provider+'.useSite','1');
  });
  for(const name of sources){
    if(name==='apple'||name==='files'){
      const dir=name==='files'?'dist/build-windows-local':'dist/build-windows';
      await p.goto(pathToFileURL(path.resolve(dir,lang==='en'?'English':'','app/index.html')).href);
      assert.deepEqual(errors,[],lang+' '+dir+' initialization');
    }
    await p.evaluate(name=>{
      const rows=['A','B','C'].map((letter,i)=>({
        id:'T'+i,title:'Track '+letter,artist:'Band',albumArtist:'Band',album:'Disc '+letter,disc:1,number:1
      }));
      if(name==='files'){
        emit({type:'fileLibrary',tracks:rows});
      }else{
        emit({type:'source',source:name,onlineSearch:name!=='spotify'});
        const prefix={netease:'ne-',qqweb:'qq-',kgweb:'kg-'}[name]||'';
        emit({type:'library',albums:rows.map((r,i)=>({
          id:externalQueue()?JSON.stringify([name,r.album,r.artist]):prefix+(111+i),
          title:r.album,artist:r.artist,tracks:[r]
        }))});
      }
      if(name==='qqweb'){
        send('open:1:'+all[0].id);
        const serial=Number(sent.findLast(s=>s.startsWith('qqweb:account:')).split(':')[2]);
        emit({type:'netStream',provider:name,serial,url:'https://example.invalid/silent'});
        emit({type:'netLyrics',serial,text:'[00:02]First\n[00:05]Second'});
      }else if(name==='netease'||name==='kgweb'){
        // Exercise the actual direct player's timed lyric path with a fake host.
        send('open:1:'+all[0].id);
        const serial=Number(sent.findLast(s=>s.startsWith(name+':site:')).split(':')[2]);
        emit({type:'siteReady',provider:name,serial});
        emit({type:'netLyrics',serial,text:'[00:02]First\n[00:05]Second'});
        emit({type:'siteTime',provider:name,serial,time:47,paused:false,ended:false});
      }else{
        emit({type:'media',state:{...rows[0],albumId:all[0].id,available:true,playing:true,position:47,
          lyrics:externalQueue()?'First line':''}});
      }
    },name);
    const check=async(offset,distance,expected)=>{
      const label=[lang,name,offset,distance].join(' ');
      const start=await p.evaluate(offset=>{
        const target=visible[wrap(index+offset,visible.length)];
        const box=nodes.get(target.id).getBoundingClientRect();
        const x=box.x+box.width/2,y=box.y+box.height/2;
        sent.length=0;
        return {x,y,id:target.id,hit:document.elementFromPoint(x,y)?.closest('.cover')?.dataset.id,state:pullState()};
      },offset);
      assert.equal(start.hit,start.id,label+' pointer target');
      await p.mouse.move(start.x,start.y);
      await p.mouse.down();
      await p.mouse.move(start.x,start.y-distance,{steps:4});
      await p.mouse.up();
      const result=await p.evaluate(()=>({
        commands:sent.filter(s=>!s.startsWith('browse:')&&!s.includes(':libraryArt:')),
        state:pullState(),drag:!!covers.querySelector('.pulling')
      }));
      assert.deepEqual(result.commands,expected,label+' commands');
      assert.deepEqual(result.state,start.state,label+' changed playback, selection or mode');
      assert.equal(result.drag,false,label+' left a pulled sleeve');
    };
    await check(0,29,[]);
    const open=[reduce?'lyrics:instant':'lyrics'];
    await check(0,61,open);
    await check(1,61,open);
    const paused=await p.evaluate(()=>{
      const key=window.catalogPlayer?.lyrics?.key;
      if(source==='qqweb')send('toggle');
      else if(key && isCatalog())emit({type:'siteTime',provider:source,serial:Number(key.slice(3)),time:47,paused:true,ended:false});
      else emit({type:'media',state:{...media,playing:false,paused:true}});
      return media.paused;
    });
    assert.equal(paused,true);
    await check(-1,61,open);
    const frames=await p.evaluate(()=>{
      sent.length=0;
      emit({type:'lyricsWindow',source,visible:true});
      return sent.filter(s=>s.startsWith('lyricsFrame:')).map(s=>JSON.parse(s.slice('lyricsFrame:'.length)));
    });
    if(name==='apple')assert.deepEqual(frames,[],'Apple uses its native lyrics');
    else{
      assert.equal(frames.at(-1)?.source,name,lang+' '+name+' first lyrics frame');
      if(['netease','qqweb','kgweb'].includes(name)){
        const {lines,first,key}=frames.at(-1);
        assert.deepEqual(lines,['First','Second']);
        assert.equal(first,1);
        const seeks=await p.evaluate(key=>{
          sent.length=0;
          emit({type:'lyricsSeek',source:'other',key,line:1});
          emit({type:'lyricsSeek',source,key:'stale',line:1});
          if(catalogPlayer.time!==47)throw new Error('Unrequested seek');
          emit({type:'lyricsSeek',source,key,line:0});
          if(source==='qqweb' && catalogPlayer.time!==2)throw new Error('QQ line seek failed');
          return sent.filter(s=>s.startsWith('site:'));
        },key);
        assert.deepEqual(seeks,name==='qqweb'?[]:['site:'+key.slice(3)+':2']);
      }else assert.deepEqual(frames.at(-1).lines,name==='files'?[]:['First line']);
    }
    await p.evaluate(()=>emit({type:'lyricsWindow',visible:false}));
  }
  assert.deepEqual(errors,[]);
  await p.close();
  console.log(lang,'PASS pull up on center and side covers, short gesture, unchanged playback and mode',sources.join(', '));
}
(async()=>{
  const browser=await chromium.launch({channel:'msedge',args:['--mute-audio']});
  try{for(const lang of ['en','zh'])await test(browser,lang);}
  finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
