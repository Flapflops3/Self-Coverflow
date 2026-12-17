'use strict';
// Run with node --test windows/tests/netease.test.cjs. No network or audio device.
const test=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const sourceText=fs.readFileSync(require.resolve('../../locales/en/strings.js'),'utf8')+'\n'+
  fs.readFileSync(require.resolve('../netease.js'),'utf8');

function shelf(){
  const messages=[],players=[],stored=new Map(),widgetEvents=new EventTarget(),timers=new Set();
  const send=data=>widgetEvents.dispatchEvent(new MessageEvent('message',{data}));
  const context={
    window:{chrome:{webview:{postMessage:value=>messages.push(value)}}},
    source:'netease',all:[],layoutDirty:false,query:new EventTarget(),widgetEvents,MessageEvent,
    document:{documentElement:{lang:'en'}},$:()=>({}),
    showSearch(){},hideSearch(){},draw(){},notice:text=>context.feedback=text,
    pendingPlay:null,noticeTimer:null,searchSelection:null,submitted:null,searchView:null,endPending(){context.pendingPlay=null;},
    clearTimeout(id){timers.delete(id);},setTimeout(fn){timers.add(fn);return fn;},wrap:(n,size)=>(n+size)%size,
    localStorage:{getItem:k=>stored.get(k),setItem:(k,v)=>stored.set(k,v)},
    Audio:class {
      constructor(){players.push(this);this.readyState=4;}
      play(){this.paused=false;this.onplaying();return Promise.resolve();}
      pause(){this.paused=true;this.onpause();}
      load(){}
      removeAttribute(){this.src='';}
    }
  };
  widgetEvents.addEventListener('message',({data})=>{
    if(data.type==='library')context.all=data.albums;
    if(data.type==='media')context.media=data.state;
  });
  vm.runInNewContext(sourceText,context);
  const api=context.window.catalogPlayer;
  send({type:'source'});
  const submit=value=>{context.query.value=value;return api.submit();};
  const serial=()=>Number(messages.at(-1).split(':')[2]);
  const library=(id='ne-1')=>send({type:'netLibrary',serial:serial(),albums:[
    {id,title:'record',tracks:[{id:'11',title:'first'},{id:'12',title:'second'}]}
  ]});
  return {context,players,stored,messages,submit,send,library,serial,timers,command:api.command};
}

test('an account refresh cannot replace a submitted artist lookup or a visible discography',()=>{
  for(const prop of ['searchView','submitted']){
    const s=shelf();
    s.stored.set('netease.useSite','1');s.send({type:'source'});
    s.context.query.value='';
    s.context[prop]={serial:1};
    s.context.leaveResults=()=>{s.context[prop]=null;};
    s.send({type:'cloudLists',provider:'netease',signedIn:true,lists:[{id:'42',favorite:true}]});
    assert.equal(s.messages.at(-1),'site:lists');
    assert.equal(s.context[prop].serial,1);
  }
});
test('an initial playlist arriving during artist playback keeps the new track and its request',()=>{
  const s=shelf();
  s.stored.set('netease.useSite','1');s.send({type:'source'});
  s.send({type:'cloudLists',provider:'netease',signedIn:true,lists:[{id:'42',favorite:true}]});
  const serial=s.serial();
  s.context.searchView={serial:1,albums:[{id:'ne-1',tracks:[{id:'11'}]}]};
  s.context.pendingPlay={id:'ne-1'};
  s.command('open:1:ne-1');
  const stream=s.serial();
  s.send({type:'netLibrary',serial,albums:[{id:'ne-2',tracks:[{id:'22'}]}]});
  assert.equal(s.context.all[0].id,'ne-2');
  assert.equal(s.context.pendingPlay?.id,'ne-1');
  assert.equal(s.context.media.trackId,'11');
  assert.ok(!s.messages.includes('site:stop'));
  s.send({type:'siteStream',provider:'netease',serial:stream,url:'mock'});
  assert.equal(s.context.media.playing,true);
});
test('changed account clears the previous private collection and ignores its late reply',()=>{
  for(const loaded of [false,true]){
    const s=shelf();
    s.stored.set('netease.useSite','1');s.send({type:'source'});
    const post=id=>s.send({type:'cloudLists',provider:'netease',accountChanged:true,signedIn:true,lists:[{id,favorite:true}]});
    post('42');const old=s.serial();
    if(loaded)s.library('ne-1');
    post('65');
    assert.match(s.messages.at(-1),/^netease:personal:\d+:65$/);
    s.send({type:'netLibrary',serial:old,albums:[{id:'private'}]});
    assert.equal(s.context.all.length,0);
    s.library('ne-2');
    assert.equal(s.context.all[0].id,'ne-2');
  }
});
test('a signed-in stream stays pending until audio starts and a silent host cannot leave it spinning',()=>{
  const s=shelf();
  s.context.window.catalogPlayer.account();
  s.submit('123');s.library();
  s.context.pendingPlay={id:'ne-1'};
  s.command('open:1:ne-1');
  assert.ok(s.context.pendingPlay);
  assert.equal(s.timers.size,1);
  const serial=s.serial();
  for(const fn of [...s.timers])fn();
  assert.equal(s.context.pendingPlay,null);
  assert.equal(s.context.media.available,false);
  s.send({type:'siteStream',provider:'netease',serial,url:'late'});
  assert.equal(s.players.length,0);
});
test('the web player prompt or a closed window settles playback without a second launch',()=>{
  for(const type of ['siteReady','siteClosed']){
    const s=shelf();
    s.context.window.catalogPlayer.account();
    s.submit('123');s.library();
    s.context.pendingPlay={id:'ne-1'};s.command('open:1:ne-1');
    const serial=s.serial();
    s.send({type,provider:'netease',serial});
    assert.equal(s.context.pendingPlay,null);
    assert.equal(s.timers.size,0);
    assert.equal(s.players.length,0);
    assert.equal(s.messages.filter(m=>m.includes(':site:')).length,1);
  }
});
test('a delayed rejection from an interrupted play does not discard a deliberate pause',async()=>{
  const s=shelf();
  s.submit('123');s.library();s.command('open:1:ne-1');
  s.send({type:'netStream',serial:s.serial(),url:'mock'});
  const player=s.players[0];
  s.command('toggle');
  player.play=()=>{player.paused=false;return Promise.reject(Object.assign(new Error(),{name:'AbortError'}));};
  s.command('resume:2');s.command('toggle');await Promise.resolve();await Promise.resolve();
  assert.equal(s.context.media.paused,true);
  assert.equal(player.src,'mock');
});

test('desktop players bypass the account chooser and never open a website',()=>{
  const s=shelf(),api=s.context.window.catalogPlayer;
  for(const id of ['apple','spotify','qq','cloudmusic','kugou','files']){
    assert.equal(api.chooseSource(id),false);
    s.context.source=id;s.send({type:'source'});
    assert.equal(api.site,false);
  }
  assert.deepEqual(s.messages,[]);
});
test('restoring online playback only refreshes lists, without reopening login',()=>{
  const s=shelf(),api=s.context.window.catalogPlayer;
  for(const id of ['netease','qqweb','kgweb']){
    s.stored.set(id+'.useSite','1');
    s.context.source=id;s.send({type:'source'});
    assert.equal(api.site,true);
  }
  assert.deepEqual(s.messages,['site:lists','site:lists','site:lists']);
});

for(const id of ['netease','qqweb','kgweb']){
  test(id+' returns to the saved profile and loads liked songs without opening login',()=>{
    const s=shelf(),api=s.context.window.catalogPlayer;
    s.context.source='apple';s.send({type:'source'});
    s.stored.set(id+'.useSite','1');
    assert.equal(api.chooseSource(id),false);
    s.context.source=id;s.send({type:'source'});
    assert.equal(s.messages.at(-1),'site:lists');
    const lists=[{id:'42',name:'Other'},{id:'55',favorite:true}];
    s.send({type:'cloudLists',provider:'other',signedIn:true,lists});
    assert.deepEqual(s.messages,['site:lists']);
    s.send({type:'cloudLists',provider:id,signedIn:true,lists,more:true});
    assert.match(s.messages.at(-1),new RegExp('^'+id+':personal:[0-9]+:55$'));
    s.library();assert.equal(s.context.all.length,1);
    s.send({type:'cloudLists',provider:id,signedIn:true,lists:[...lists,{id:'72',album:true}]});
    assert.equal(s.messages.length,2);
    assert.equal(s.stored.has(id+'.collection'),false);
    assert.equal(s.players.length,0);
    assert.equal(api.chooseSource(id),true);
    s.send({type:'cloudLists',provider:id,error:true});
    assert.equal(s.stored.get(id+'.useSite'),'1');
    assert.equal(s.context.all.length,1);
    s.send({type:'cloudLists',provider:id,signedIn:false});
    assert.equal(s.context.all.length,0);
    assert.equal(s.stored.get(id+'.useSite'),'0');
  });
}
test('a late library refresh does not replace a manual search',()=>{
  const s=shelf();
  s.stored.set('netease.useSite','1');s.send({type:'source'});
  s.context.query.value='Imagine';s.context.window.catalogPlayer.submit(true);
  s.context.query.value='';
  s.send({type:'cloudLists',provider:'netease',signedIn:true,lists:[{id:'42',favorite:true}]});
  assert.match(s.messages.at(-1),/^netease:search:/);
});

test('QQ account requests full audio and never launches the provider player',()=>{
  const s=shelf(),api=s.context.window.catalogPlayer;
  s.context.source='qqweb';s.send({type:'source'});api.account();
  s.context.query.value='sample';api.submit(true);
  s.send({type:'netLibrary',serial:s.serial(),albums:[
    {id:'record',tracks:[{id:'a',locked:true,title:'VIP'},{id:'b',locked:true,title:'Full'}]}
  ]});
  s.command('open:1:record:0');
  const old=s.serial();
  assert.equal(s.messages.at(-1),'qqweb:account:'+old+':a');
  s.send({type:'netStream',provider:'qqweb',serial:old,subscription:true});
  assert.match(s.context.feedback,/VIP/);
  assert.equal(s.players.length,0);
  s.command('open:2:record:1');
  const serial=s.serial();
  s.send({type:'netStream',provider:'qqweb',serial:old,url:'old'});
  s.send({type:'netStream',provider:'kgweb',serial,url:'wrong'});
  assert.equal(s.players.length,0);
  s.send({type:'netStream',provider:'qqweb',serial,url:'main',alternate:'backup',duration:212});
  const player=s.players[0];
  player.currentTime=0;player.onerror();assert.equal(player.src,'backup');
  player.duration=212;player.onloadedmetadata();
  assert.equal(s.context.media.playing,true);
  assert.equal(s.messages.at(-1),'qqweb:lyrics:'+serial+':b');
  s.command('toggle');assert.equal(player.paused,true);
  s.command('resume');assert.equal(player.paused,false);
  assert.ok(!s.messages.some(m=>m.startsWith('qqweb:site:')));
});

for(const provider of ['netease','kgweb']){
  test(provider+' uses the official player after sign-in selection and isolates the clock',()=>{
    const s=shelf(),api=s.context.window.catalogPlayer;
    s.context.source=provider;s.send({type:'source'});
    api.account();
    assert.equal(s.messages.at(-1),'site:login');
    assert.equal(api.site,true);
    s.context.query.value='Imagine';api.submit(true);
    s.send({type:'netLibrary',serial:s.serial(),albums:[
      {id:'a',tracks:[{id:'11',locked:true,title:'Imagine'}]}
    ]});
    s.command('open:1:a:0');
    const serial=s.serial();
    assert.equal(s.messages.at(-1),provider+':site:'+serial+':11');
    assert.equal(s.players.length,0);
    s.send({type:'siteReady',provider,serial});
    assert.equal(s.messages.at(-1),provider+':lyrics:'+serial+':11');
    s.send({type:'netLyrics',serial,text:'[00:02]First\n[00:05]Second'});
    s.send({type:'siteTime',serial,provider:'other',time:6,paused:false,ended:false});
    assert.equal(s.context.media.playing,false);
    s.send({type:'siteTime',serial,provider,time:6,paused:false,ended:false});
    assert.equal(s.context.media.playing,true);
    assert.equal(api.lyrics.first,1);
    s.command('miniSeek:ne-'+serial+':0');
    assert.equal(s.messages.at(-1),'site:'+serial+':2');
    s.command('toggle');assert.equal(s.messages.at(-1),'site:'+serial+':pause');
    s.context.source='apple';s.send({type:'source'});
    assert.equal(api.site,false);
    s.context.source=provider;s.send({type:'source'});
    assert.equal(api.site,true);
  });
}
test('a permitted NetEase stream uses the shelf player and keeps its lyric clock',()=>{
  const s=shelf(),api=s.context.window.catalogPlayer;
  api.account();
  s.context.query.value='Imagine';api.submit(true);s.library();
  s.command('open:1:ne-1:1');
  const serial=s.serial();
  s.send({type:'siteStream',provider:'netease',serial:serial-1,url:'stale'});
  assert.equal(s.players.length,0);
  s.send({type:'siteStream',provider:'netease',serial,url:'mock'});
  assert.equal(s.players.length,1);
  assert.equal(s.context.media.playing,true);
  assert.equal(s.messages.at(-1),'netease:lyrics:'+serial+':12');
  s.send({type:'netLyrics',serial,text:'[00:03]First'});
  s.players[0].currentTime=4;s.players[0].ontimeupdate();
  assert.equal(api.lyrics.first,0);
});
test('only catalog IDs cross the import bridge and the newest import wins',()=>{
  const s=shelf();
  assert.equal(s.submit('artist name'),false);
  s.submit('https://music.163.com.invalid/album?id=3');
  assert.equal(s.messages.length,0);
  s.submit('https://music.163.com/#/playlist?id=123&uid=44');
  const first=s.serial();
  s.submit('123');
  assert.equal(s.messages.length,1);
  s.submit('https://y.music.163.com/m/album?id=32311');
  assert.match(s.messages.at(-1),/^netease:album:\d+:32311$/);
  s.library();
  s.send({type:'netLibrary',serial:first,albums:[{id:'older'}]});
  s.submit('999');
  s.send({type:'netLibrary',serial:s.serial(),error:true});
  assert.equal(s.context.all[0].id,'ne-1');
  assert.equal(s.stored.get('netease.collection'),'album:32311');
  assert.equal(s.players.length,0);
});
test('play resolves lazily, advances in order and stops when switching players',()=>{
  const s=shelf();
  s.submit('123');s.library();
  s.command('open:1:ne-1');
  assert.match(s.messages.at(-1),/:11$/);
  s.send({type:'netStream',serial:s.serial(),url:'mock'});
  assert.equal(s.context.media.playing,true);
  s.command('toggle');
  assert.equal(s.context.media.paused,true);
  s.command('resume:2');
  s.players[0].onended();
  assert.match(s.messages.at(-1),/:12$/);
  const late=s.serial();
  s.context.source='apple';s.send({type:'source'});
  s.send({type:'netStream',serial:late,url:'stale'});
  assert.equal(s.players.length,1);
  assert.equal(s.players[0].src,'');
  assert.equal(s.command('toggle'),false);
});
test('unavailable track ends the pending state without playing an old response',()=>{
  const s=shelf();
  s.submit('123');s.library();
  s.command('open:1:ne-1');
  const old=s.serial();
  s.command('open:2:ne-1');
  s.context.pendingPlay={serial:2};
  s.send({type:'netStream',serial:old,url:'stale'});
  s.send({type:'netStream',serial:s.serial(),url:null});
  assert.equal(s.players.length,0);
  assert.equal(s.context.pendingPlay,null);
  assert.equal(s.context.media.available,false);
  assert.match(s.context.feedback,/unavailable/);
});
test('a song result requests the selected track, not the album opener',()=>{
  const s=shelf();
  s.submit('123');s.library();
  s.command('open:1:ne-1:1');
  assert.match(s.messages.at(-1),/stream:\d+:12$/);
  assert.equal(s.players.length,0);
});

test('online searches are explicit, do not interrupt audio or persist search terms',()=>{
  const s=shelf();
  s.submit('123');s.library();
  s.command('open:1:ne-1');
  s.send({type:'netStream',serial:s.serial(),url:'mock'});
  const online=value=>{
    s.context.query.value=value;
    return s.context.window.catalogPlayer.submit(true);
  };
  assert.equal(online('Lady: A & B'),true);
  assert.match(s.messages.at(-1),/^netease:search:\d+:Lady%3A%20A%20%26%20B$/);
  const old=s.serial();
  online('Imagine');
  s.library('ne-2');
  s.send({type:'netLibrary',serial:old,albums:[{id:'stale'}]});
  assert.equal(s.context.all[0].id,'ne-2');
  assert.equal(s.context.all[1].id,'ne-1');
  assert.equal(s.players[0].paused,false);
  assert.equal(s.stored.get('netease.collection'),'playlist:123');
});

test('timed lines follow the audio clock and stale lyric clicks cannot seek a new track',()=>{
  const s=shelf();
  s.submit('123');s.library();
  s.command('open:1:ne-1');
  const serial=s.serial();
  s.send({type:'netStream',serial,url:'mock'});
  assert.equal(s.messages.at(-1),'netease:lyrics:'+serial+':11');
  s.send({type:'netLyrics',serial,text:'[offset:100]\n[00:02.10][00:08.10]Again\n[00:04.10]Next'});
  const api=s.context.window.catalogPlayer;
  assert.equal(api.lyrics.first,-1);
  s.players[0].currentTime=4.5;
  s.players[0].ontimeupdate();
  assert.equal(api.lyrics.first,1);
  s.command('miniSeek:ne-'+serial+':2');
  assert.equal(s.players[0].currentTime,8);
  s.command('nextTrack');
  s.send({type:'netStream',serial:s.serial(),url:'second'});
  s.send({type:'netLyrics',serial:s.serial(),text:'[00:03]New'});
  s.send({type:'netLyrics',serial,text:'[00:00]Old'});
  s.command('miniSeek:ne-'+serial+':0');
  assert.equal(api.lyrics.lines[0],'New');
  assert.equal(s.players[1].currentTime,undefined);
});

test('QQ collections are isolated from NetEase and arbitrary hosts are not imported',()=>{
  const s=shelf();
  s.submit('123');s.library();
  s.context.source='qqweb';s.send({type:'source'});
  s.submit('https://y.qq.com.invalid/n/ryqq/albumDetail/A12bcD');
  assert.equal(s.messages.length,1);
  s.submit('https://y.qq.com/n/ryqq/albumDetail/A12bcD?foo=1');
  assert.match(s.messages.at(-1),/^qqweb:album:\d+:A12bcD$/);
  s.library('qq-A12bcD');
  assert.equal(s.stored.get('qqweb.collection'),'album:A12bcD');
  assert.equal(s.stored.get('netease.collection'),'playlist:123');
  s.submit('https://i2.y.qq.com/a/playlist/12345');
  assert.match(s.messages.at(-1),/^qqweb:playlist:\d+:12345$/);
  s.context.source='kgweb';s.send({type:'source'});
  s.send({type:'netLibrary',serial:s.serial(),albums:[{id:'wrong'}]});
  assert.equal(s.context.all[0].id,'qq-A12bcD');
});

for(const provider of ['qqweb','kgweb']){
  test(provider+' gates partial audio, keeps selected IDs and ignores late artwork',()=>{
    const s=shelf(),api=s.context.window.catalogPlayer;
    s.context.source=provider;s.send({type:'source'});
    s.context.query.value='123';api.submit(true);
    assert.equal(s.messages.at(-1).split(':')[0],provider);
    assert.match(s.messages.at(-1),/:search:\d+:123$/);
    const generation=s.serial();
    s.send({type:'netLibrary',serial:generation,albums:[{id:'album',tracks:[
      {id:'first',duration:240,locked:true},{id:'second',duration:200,title:'Second'}
    ]}]});
    const before=s.messages.length;
    s.command('open:1:album:0');
    assert.equal(s.messages.length,before);
    s.send({type:'catalogCovers',serial:generation-1,covers:[{id:'album',url:'wrong'}]});
    assert.equal(s.context.all[0].localArtwork,undefined);
    if(provider==='kgweb'){
      s.send({type:'catalogCovers',serial:generation,covers:[{id:'album',url:'cover'}]});
      assert.equal(s.context.all[0].localArtwork,'cover');
    }
    s.command('open:2:album:1');
    assert.match(s.messages.at(-1),/:stream:\d+:second$/);
    s.send({type:'netStream',serial:s.serial(),url:'mock'});
    const partial=s.players[0];
    partial.duration=30;s.command('resume:3');
    assert.notEqual(partial.paused,false);
    partial.onloadedmetadata();
    assert.equal(partial.src,'');
    assert.equal(s.context.media.available,false);
    s.command('open:4:album:1');
    s.send({type:'netStream',serial:s.serial(),url:'full'});
    s.players[1].duration=200.2;s.players[1].onloadedmetadata();
    assert.equal(s.context.media.trackId,'second');
    assert.equal(s.context.media.playing,true);
    assert.match(s.messages.at(-1),/:lyrics:\d+:second$/);
    s.context.source='apple';s.send({type:'source'});
    assert.equal(s.players[1].src,'');
  });
}
