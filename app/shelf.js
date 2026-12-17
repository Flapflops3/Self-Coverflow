'use strict';
const $ = id => document.getElementById(id);
const send = value => {
  if (!window.filesPlayer?.command(value) && !window.catalogPlayer?.command(value)) window.chrome.webview.postMessage(value);
};
const widgetEvents = new EventTarget();
window.chrome.webview.addEventListener('message', e => widgetEvents.dispatchEvent(new MessageEvent('message', {data:e.data})));
const isCatalog = () => window.catalogPlayer?.active===true;
const externalQueue = () => source !== 'apple' && source !== 'files' && !isCatalog();
const stage = $('stage'), covers = $('covers');
const nodes = new Map();
const repeatButton = $('repeat');
let playerLabels=ui.players;
const playerName=id=>id==='netease'?ui.netease.label:playerLabels[id] || '';
let runningPlayers=[];
let source='apple';
const selectionKey=()=> 'selected-'+(source==='apple'?mode:source);
const recentShelves=new Map();
const playerControl=$('playerControl'), playerButton=$('playerButton'), playerMenu=$('playerMenu');

function closePlayers(restoreFocus=false) {
  playerMenu.hidden=true;
  playerButton.setAttribute('aria-expanded','false');
  if(restoreFocus && !playerControl.hidden)playerButton.focus();
}
function updatePlayerButton(){
  playerControl.hidden=runningPlayers.length===0 || (runningPlayers.length===1 && runningPlayers[0]===source);
  if(playerControl.hidden)closePlayers();
}
function updatePlayers(running) {
  runningPlayers=Object.keys(playerLabels).filter(id=>running.includes(id));
  if(window.catalogPlayer && running.includes('netease'))runningPlayers.push('netease');
  const focused=document.activeElement.dataset?.player;
  updatePlayerButton();
  playerMenu.replaceChildren();
  for(const id of runningPlayers){
    const row=document.createElement('button');
    row.type='button';row.dataset.player=id;row.textContent=playerName(id);
    row.setAttribute('role','menuitemradio');
    row.setAttribute('aria-checked',String(source===id));
    row.tabIndex=-1;
    playerMenu.append(row);
  }
  if(focused && !playerMenu.hidden)(playerMenu.querySelector('[data-player="'+focused+'"]') || playerMenu.firstElementChild)?.focus();
}
function openPlayers() {
  hideSearch();$('options').hidden=true;browsing();
  playerMenu.hidden=false;playerButton.setAttribute('aria-expanded','true');
  (playerMenu.querySelector('[aria-checked="true"]') || playerMenu.firstElementChild)?.focus();
}
playerButton.onclick=()=>playerMenu.hidden?openPlayers():closePlayers(true);
playerMenu.onclick=e=>{
  const row=e.target.closest('[data-player]');
  if(!row)return;
  closePlayers(true);
  if(window.catalogPlayer?.chooseSource(row.dataset.player))return;
  if(source!==row.dataset.player){endPending();send('source:'+row.dataset.player);}
};
playerControl.onkeydown=e=>{
  if(e.key==='Escape'){closePlayers(true);}
  else if(e.key==='ArrowDown' || e.key==='ArrowUp'){
    if(playerMenu.hidden)openPlayers();
    else{
      const rows=Array.from(playerMenu.children),i=rows.indexOf(document.activeElement);
      rows[wrap(i+(e.key==='ArrowDown'?1:-1),rows.length)]?.focus();
    }
  }else return;
  e.preventDefault();e.stopPropagation();
};
playerControl.addEventListener('focusout',e=>{if(!playerControl.contains(e.relatedTarget))closePlayers();});
document.addEventListener('pointerdown',e=>{if(!playerControl.contains(e.target))closePlayers();});
for (const [id,label] of [['prev',ui.previousTrack],['next',ui.nextTrack]]) {
  $(id).title = label;
  $(id).setAttribute('aria-label',label);
  $(id).disabled = true;
}
repeatButton.hidden = false;
repeatButton.disabled = true;
let transportBusy = false;
function updateAlbumTransport() {
  const mode = media.repeatMode || 'off';
  const queue=externalQueue();
  const label = mode === 'one' ? ui.repeatOne : mode === 'album' ? (queue?ui.queueRepeat:ui.repeatAlbum) : (queue?ui.queueOff:ui.repeatOff);
  repeatButton.dataset.mode = mode;
  repeatButton.title = label;
  repeatButton.setAttribute('aria-label',label);
  repeatButton.disabled = transportBusy || !media.canRepeat || !!pendingPlay;
  const queueLocked=queue && window.compactShelf?.transitioning;
  $('prev').disabled = transportBusy || queueLocked || !(media.canPrevious ?? media.canStep) || !!pendingPlay;
  $('next').disabled = transportBusy || queueLocked || !(media.canNext ?? media.canStep) || !!pendingPlay;
}
function albumCommand(command) {
  transportBusy = true;
  updateAlbumTransport();
  send(command);
}
let all = [], visible = [], index = 0;
let mode = localStorage.getItem('scope') || 'favorites';
let media = {}, noticeTimer, saveNoticeUntil=0, savePending=null, suppressClick = false;
const pendingSaves=new Map();
function sameDisc(a,b){
  if(!a||!b)return false;
  if(a.id===b.id)return true;
  if(source!=='apple')return false;
  if(a.storeId && a.storeId!=='0' && b.storeId && b.storeId!=='0')return a.storeId===b.storeId;
  return (appleLibraryAlbum(a)?.id||a.id)===(appleLibraryAlbum(b)?.id||b.id);
}
let approvalSerial=null;
function reviewApproval(){
  if(source==='apple' && approvalSerial!==null)send('apple:reviewApproval');
}
function showApproval(serial){
  approvalSerial=serial;
  const line=$('status');
  if(serial===null){
    line.removeAttribute('role');line.removeAttribute('tabindex');line.classList.remove('review-apple');
    clearTimeout(noticeTimer);saveNoticeUntil=0;status();
    return;
  }
  line.classList.add('review-apple');line.classList.remove('pending');
  line.setAttribute('role','button');line.tabIndex=0;
  line.textContent=serial===0 || pendingSaves.get(serial)?.desired?ui.save.existingApproval:ui.save.approval;
}
$('status').addEventListener('click',reviewApproval);
$('status').addEventListener('keydown',e=>{
  if(approvalSerial!==null && (e.key==='Enter'||e.key===' ')){
    e.preventDefault();e.stopPropagation();reviewApproval();
  }
});
function finishSave(serial){
  const entry=pendingSaves.get(serial);
  if(!entry)return;
  clearTimeout(entry.timeout);
  pendingSaves.delete(serial);
  savePending=Array.from(pendingSaves.values()).pop()||null;
  if(serial===approvalSerial)showApproval(null);
  return entry;
}
function saveMessage(text,album){
  return source==='apple' && album && !sameDisc(album,visible[index]) ? text+' · '+album.title : text;
}
let playingCard = null, browseSequence = 0, browsingActive = false, gesture = false;
let browseFlush = 0;
const wrap = (n, count) => ((n % count) + count) % count;
const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
let cursor=0, motion=null, frame=0;
let wheelRest=0, wheelActive=false, wheelSpeed=0, wheelTime=0;
let layoutDirty=true, previousCenter=null, coverSize=1, radius=4, posed=[];
const albumHolds=new Set();
let deferredList=null;
let heldAnimations=[];
function holdAlbums(owner){
  finishShelfExit();
  window.shelfRenderer?.restore();
  if(!albumHolds.size){
    heldAnimations=[arrival,...(departure?.getAnimations() ?? [])].filter(a=>a?.playState==='running');
    for(const animation of heldAnimations)animation.pause();
  }
  albumHolds.add(owner);
  cancelAnimationFrame(frame);frame=0;
}
function releaseAlbums(owner){
  if(!albumHolds.delete(owner) || albumHolds.size)return;
  for(const animation of heldAnimations)if(animation.playState==='paused')animation.play();
  heldAnimations=[];
  if(deferredList){
    const {preserve,initialFocus,removed}=deferredList;deferredList=null;
    updateList(preserve,initialFocus,removed);
  }else follow();
  if(wheelActive)settleWheel();
  if(motion && !frame){
    motion.last=performance.now();frame=requestAnimationFrame(paintFrame);
  }
}

function stopRoll() {
  finishShelfExit();
  cancelAnimationFrame(frame);frame=0;motion=null;window.shelfRenderer?.restore();
}
function finishWheel() {
  clearTimeout(wheelRest);wheelActive=false;wheelSpeed=0;
}
// A critically damped spring keeps its velocity when more input arrives.
function glideTo(target, rate, snap) {
  if(reducedMotion.matches){
    stopRoll();cursor=target;index=wrap(Math.round(cursor),visible.length);
    if(snap && !searchView)localStorage.setItem(selectionKey(),visible[index].id);
    draw();return;
  }
  if(!motion || motion.following){
    stopRoll();
    motion={following:false,to:target,velocity:0,last:performance.now(),rate,snap};
    frame=requestAnimationFrame(paintFrame);
  }
  Object.assign(motion,{to:target,rate,snap});
  index=wrap(Math.round(target),visible.length);
}
function paintFrame(time) {
  if(albumHolds.size){frame=0;return;}
  if(!motion)return;
  const m=motion;
  const ms=Math.max(0,time-m.last); m.last=time;
  if(m.following){
    m.elapsed+=ms;
    const t=Math.min(1,m.elapsed/m.duration);
    cursor=m.from+(m.to-m.from)*t*t*(3-2*t);
    index=wrap(Math.round(cursor),visible.length);
    if(t===1){cursor=index;stopRoll();}
  }else{
    const dt=ms/1000, displacement=cursor-m.to;
    const decay=Math.exp(-m.rate*dt), slope=m.velocity+m.rate*displacement;
    cursor=m.to+(displacement+slope*dt)*decay;
    m.velocity=(m.velocity-m.rate*slope*dt)*decay;
    if(Math.abs(cursor-m.to)<.001 && Math.abs(m.velocity)<.02){
      cursor=m.to;
      if(m.snap){cursor=index;if(!searchView)localStorage.setItem(selectionKey(),visible[index].id);}
      stopRoll();
    }
  }
  draw();
  if(motion)frame=requestAnimationFrame(paintFrame);
}
function rollTo(target,following) {
  const length=visible.length;
  if(!length)return;
  let delta=wrap(target-cursor+length/2,length)-length/2;
  if(!following){glideTo(cursor+delta,19,true);return;}
  if(motion && motion.following===following && Math.abs(motion.to-cursor-delta)<.0001)return;
  stopRoll();
  if(Math.abs(delta)<.001 || reducedMotion.matches){
    cursor=index=target;draw();return;
  }
  const distance=Math.abs(delta);
  const duration=Math.min(1550,400+distance*75);
  motion={from:cursor,to:cursor+delta,following,elapsed:0,last:performance.now(),duration};
  frame=requestAnimationFrame(paintFrame);
}

function currentAlbum() {
  if (!media.available || !media.title) return null;
  if(externalQueue()){
    const title=media.album || media.title,artist=media.albumArtist || media.artist || '';
    const id=JSON.stringify([source,title,artist]);
    // SMTC can publish an empty thumbnail between tracks on the same album.
    return all.find(a=>a.id===id) || {id,title,artist,temporary:true};
  }
  return searchView?.albums.find(a=>a.id===media.albumId) || all.find(a => a.id === media.albumId) || window.catalogPlayer?.playingAlbum || {
    id:'now/' + JSON.stringify([media.album || media.title,media.album ? '' : media.artist]),
    title:media.album || media.title, artist:media.artist, temporary:true
  };
}
let pendingPlay=null, playSerial=0, pollPlay=0, checkAppleProgress=false;
let driveSoundEnabled=localStorage.getItem('driveSoundEnabled')!=='false';
let searchSelection=null;
function follow() {
  if (albumHolds.size || removal || searchView || submitted || searchSelection || $('lookup').classList.contains('open') || pendingPlay || browsingActive || gesture || !$('options').hidden || !playerMenu.hidden || !playingCard) return;
  const target=visible.findIndex(a=>a.id===playingCard.id);
  if(target>=0)rollTo(target,true);
}
function browsing() {
  if(motion?.following)stopRoll();
  browsingActive=true;
  ++browseSequence;
  if(!browseFlush)send('browse:'+browseSequence);
  clearTimeout(browseFlush);
  const sequence=browseSequence;
  browseFlush=setTimeout(()=>{
    browseFlush=0;
    send('browse:'+sequence);
  },45);
}

function status() {
  updateAlbumTransport();
  $('status').classList.toggle('pending',!!pendingPlay && approvalSerial===null);
  if(approvalSerial!==null)showApproval(approvalSerial);
  else if(!pendingPlay && savePending && performance.now()>=saveNoticeUntil)
    $('status').textContent=saveMessage(ui.save.checking,savePending.album);
  else if(pendingPlay || performance.now()>=saveNoticeUntil)
    $('status').textContent = pendingPlay ? ui.starting+(pendingPlay.title?' · '+pendingPlay.title:'') : media.title ? (media.playing ? ui.playing : ui.paused) + ' · ' + media.title : '';
  $('transport').classList.toggle('playing',Boolean(media.playing));
  const local=source!=='apple';
  $('transport').disabled=local && !(media.playing?media.canPause:media.canPlay);
  $('transport').setAttribute('aria-label',local?(media.playing?ui.localPause:ui.localResume):(media.playing?ui.pause:ui.play));
  $('transport').title = local?(media.playing?ui.localPause:ui.localResume):(media.playing?ui.pause:ui.resume);
}
function endPending(error) {
  cancelDisc();
  if(!pendingPlay)return;
  driveSound.stop();
  clearInterval(pollPlay);clearTimeout(pendingPlay.deadline);pendingPlay=null;status();
  if(error)notice(error,null,4800);
}
function matchesRequestedSong(){
  const track=pendingPlay?.track;
  return !track || (track.id?track.id===media.trackId:searchable(media.title)===searchable(track.title));
}
function confirmPlayback(){
  if(pendingPlay?.id===searchSelection)searchSelection=null;
  endPending();
}
function startPlay(album,trackIndex=-1) {
  if(isCatalog() && !window.catalogPlayer.site && album?.tracks?.[Math.max(0,trackIndex)]?.locked){
    notice(ui.catalog.unavailable);return;
  }
  clearInterval(pollPlay);clearTimeout(noticeTimer);saveNoticeUntil=0;
  const serial=++playSerial;
  const track=album?.tracks?.[trackIndex];
  clearTimeout(pendingPlay?.deadline);
  cancelDisc();
  const waitForProgress=checkAppleProgress && source==='apple' && !!album && !album.temporary;
  pendingPlay={serial,id:album?.id,title:track?.title || album?.title || media.title,track,waitForProgress};
  if(!isCatalog())pendingPlay.deadline=setTimeout(()=>{
    if(pendingPlay?.serial===serial)endPending(source==='apple'?ui.playTimeout:ui.playerTimeout);
  },45000);
  status();
  if(!isCatalog() && source!=='files' && !waitForProgress)pollPlay=setInterval(()=>send('syncPlayback'),180);
  send(album && !album.temporary?'open:'+serial+':'+album.id+(track?':'+trackIndex:''):'resume:'+serial);
  if(driveSoundEnabled && pendingPlay)driveSound.start();
}
function notice(text,album,holdMs=0) {
  if(approvalSerial!==null)return;
  clearTimeout(noticeTimer);
  const duration=holdMs || (ui.save && Object.values(ui.save).includes(text)?3100:0);
  saveNoticeUntil=duration?performance.now()+duration:0;
  $('status').textContent = saveMessage(text,album);
  noticeTimer = setTimeout(()=>{saveNoticeUntil=0;status();},duration||6500);
}
// AM can keep publishing the last track after it loses its library ID.
// Keep the transport and lyrics intact without inserting a second "now/" card.
let removedPlayback=null;
function samePlayback(album){
  if(media.albumId)return media.albumId===album.id;
  return !!media.album && media.album===album.title &&
    (media.albumArtist===album.artist || media.artist===album.artist ||
     album.tracks?.some(t=>t.title===media.title && t.artist===media.artist));
}
function confirmedRemovals(){
  const removed=[];
  if(source!=='apple')return removed;
  for(const entry of pendingSaves.values()){
    if(entry.desired || entry.removed || inAccount(entry.album))continue;
    entry.removed=true;
    if(samePlayback(entry.album))removedPlayback=entry.album;
    // A different search submitted while AM was confirming owns its own results.
    if(!searchView || entry.view===searchView)removed.push(entry.album);
  }
  return removed;
}
function updateList(preserve,initialFocus=false,removed=[]) {
  if(albumHolds.size){
    deferredList={preserve:preserve && (deferredList?.preserve ?? true),initialFocus:initialFocus || !!deferredList?.initialFocus,
      removed:(deferredList?.removed||[]).concat(removed)};
    return;
  }
  layoutDirty=true;
  const old=visible;
  let previous = preserve && visible[index] ? visible[index].id : localStorage.getItem(selectionKey());
  visible = searchView?searchView.albums.slice():source==='apple'?all.filter(a => mode === 'all' || a.favorite):all.slice();
  playingCard=currentAlbum();
  if(removedPlayback && (source!=='apple' || inAccount(removedPlayback) ||
      (media.available && media.title && !samePlayback(removedPlayback))))removedPlayback=null;
  // After restarting, a stale paused session can arrive before the library.
  // Only ongoing playback may introduce a new out-of-library sleeve.
  const skipNow=source==='apple' && playingCard?.temporary && (removedPlayback ||
    (media.paused && !old.some(a=>a.id===playingCard.id)));
  if(!searchView && playingCard && !skipNow && !visible.some(a=>a.id===playingCard.id))visible.unshift(playingCard);
  const leaving=removed.length?old.filter(a=>removed.some(b=>sameDisc(a,b) ||
    (a.id.startsWith('now/') && b===removedPlayback)) && !visible.some(v=>v.id===a.id)):[];
  const centerRemoved=leaving.includes(old[index]);
  if(centerRemoved){
    const ids=new Set(visible.map(a=>a.id));
    const neighbor=old.slice(index+1).find(a=>ids.has(a.id)) || old.slice(0,index).reverse().find(a=>ids.has(a.id));
    if(neighbor){
      previous=neighbor.id;
      if(searchView)searchSelection=neighbor.id;
      else localStorage.setItem(selectionKey(),previous);
    }
  }
  if(searchSelection && !visible.some(a=>a.id===searchSelection))searchSelection=null;
  index = Math.max(0, visible.findIndex(a => a.id === (searchSelection || previous)));
  if(!preserve || (searchSelection && !motion && !gesture && !wheelActive && visible.length && index!==wrap(Math.round(cursor),visible.length)) || old.length!==visible.length || old.some((a,i)=>a.id!==visible[i].id)) {
    finishWheel();stopRoll();cursor=index;
  }
  if(initialFocus && !searchView && !searchSelection && !pendingPlay && !gesture && !browsingActive && !lookup.classList.contains('open') && playingCard && !skipNow)cursor=index=visible.findIndex(a=>a.id===playingCard.id);
  if(leaving.length)browsing();
  const settle=leaving.length && beginShelfExit(leaving,centerRemoved);
  draw();
  if(settle)settle();
  follow();
}
function toggleFilter() {
  if(searchView){leaveResults();return;}
  if(isCatalog()){showSearch();return;}
  if(source==='files'){send('pickFiles');return;}
  searchSelection=null;
  mode = mode === 'all' ? 'favorites' : 'all';
  localStorage.setItem('scope', mode); $('options').hidden = true; browsing(); updateList(false);
}
function select(i) {
  if (!visible.length || albumHolds.size || window.compactShelf?.locksAlbums) return;
  finishWheel();browsing();
  const target=wrap(i,visible.length);
  if(visible[target].id!==searchSelection)searchSelection=null;
  rollTo(target,false);
}
const lookup=$('lookup'), query=$('albumQuery'), matches=$('albumMatches');
let searchIndex=[], results=[], activeResult=0, chosen=null;
let departure=null, arrival=null, searchView=null;
let onlineSearch=false;
const canLookup=()=>isCatalog() || (onlineSearch && ['apple','cloudmusic','qq','kugou'].includes(source));

let lookupSeq=0,preview=null,submitted=null,discPending=null;
const searchTitle=$('searchToggle').title;
function searchable(text){
  return (text||'').normalize('NFKD').toLowerCase().replace(/[\u0300-\u036f]/g,'').replace(/[^\p{L}\p{N}]+/gu,' ').trim();
}
function buildSearchIndex(albums=all){
  const entries=[],artists=new Map();
  for(const album of albums){
    const [altTitle,altArtist]=(album.linkKey||'').split('\n');
    function add(title,artistName,trackIndex,snippet=''){
      const artist=searchable(artistName);
      entries.push({album,title:searchable(title),artist,trackIndex,snippet,
        alias:trackIndex<0?searchable(altTitle):'',credit:artistName===album.artist?searchable(altArtist):''});
      if(!artist)return;
      if(!artists.has(artist))artists.set(artist,{name:artistName,albums:new Set()});
      artists.get(artist).albums.add(album);
    }
    add(album.title,album.artist,-1);
    album.tracks?.forEach((track,i)=>{
      if(track.title)add(track.title,track.artist||album.artist,i,track.snippet);
    });
  }
  entries.artists=artists;
  return entries;
}
function highlightResult(i,explicit=false){
  activeResult=i;
  if(explicit)chosen=results[i];
  Array.from(matches.children).forEach((row,n)=>row.setAttribute('aria-selected',String(n===i)));
  if(matches.children[i])query.setAttribute('aria-activedescendant',matches.children[i].id);
  else query.removeAttribute('aria-activedescendant');
}
function candidates(term,entries){
  const tokens=term.split(' '), top=[];
  for(const item of entries){
    const byTitle=tokens.every(word=>item.title.includes(word)||item.artist.includes(word)||item.alias?.includes(word)||item.credit?.includes(word));
    const line=item.snippet && searchable(item.snippet).includes(term);
    if(!byTitle && !line)continue;
    const score=item.title===term||item.alias===term?0:line?1:item.title.startsWith(term)||item.alias?.startsWith(term)?2:item.title.includes(term)||item.alias?.includes(term)?3:5;
    if(top.length>=4 && score>=top[3].score)continue;
    top.push({...item,score});top.sort((a,b)=>a.score-b.score || a.trackIndex-b.trackIndex);
    if(top.length>4)top.pop();
  }
  return top;
}
function renderResults(){
  if(!lookup.classList.contains('open')){clearSearchPanel();return;}
  const term=searchable(query.value);
  const remote=preview?.q===query.value.trim() && preview.data;
  results=[];matches.replaceChildren();
  if(term){
    const singers=[];
    if(remote)for(const artist of remote.artists||[]){
      singers.push({singer:artist,score:searchable(artist.name)===term?-1:3,remote:true});
    }
    for(const [key,artist] of searchIndex.artists||[]){
      if(!key.includes(term) || singers.some(s=>searchable(s.singer.name)===key))continue;
      singers.push({singer:artist,score:key===term?-1:4});
      if(singers.length>6 && singers.some(s=>s.score<0))break;
    }
    singers.sort((a,b)=>a.score-b.score);
    const local=candidates(term,searchIndex);
    if(!remote && searchView?.serial){
      const seen=new Set(local.map(x=>x.album.id+'|'+x.trackIndex));
      for(const hit of candidates(term,searchView.index)){
        if(!seen.has(hit.album.id+'|'+hit.trackIndex))local.push({...hit,onShelf:true});
      }
    }
    if(externalQueue() && media.available && playingCard){
      const line=(media.lyrics||'').split(/\r?\n/).find(line=>searchable(line).includes(term));
      if(line || searchable(media.title).includes(term))
        local.unshift({album:playingCard,trackIndex:-1,liveTitle:media.title,snippet:line,score:0});
    }
    const online=[];
    if(remote)for(const album of remote.albums||[]){
      if(album.storeId || album.clientMatch){
        const exact=searchable(album.title)===term || (album.clientMatch && searchable(album.title.split(/[（(\[]/)[0])===term);
        if(!album.tracks.length || exact)online.push({album,trackIndex:-1,remote:true,score:exact?0:3});
      }
      album.tracks.forEach((track,trackIndex)=>{
        const title=searchable(track.title),snippet=track.snippet;
        online.push({album,trackIndex,snippet,remote:true,score:title===term?0:snippet?1:title.includes(term)?2:4});
      });
    }
    // A title can be a stage name too. Check the artist credits on the
    // provider's leading tracks before prioritising an exact artist match.
    const singer=singers[0];
    const top=online.slice(0,6);
    const credited=top.some(x=>[x.album.artist,x.album.tracks[x.trackIndex]?.artist].some(name=>
      (name||'').split(/[,，、&/]/).some(part=>searchable(part)===term)));
    if(top[0]?.snippet && term.length>=5 && !credited)top[0].score=-0.5;
    const titleWins=singer?.remote && !credited && top.some(x=>x.score===0);
    const keys=new Set();
    results=(source==='apple'?[...local,...online]:[...online,...local]).sort((a,b)=>a.score-b.score).filter(item=>{
      const key=item.singer?'artist':JSON.stringify([item.album.id,item.trackIndex<0?'':item.album.tracks[item.trackIndex].id]);
      if(keys.has(key))return false;
      keys.add(key);return true;
    }).slice(0,4);
    if(singer){
      const rank=titleWins?1:results.filter(x=>x.score<singer.score).length;
      results.splice(Math.min(rank,3),0,singer);results.length=Math.min(4,results.length);
    }
    const line=online.find(x=>x.snippet);
    if(line && !results.some(x=>x.snippet)){
      results.splice(results[1]?.singer?2:1,0,line);
      results.splice(results[4]?.singer?3:4,1);
    }
  }
  results.forEach(({singer,album,trackIndex,snippet,liveTitle},i)=>{
    const track=album?.tracks?.[trackIndex];
    const row=document.createElement('div');
    row.setAttribute('role','option');row.id='album-match-'+i;row.dataset.index=String(i);
    const title=document.createElement('strong'),artist=document.createElement('small');
    title.textContent=liveTitle|| (singer?singer.name:track?'♪  '+track.title:album.title);
    artist.textContent=singer?ui.find.artist:track?[track.artist||album.artist,snippet?'“'+snippet+'”':album.title].filter(Boolean).join(' · '):album.artist;
    if(liveTitle && snippet)artist.textContent=snippet;
    if((results[i].remote || results[i].onShelf) && !isCatalog() && !(source==='apple' && album && appleLibraryAlbum(album)))artist.textContent=playerName(source)+' · '+artist.textContent;
    else if(source==='apple' && canLookup() && !singer)artist.textContent=ui.find.library+' · '+artist.textContent;
    if(track?.locked)artist.textContent=(window.catalogPlayer?.site?ui.account.web:ui.catalog.locked)+' · '+artist.textContent;
    row.title=artist.textContent;
    row.append(title,artist);matches.append(row);
  });
  // Retain the chosen song across imports and reordered library snapshots.
  // The same numeric index may now refer to a different track.
  const selected=chosen?results.findIndex(r=>{
    if(r.singer)return r.singer.name===chosen.singer?.name;
    if(r.album.id!==chosen.album?.id)return false;
    if(r.trackIndex<0 || chosen.trackIndex<0)return r.trackIndex===chosen.trackIndex;
    const before=chosen.album.tracks?.[chosen.trackIndex],after=r.album.tracks?.[r.trackIndex];
    return before?.id?before.id===after?.id:before?.title===after?.title && before?.artist===after?.artist;
  }):-1;
  chosen=selected<0?null:results[selected];
  highlightResult(Math.max(0,selected));
  $('searchPanel').hidden=!term;
  $('searchEmpty').hidden=!!term && results.length>0;
  $('searchEmpty').textContent=!term && searchView?ui.find.back:canLookup()?
    (remote?(remote.error?ui.netease.searchFailed:ui.netease.noResults):submitted?ui.catalog.loading:ui.find.global):ui.find.empty;
  query.setAttribute('aria-expanded',String(!!term && results.length>0));
  refreshBadges();
}
function showSearch(){
  if(lookup.classList.contains('open')){query.focus({preventScroll:true});return;}
  if(submitted?.singer){
    // Abandon just the in-flight query. The last committed shelf still owns
    // the native album references used for artwork and library changes.
    if(source==='apple')lookupHost('abort',++lookupSeq);
    preview=null;clearTimeout(noticeTimer);saveNoticeUntil=0;status();
  }
  browsing();$('options').hidden=true;window.catalogPlayer?.refreshFavorites?.();
  lookup.classList.add('open');$('searchToggle').setAttribute('aria-expanded','true');
  submitted=null;query.disabled=false;query.focus({preventScroll:true});
  if(searchView){query.value=searchView.q;query.select();
    if(searchView.data)preview={q:searchView.q,serial:searchView.serial,data:searchView.data};
  }
  renderResults();
}
function clearSearchPanel(){
  results=[];chosen=null;activeResult=0;matches.replaceChildren();
  $('searchPanel').hidden=true;$('searchEmpty').hidden=true;
  query.setAttribute('aria-expanded','false');query.removeAttribute('aria-activedescendant');
}
function hideSearch(){
  if(!lookup.classList.contains('open'))return;
  if(source==='apple' && submitted && !submitted.singer && !preview?.data){
    lookupHost('abort',++lookupSeq);preview=null;
  }
  if(!submitted?.singer)submitted=null;
  lookup.classList.remove('open');$('searchToggle').setAttribute('aria-expanded','false');
  query.disabled=true;query.value='';clearSearchPanel();browsing();
}
function searchEffect(reverse,change){
  finishWheel();stopRoll();arrival?.cancel();departure?.remove();
  const old=!reducedMotion.matches && covers.childElementCount?covers.cloneNode(true):null;
  const dx=reverse?-30:30;
  if(old){
    old.removeAttribute('id');old.className='outgoing-covers';old.inert=true;old.setAttribute('aria-hidden','true');
    stage.append(old);departure=old;
  }
  change();
  if(reducedMotion.matches)return;
  if(old){
    const exit=old.animate([{opacity:1,transform:'none'},{opacity:0,transform:'translateX('+(-dx)+'px) scale(.98)'}],{duration:175,easing:'ease-out',fill:'forwards'});
    exit.onfinish=()=>{old.remove();if(departure===old)departure=null;};
  }
  arrival=covers.animate([{opacity:0,transform:'translateX('+dx+'px) scale(.98)'},{opacity:1,transform:'none'}],
    {duration:255,easing:'cubic-bezier(.2,.78,.24,1)'});
}
function lookupHost(kind,id,value=''){
  send('lookup:'+source+':'+kind+':'+id+':'+encodeURIComponent(value));
}
function cancelLookup(){
  preview=submitted=chosen=null;
  if(discPending)endPending();
  if(canLookup())lookupHost('cancel',++lookupSeq);
}
function markView(){
  endSaveHold();
  lookup.classList.toggle('filtered',!!searchView);
  $('searchToggle').title=searchView?searchView.q+' · '+ui.find.back:searchTitle;
}
function leaveResults(){
  if(submitted?.singer){clearTimeout(noticeTimer);saveNoticeUntil=0;status();}
  cancelLookup();hideSearch();
  if(searchView){
    const {origin}=searchView;
    searchEffect(true,()=>{
      searchView=null;markView();searchSelection=origin;
      clearTimeout(noticeTimer);saveNoticeUntil=0;
      if(isCatalog() && !media.available)media.canPlay=!!all.length;
      status();
      updateList(true);
    });
  }
  stage.focus({preventScroll:true});browsing();
}
function showResults(albums,target,q,serial,trackIndex=-1){
  if(!albums.length)return;
  const origin=searchView?.origin ?? visible[index]?.id ?? null;
  submitted=null;hideSearch();stage.focus({preventScroll:true});browsing();
  if(discPending)endPending();
  const data=serial && preview?.serial===serial?preview.data:null;
  if(serial)lookupHost('use',serial);
  preview=null;
  searchEffect(false,()=>{
    searchView={origin,albums,q,serial,data,index:serial?buildSearchIndex(albums):[]};searchSelection=target.id;markView();
    updateList(true);
  });
  if(isCatalog() && !media.available){media.canPlay=true;status();}
  if(trackIndex>=0)startPlay(target,trackIndex);
  else if(!pendingPlay){clearTimeout(noticeTimer);saveNoticeUntil=0;status();}
}
const appleByStore=new Map(),appleByName=new Map(),appleByLocalId=new Map();
// A web cover is independent of library membership. IDs assigned by the
// library change when a release is re-added, but its store ID stays the same.
const appleArt=new Map(),providerArt=new Map(),brokenArt=new Map();
const providerAlbumIds={
  netease:/^ne-[1-9]\d{0,18}$/,qqweb:/^qq-(?:single-)?[a-zA-Z0-9]{5,32}$/,
  kgweb:/^kg-(?:[1-9]\d{0,18}|single-[a-fA-F0-9]{32})$/
};
function providerAlbumId(id){
  const provider=({cloudmusic:'netease',qq:'qqweb',kugou:'kgweb'})[source] || source;
  return providerAlbumIds[provider]?.test(id)?id:'';
}
function rememberProviderArt(id,url){
  if(!url || !providerAlbumId(id))return;
  if(providerArt.size>=300)providerArt.delete(providerArt.keys().next().value);
  providerArt.set(id,url);
}
let libraryArtSerial=0,libraryArtIds=new Set(),libraryArtUntil=0,libraryArtTimer;
const storeKey=a=>/^[1-9]\d{0,17}$/.test(a?.storeId)?String(a.storeId):'';
function appleArtKey(a){
  return storeKey(a) || (a?.id?'local:'+a.id+'\n'+albumKey(a):'');
}
function rememberAppleArt(a,url){
  const key=appleArtKey(a);
  if(!key || !url)return;
  if(appleArt.size>=400)appleArt.delete(appleArt.keys().next().value);
  appleArt.set(key,url);a.localArtwork=url;
}
function usableArt(url){
  if(!url)return '';
  const retry=brokenArt.get(url);
  if(!retry)return url;
  if(retry>Date.now())return '';
  brokenArt.delete(url);
  return url;
}
function fileArt(a){
  const url=a?.cover?'https://art.local/'+encodeURIComponent(a.cover):'';
  return usableArt(url);
}
function webArt(a){
  if(!a)return '';
  if(source==='apple')return usableArt(appleArt.get(appleArtKey(a))) || usableArt(a.localArtwork);
  const url=usableArt(a.localArtwork) || usableArt(providerArt.get(a.id)) || usableArt(a.lastGoodArt);
  if(url || source!=='files')return url;
  // An album can contain several usable embedded pictures.
  return a.tracks?.find(t=>usableArt(t.art))?.art || '';
}
function sleeveArt(a){return fileArt(a)||webArt(a);}
function artworkFailed(url){
  if(!usableArt(url))return;
  // Keep all visible failed URLs suppressed together to avoid retry loops.
  for(const [prior,until] of brokenArt)if(until<=Date.now())brokenArt.delete(prior);
  if(brokenArt.size>=128)brokenArt.delete(brokenArt.keys().next().value);
  brokenArt.set(url,Date.now()+30000);
  layoutDirty=true;draw();
  window.dispatchEvent(new Event('shelf-art-change'));
}
function resetShelfArtwork(){
  clearTimeout(libraryArtTimer);clearTimeout(appleArtTimer);
  libraryArtSerial++;libraryArtIds.clear();libraryArtUntil=0;
  appleArt.clear();providerArt.clear();brokenArt.clear();
}
const albumKey=a=>a.linkKey || [a.title,a.artist].map(v=>(v||'').normalize('NFKC').toLowerCase().replace(/\s+/g,'')).join('\n');
function indexAppleLibrary(){
  appleByStore.clear();appleByName.clear();appleByLocalId.clear();
  if(source!=='apple')return;
  const unique=(map,k,a)=>map.set(k,map.has(k)?null:a);
  for(const a of all){
    appleByLocalId.set(a.id,a);
    const url=webArt(a);
    if(url)a.localArtwork=url;
    if(a.storeId && a.storeId!=='0')unique(appleByStore,a.storeId,a);
    if(a.artist)unique(appleByName,albumKey(a),a);
  }
}
function appleLibraryAlbum(a){
  const exact=appleByLocalId.get(a.id)||appleByStore.get(a.storeId);
  if(exact || !a.artist)return exact;
  const match=appleByName.get(albumKey(a));
  // Two editions can have identical credits. Only use name matching for missing IDs.
  if(match?.storeId && match.storeId!=='0' && a.storeId && a.storeId!=='0')return;
  return match;
}
function linkedDiscs(albums){
  if(source!=='apple')return albums;
  return albums.map(previous=>{
    const a=previous.catalogItem||previous;
    const local=appleLibraryAlbum(a);
    const url=webArt(a);
    if(local && url)rememberAppleArt(local,url);
    const next=local?{...local,market:a.market,catalogItem:a}:a;
    const hit=previous.tracks?.[previous.hitIndex];
    if(hit && next!==previous){
      const n=next.tracks?.findIndex(t=>searchable(t.title)===searchable(hit.title));
      if(n>=0)next.hitIndex=n;
    }
    return next;
  });
}
function rebindAppleView(removed){
  if(source!=='apple'||!searchView)return;
  const old=searchView.albums;
  // Drop the deleted row before linking to the catalog. Keep the original
  // provider results untouched so a fresh search can find the record again.
  const remaining=removed.length?old.filter(a=>!removed.some(b=>sameDisc(a,b))):old;
  const updated=searchView.serial?linkedDiscs(remaining):remaining.map(a=>appleByLocalId.get(a.id)).filter(Boolean);
  const current=old.findIndex(a=>a.id===(searchSelection||visible[index]?.id));
  if(!updated.length){searchSelection=searchView.origin;searchView=null;markView();return;}
  const replacement=current>=0 && updated.find(item=>sameDisc(item,old[current]));
  if(replacement && replacement.id!==old[current].id)searchSelection=replacement.id;
  searchView.albums=updated;
  searchView.index=buildSearchIndex(updated);
}
function openArtist(singer,remote,local=singer.albums){
  const q=singer.name;
  if(!remote && (!canLookup() || (preview?.data && searchable(preview.q)===searchable(q)))){
    const albums=[...local];
    showResults(albums,albums[0],q);
    if(source==='files' && searchView)searchView.artistKey=searchable(q);
    return;
  }
  // Resolve a partial local suggestion by its full artist name. A song with
  // that same title must not win after an explicit artist selection.
  const serial=++lookupSeq;
  preview=null;
  submitted={q,serial,singer,local,resolving:!remote};
  hideSearch();stage.focus({preventScroll:true});notice(ui.catalog.loading);
  lookupHost(remote?'discs':'find',serial,remote?singer.key:q);
}
function artistFallback(request,error){
  submitted=null;
  if(request.local?.size){
    const albums=[...request.local];
    showResults(albums,albums[0],request.q);
  }else notice(error?ui.netease.searchFailed:ui.netease.noResults);
}
function chooseResult(i,explicit=true){
  const entry=results[i];
  if(!entry)return;
  const q=query.value.trim();
  if(entry.singer){
    openArtist(entry.singer,entry.remote);
    return;
  }
  const {album,trackIndex}=entry;
  if(entry.onShelf && searchView){
    const target=searchView.albums.find(a=>a.id===album.id);
    if(!target)return;
    if(trackIndex>=0)target.hitIndex=trackIndex;else delete target.hitIndex;
    searchSelection=target.id;searchView.q=q;searchView.data=null;
    hideSearch();stage.focus({preventScroll:true});markView();rollTo(visible.indexOf(target),false);
    return;
  }
  if(entry.remote){
    const albums=linkedDiscs(preview.data.albums);
    const target=albums[preview.data.albums.indexOf(album)];
    let hit=trackIndex;
    if(target!==album && hit>=0)hit=target.tracks?.findIndex(t=>searchable(t.title)===searchable(album.tracks[trackIndex].title))??-1;
    if(hit>=0)target.hitIndex=hit;
    showResults(albums,target,q,preview.serial,explicit && isCatalog()?hit:-1);
  }else{
    const inScope=source!=='apple'||mode==='all'||album.favorite;
    const albums=inScope && source==='apple' && mode==='favorites'?all.filter(a=>a.favorite):all;
    showResults(albums,album,q,null,album.tracks?.[trackIndex]?.browseOnly?-1:trackIndex);
  }
}
function findOnline(q){
  if(preview?.q===q)return;
  preview={q,serial:++lookupSeq};
  lookupHost('find',preview.serial,Array.from(q).slice(0,96).join(''));
}
function commitQuery(){
  const q=query.value.trim();
  if(!q){leaveResults();return;}
  if(isCatalog() && (!results.length || /^https?:/i.test(q)) && !/^\d{1,4}$/.test(q) && window.catalogPlayer.submit(false))return;
  if(chosen){
    results=[chosen];chooseResult(0);return;
  }
  // Local song and album hits win. A singer request still opens the discography.
  if(canLookup() && !preview?.data){
    const localHit=results.findIndex(x=>!x.singer && !x.remote && x.score<=3);
    const artist=results.find(x=>x.singer && x.score<0);
    if(localHit>=0 && (!artist || results[localHit].score===0)){chooseResult(localHit);return;}
    if(!artist && results.length && !results[0].singer){chooseResult(0);return;}
    findOnline(q);
    if(!preview.data){
      submitted={q,serial:preview.serial};
      $('searchEmpty').textContent=ui.catalog.loading;$('searchEmpty').hidden=false;
      return;
    }
    renderResults();
  }
  if(!results.length){if(preview?.data?.error)preview=null;return;}
  chooseResult(0,false);
}
widgetEvents.addEventListener('message',({data:x})=>{
  if(x.provider!==source || !canLookup())return;
  if(x.type==='libraryArt'){
    if(x.serial!==libraryArtSerial)return;
    let changed=false;
    for(const {storeId,id,url} of x.covers){
      if(!url)continue;
      if(source!=='apple'){
        if(!libraryArtIds.has(id) || !providerAlbumId(id))continue;
        // Give a refreshed URL one attempt even when the CDN reuses the path.
        brokenArt.delete(url);
        rememberProviderArt(id,url);changed=true;continue;
      }
      if(!libraryArtIds.has(storeId) || !appleByStore.has(storeId))continue;
      const item=appleByStore.get(storeId) || all.find(a=>storeKey(a)===storeId);
      if(!item)continue;
      rememberAppleArt(item,url);changed=true;
    }
    if(changed){layoutDirty=true;draw();}
    return;
  }
  if(x.type==='lookupArt'){
    const group=x.serial===searchView?.serial?searchView.albums:x.serial===preview?.serial?preview.data?.albums:null;
    if(!group)return;
    for(const cover of x.covers){
      const a=group.find(a=>a.id===cover.id||a.catalogItem?.id===cover.id);
      if(!a)continue;
      if(source==='apple')rememberAppleArt(a,cover.url);
      else a.localArtwork=cover.url;
      if(source==='apple' && a.catalogItem){
        a.catalogItem.localArtwork=cover.url;
        const local=appleByLocalId.get(a.id);
        if(local)rememberAppleArt(local,cover.url);
      }
    }
    if(group===searchView?.albums){layoutDirty=true;draw();}
    return;
  }
  if(x.type!=='lookup')return;
  if(x.kind==='tracks'){
    if(discPending?.serial!==x.serial)return;
    const {album,play}=discPending;cancelDisc();
    const info=x.albums?.find(a=>a.id===album.id);
    if(!info?.tracks?.length){endPending();notice(ui.netease.failed,null,4800);return;}
    album.tracks=info.tracks;
    if(info.localArtwork && !usableArt(album.localArtwork))album.localArtwork=info.localArtwork;
    layoutDirty=true;draw();
    play(album,0);return;
  }
  if(x.kind==='find' && submitted?.resolving && submitted.serial===x.serial){
    const match=x.artists?.find(a=>a.key && searchable(a.name)===searchable(submitted.q));
    if(match)openArtist(match,true,submitted.local);
    else artistFallback(submitted,x.error);
    return;
  }
  if(x.kind==='discs'){
    if(x.serial!==submitted?.serial || !submitted?.singer || submitted.resolving)return;
    if(!x.albums?.length){artistFallback(submitted,x.error);return;}
    const {q,singer}=submitted;submitted=null;
    const albums=linkedDiscs(x.albums.map(a=>({...a,artist:a.artist||singer.name,tracks:a.tracks||[]})));
    showResults(albums,albums[0],q,x.serial);return;
  }
  if(x.serial!==preview?.serial)return;
  preview.data=x;
  if(!lookup.classList.contains('open') || preview.q!==query.value.trim())return;
  renderResults();
  if(submitted?.serial===x.serial){submitted=null;commitQuery();}
});
function cancelDisc(){
  clearTimeout(discPending?.deadline);discPending=null;
}
function requestDisc(album,play){
  cancelDisc();
  const serial=++lookupSeq;
  discPending={album,play,serial,deadline:setTimeout(()=>{
    if(discPending?.serial!==serial)return;
    endPending();notice(ui.netease.failed,null,4800);
  },25000)};
  lookupHost('tracks',serial,album.discKey);
}
$('searchToggle').onclick=()=>lookup.classList.contains('open')?hideSearch():showSearch();
query.addEventListener('input',e=>{
  if(source==='apple' && submitted && !submitted.singer && !preview?.data)lookupHost('abort',++lookupSeq);
  submitted=chosen=null;
  const q=query.value.trim();
  if(q!==preview?.q)preview=null;
  renderResults();
  // Only an explicit submission or artist selection starts an online lookup.
});
$('searchForm').addEventListener('submit',e=>{e.preventDefault();commitQuery();});
query.addEventListener('keydown',e=>{
  if(e.isComposing || e.keyCode===229)return;
  if(e.key==='Escape'){e.preventDefault();leaveResults();return;}
  if(e.key==='Enter'){e.preventDefault();if(!e.repeat)commitQuery();return;}
  if(results.length && (e.key==='ArrowDown' || e.key==='ArrowUp')){
    e.preventDefault();highlightResult(wrap(activeResult+(e.key==='ArrowDown'?1:-1),results.length),true);
  }
});
matches.addEventListener('pointerdown',e=>e.preventDefault());
matches.addEventListener('click',e=>{
  const row=e.target.closest('[role=option]');
  if(!row)return;
  const i=Number(row.dataset.index);
  if(results[i]?.singer){chooseResult(i);return;}
  highlightResult(i,true);query.focus({preventScroll:true});
});
lookup.addEventListener('focusout',e=>{
  if(lookup.contains(e.relatedTarget))return;
  queueMicrotask(()=>{if(!lookup.contains(document.activeElement))hideSearch();});
});
window.addEventListener('blur',hideSearch);
document.addEventListener('pointerdown',e=>{if(!lookup.contains(e.target))hideSearch();});

function openSelected(selected=visible[index]) {
  if(!selected || window.compactShelf?.locksAlbums)return;
  if(selected.id.startsWith('am-')){
    const local=appleLibraryAlbum(selected);
    if(!local){notice(ui.find.visit);return;}
    selected=linkedDiscs([selected])[0];
  }
  if(externalQueue()){
    if(searchView?.serial){notice(ui.find.direct);return;}
    if(selected.id!==currentAlbum()?.id){notice(ui.localReplay);return;}
    if(media.playing || !media.canPlay)return;
  }
  browsing();
  startPlay(selected,selected.hitIndex??-1);
}
let appleArtTimer;
function requestShelfArtwork(center){
  clearTimeout(appleArtTimer);clearTimeout(libraryArtTimer);
  const view=searchView;
  if(!canLookup() || !visible.length)return;
  const provider=source,ids=[],missing=new Set();
  const add=a=>{
    if(!a || sleeveArt(a))return;
    if(provider!=='apple'){
      const key=providerAlbumId(a.id);
      if(key)missing.add(key);
      return;
    }
    const id=a.catalogItem?.id||a.id;
    if(view?.serial && id.startsWith('am-') && !a.catalogItem?.cover && !a.cover){
      if(!ids.includes(id))ids.push(id);
    }else{
      const key=storeKey(a);
      if(key && appleByStore.has(key))missing.add(key);
    }
  };
  add(visible[wrap(center,visible.length)]);
  if(window.compactShelf?.locksAlbums || window.bottomShelf?.active)add(currentAlbum());
  for(let n=1;n<=Math.min(radius,7);n++){
    add(visible[wrap(center-n,visible.length)]);add(visible[wrap(center+n,visible.length)]);
  }
  // Ignore intermediate frames while the shelf is moving. Keep this request
  // independent of search cancellation and the selected album.
  const keys=[...missing].slice(0,15);
  if(keys.length && (libraryArtUntil<=Date.now() || keys.some(id=>!libraryArtIds.has(id)))){
    libraryArtTimer=setTimeout(()=>{
      if(source!==provider || view!==searchView)return;
      libraryArtIds=new Set(keys);libraryArtUntil=Date.now()+60000;
      lookupHost('libraryArt',++libraryArtSerial,keys.join(','));
    },110);
  }
  if(provider!=='apple' || !view?.serial)return;
  const key=ids.join(',');
  if(!key || key===view.requestedArt)return;
  appleArtTimer=setTimeout(()=>{
    if(source!=='apple'||view!==searchView)return;
    view.requestedArt=key;
    lookupHost('art',view.serial,key);
  },80);
}
function draw() {
  const length=visible.length, center=Math.round(cursor), displayed=length?wrap(center,length):0, a=visible[displayed];
  if(!layoutDirty && center===previousCenter){paintCovers();return;}
  layoutDirty=false;previousCenter=center;
  requestShelfArtwork(center);
  $('filter').firstChild.textContent = source!=='apple' ? ui.catalog?.[source] || playerName(source) : mode === 'favorites' ? ui.favorites : ui.all;
  $('switch').textContent = mode === 'favorites' ? ui.showAll : ui.showFavorites;
  $('counter').textContent = length ? String(displayed + 1).padStart(2, '0') + ' / ' + length : '0 / 0';
  $('album').textContent = a ? a.title : !source?ui.noPlayers:source!=='apple'?ui.waitingPlayer:(mode === 'favorites' ? ui.noFavorites : ui.empty);
  $('artist').textContent = a ? a.artist || ui.unknown : !source?'':source!=='apple'?(media.hint || ui.localHint):(mode === 'favorites' ? ui.browseAll : ui.add);
  if(canLookup() && searchView?.serial && a?.tracks?.length && !a.discKey && (source!=='apple' || a.hitIndex!=null)){
    const hit=a.tracks[a.hitIndex??0];
    $('artist').textContent=[hit.artist,hit.title,hit.snippet].filter(Boolean).join(' · ');
  }
  if(a?.id.startsWith('am-'))$('artist').textContent+=' · '+ui.find.online+(a.market?' '+a.market.toUpperCase():'');
  if(isCatalog() && a?.tracks?.[a.hitIndex??0]?.locked)$('artist').textContent+=' · '+(window.catalogPlayer.site?ui.account.web:ui.catalog.locked);
  if(!a && isCatalog()){
    $('album').textContent=window.catalogPlayer.copy.empty;
    $('artist').textContent=window.catalogPlayer.copy.hint;
  }
  if(!a && source==='files'){
    $('album').textContent=window.filesPlayer.copy.empty;
    $('artist').textContent=window.filesPlayer.copy.hint;
  }
  $('album').title = $('album').textContent; $('artist').title = $('artist').textContent;
  const keep = new Set();posed=[];
  const left=Math.min(radius,Math.floor((length-1)/2)),right=Math.min(radius,length-1-left);
  for (let offset = -left; length && offset <= right; offset++) {
    const position = wrap(center+offset,length), item = visible[position];
    keep.add(item.id);
    let card = nodes.get(item.id);
    if (!card) {
      card = document.createElement('button'); card.className = 'cover'; card.tabIndex = -1; card.dataset.id=item.id;
      card.setAttribute('aria-label',item.title + ' · ' + (item.artist || ''));
      const fallback = document.createElement('span'); fallback.textContent = '♪'; card.append(fallback);
      card.onclick = () => {
        if (suppressClick) return;
        const selected = visible.findIndex(x => x.id === item.id);
        if (selected>=0 && selected !== index) select(selected);
      };
      card.ondblclick = e => {
        if(suppressClick)return;
        e.preventDefault();openSelected(visible.find(a=>a.id===item.id));
      };
      if(item.id.startsWith('am-')){
        card.classList.add('catalog-only');
        let hue=0;for(const digit of item.storeId)hue=(hue*31+Number(digit))%360;
        card.style.setProperty('--hue',hue);
        fallback.replaceChildren();
        for(const [tag,text] of [['small',item.artist],['strong',item.title],['small',item.year||'Apple Music']]){
          const piece=document.createElement(tag);piece.textContent=text;fallback.append(piece);
        }
      }
      nodes.set(item.id,card); covers.append(card);
    }
    setSearchBadge(card,searchView && item);
    if(isCatalog() && item.tracks?.length)card.title=item.tracks[item.hitIndex??0].title+' · '+(item.artist || '');
    const artwork=sleeveArt(item) || (item.id===playingCard?.id && usableArt(media.artwork)) || '';
    if (artwork !== (card.dataset.cover || '')) {
      const old=card.querySelector('img');
      // After a library refresh a new local file may still be empty. Keep
      // this release's decoded web cover in place until the file is ready.
      const keepWeb=source==='apple' && old?.naturalWidth && !!fileArt(item) && old.src===webArt(item);
      if(old && !keepWeb)old.remove();
      card.dataset.cover = artwork;
      if (artwork) {
        const img = new Image(); img.alt = ''; img.draggable = false;img.decoding='async';
        img.style.position='relative';img.referrerPolicy='no-referrer';
        const provider=source,local=artwork.startsWith('https://art.local/');
        const valid=()=>card.isConnected && source===provider && card.dataset.cover===artwork;
        if(provider==='apple' || isCatalog())img.crossOrigin='anonymous';
        img.fetchPriority=offset===0?'high':'low';
        img.onload=()=>{
          if(!valid())return;
          if(keepWeb)old.replaceWith(img);
          if(!local && provider==='apple')img.classList.add('web-art-ready');
          if(provider!=='apple')rememberProviderArt(item.id,artwork);
          if(externalQueue() && item.temporary)item.lastGoodArt=artwork;
          if(!img.dataset.nativeOnly)window.shelfRenderer?.prime();
        };
        img.onerror=()=>{
          if(!valid())return;
          if(!local && img.hasAttribute('crossorigin')){
            img.removeAttribute('crossorigin');img.dataset.nativeOnly='1';img.src=artwork;return;
          }
          img.remove();
          if(keepWeb)card.dataset.cover=old.src;
          else delete card.dataset.cover;
          artworkFailed(artwork);
        };
        img.src = artwork;
        if(!keepWeb)card.append(img);
      }
    }
    posed.push({card,position:center+offset});
  }
  for (const [id,node] of nodes) if (!keep.has(id)) { node.remove(); nodes.delete(id); }
  paintCovers();
}
function paintCovers(){
  for(const pose of posed){
    const position=pose.position;
    const delta=position-cursor, distance=Math.abs(delta), side=Math.sign(delta);
    const turn=Math.min(1,distance), outer=Math.max(0,distance-1);
    const x=side*coverSize*(.77*turn+.34*outer);
    const scale=Math.max(.68,1-.13*turn-.04*outer);
    const tilt=-side*55*turn*(2-turn);
    pose.distance=distance;pose.x=x;pose.scale=scale;pose.tilt=tilt;
  }
  const renderer=window.shelfRenderer;
  if(renderer?.paint(posed))return;
  if(!motion)renderer?.prime();
  if(!renderer?.restore())placeCoverButtons();
}
// Keep just the departing buttons for the exit. The new layout is already
// live and hit-testable; subsequent input can interrupt the move immediately.
const shelfExits=new Map();
function finishShelfExit(){
  for(const [animation,cleanup] of shelfExits){
    animation.cancel();cleanup();
  }
}
function moveSleeve(card,frames,timing,remove=false){
  const animation=card.animate(frames,timing);
  const cleanup=()=>{
    shelfExits.delete(animation);
    if(remove)card.remove();
  };
  shelfExits.set(animation,cleanup);
  animation.onfinish=animation.oncancel=cleanup;
}
// The departing face keeps its own perspective, so the same effect works
// on tilted sleeves. Sampling with drawImage also works for opaque CDN images
// without reading their pixels or making a second network request.
function dissolveSleeve(card,side){
  const photo=card.querySelector('img'),hasPhoto=photo?.complete && photo.naturalWidth>0;
  const grid=Math.max(64,Math.min(96,Math.round(coverSize*.60)));
  const cell=Math.min(4,Math.max(2,Math.ceil(coverSize*devicePixelRatio/grid)));
  const size=grid*cell,pad=Math.round(size*.5),top=Math.round(size*.36);
  const layer=(w,h)=>{
    const canvas=document.createElement('canvas');
    canvas.width=w;canvas.height=h;
    return canvas.getContext('2d');
  };
  const face=layer(size,size),solid=layer(size,size),dust=layer(size+2*pad,size+2*top);
  if(!face || !solid || !dust)return false;
  face.beginPath();
  face.roundRect(0,0,size,size,6*size/coverSize);
  face.clip();
  if(hasPhoto){
    const edge=Math.min(photo.naturalWidth,photo.naturalHeight);
    face.drawImage(photo,(photo.naturalWidth-edge)/2,(photo.naturalHeight-edge)/2,edge,edge,0,0,size,size);
  }else{
    const paper=face.createLinearGradient(0,0,size,size);
    paper.addColorStop(0,'#e6e6ea');paper.addColorStop(1,'#d2d3d6');
    face.fillStyle=paper;face.fillRect(0,0,size,size);
    face.fillStyle='#97979d';face.textAlign='center';face.textBaseline='middle';
    face.font=(36*size/coverSize)+'px Georgia,serif';face.fillText('♪',size/2,size/2);
  }
  solid.drawImage(face.canvas,0,0);
  const canvas=dust.canvas;
  canvas.className='sleeve-dust';
  dust.translate(pad,top);
  dust.drawImage(face.canvas,0,0);

  // A ragged diagonal edge eats into the image. Cut each cell out once;
  // keep only the larger grains airborne, with a shared curl in each row.
  const wind=side>0?-1:1,steps=80,front=Array.from({length:steps},()=>[]);
  const random=Math.random;
  for(let j=0;j<grid;j++){
    const v=(j+.5)/grid,eddy=Math.sin(v*15)*.048;
    for(let i=0;i<grid;i++){
      const u=wind>0?1-(i+.5)/grid:(i+.5)/grid;
      const ripple=.043*Math.sin(v*10+u*5)+.024*Math.sin(v*27-u*12);
      const cut=.065+.49*(.78*u+.22*v)+ripple+.134*(random()-.5);
      const tick=Math.max(0,Math.min(steps-1,Math.round(cut*steps/.62)));
      const x=i*cell,y=j*cell;
      const grain=random()<.45?{
        birth:tick*.62/steps,life:.20+.18*random(),radius:cell*(.55+.68*random()),
        dx:wind*size*(.11+.34*random()),dy:size*(eddy-.056+.17*(random()-.5)),
        curl:size*(.025+.026*random()),phase:v*12+u*5+random()*.8
      }:null;
      front[tick].push({x,y,grain});
    }
  }
  card.classList.add('dissolving');
  card.append(canvas);
  const duration=hasPhoto?760:550,start=performance.now(),active=[];
  let frameId=0,next=0;
  const animation={cancel:()=>cancelAnimationFrame(frameId)};
  const cleanup=()=>{shelfExits.delete(animation);card.remove();};
  shelfExits.set(animation,cleanup);
  function scatter(now){
    const progress=Math.max(0,(now-start)/duration);
    if(progress>=1 || !card.isConnected){cleanup();return;}
    while(next<steps && next<=progress*steps/.62){
      for(const tile of front[next]){
        solid.clearRect(tile.x,tile.y,cell,cell);
        if(tile.grain)active.push(tile);
      }
      next++;
    }
    dust.clearRect(-pad,-top,canvas.width,canvas.height);
    dust.globalAlpha=1;
    if(next<steps)dust.drawImage(solid.canvas,0,0);
    let keep=0;
    for(const tile of active){
      const g=tile.grain,t=(progress-g.birth)/g.life;
      if(t>=1)continue;
      active[keep++]=tile;
      const bend=4*t*(1-t),r=g.radius*(1-.77*t);
      const x=tile.x+g.dx*t*(.52+.48*t);
      const y=tile.y+g.dy*t-g.curl*bend*Math.sin(g.phase+t*3.8);
      dust.globalAlpha=(1-t)*(1-.32*t);
      dust.drawImage(face.canvas,tile.x,tile.y,cell,cell,x,y,r,r);
    }
    active.length=keep;
    frameId=requestAnimationFrame(scatter);
  }
  frameId=requestAnimationFrame(scatter);
  return true;
}
function beginShelfExit(leaving,centerRemoved){
  if(reducedMotion.matches || document.hidden || gesture || window.compactShelf?.locksAlbums || window.bottomShelf?.active)return;
  const previous=new Map(posed.map(p=>[p.card,{x:p.x,transform:p.card.style.transform}]));
  let animated=false;
  for(const item of leaving){
    const card=nodes.get(item.id);
    if(!card)continue;
    animated=true;
    nodes.delete(item.id);
    if(card===document.activeElement)stage.focus({preventScroll:true});
    card.inert=true;card.setAttribute('aria-hidden','true');delete card.dataset.id;
    if(card.classList.contains('saved-album')){
      card.classList.remove('saved-album','badge-in');
      card.classList.add('badge-out');
    }
    const side=Math.sign(previous.get(card)?.x || 0);
    if(!side)card.style.zIndex='1001';
    let started=false;
    try{started=dissolveSleeve(card,side);}catch{/* Canvas resources unavailable. */}
    if(!started)moveSleeve(card,[{opacity:1},{opacity:0}],{duration:210,easing:'ease-out',fill:'forwards'},true);
  }
  if(!animated)return;
  const caption=$('album').parentElement;
  if(centerRemoved){
    const previousLabel=caption.cloneNode(true);
    for(const el of previousLabel.querySelectorAll('[id]'))el.removeAttribute('id');
    previousLabel.classList.add('outgoing-caption');
    previousLabel.setAttribute('aria-hidden','true');
    caption.after(previousLabel);
    moveSleeve(previousLabel,[{opacity:1},{opacity:0,transform:'translateY(-2px)'}],
      {duration:180,easing:'ease-in',fill:'forwards'},true);
  }
  return ()=>{
    if(centerRemoved){
      moveSleeve(caption,[{opacity:0,transform:'translateY(3px)'},{opacity:1,transform:'none'}],
        {delay:190,duration:230,easing:'ease-out',fill:'backwards'});
    }
    for(const {card,x} of posed){
      const before=previous.get(card),after=card.style.transform;
      if(before?.transform===after)continue;
      // A wrapped sleeve must not travel across the face of the stack.
      const from=before && before.x*x>=0?{transform:before.transform}:{opacity:0};
      moveSleeve(card,[from,{transform:after,opacity:1}],
        {delay:222,duration:405,easing:'cubic-bezier(.24,.72,.25,1)',fill:'backwards'});
    }
  };
}
function placeCoverButtons(){
  for(const {card,distance,x,scale,tilt} of posed){
    card.style.transform='translate(-50%,-50%) translateX('+x+'px) scale('+scale+') rotateY('+tilt+'deg)';
    card.style.zIndex=String(1000-Math.round(distance*2));
  }
}
function step(amount) { if (visible.length>1) select(index + amount); }
$('prev').onclick = () => albumCommand('previousTrack');
$('next').onclick = () => albumCommand('nextTrack');
const nextRepeatCommand = {off:'repeatAlbum', album:'repeatOne', one:'repeatOff'};
repeatButton.onclick = () => albumCommand(nextRepeatCommand[media.repeatMode || 'off']);
$('transport').onclick = () => {
  const selected=visible[index];
  if(source==='apple' && searchView && !media.playing && selected && selected.id!==media.albumId &&
     appleLibraryAlbum(selected)){openSelected(selected);return;}
  if(media.playing){
    if(driveSoundEnabled)driveSound.unlock();
    endPending();send('toggle');
  }else startPlay(null);
};
$('filter').onclick = $('switch').onclick = toggleFilter;
$('menu').onclick = () => { $('options').hidden = !$('options').hidden; browsing(); };
const soundSwitch=$('driveSoundSwitch');
soundSwitch.setAttribute('aria-checked',String(driveSoundEnabled));
soundSwitch.onclick=()=>{
  driveSoundEnabled=!driveSoundEnabled;
  soundSwitch.setAttribute('aria-checked',String(driveSoundEnabled));
  localStorage.setItem('driveSoundEnabled',String(driveSoundEnabled));
  if(!driveSoundEnabled)driveSound.stop();
  else if(pendingPlay)driveSound.start();
};
$('pin').onclick = () => send('pin');
function requestWidth(mode){
  $('options').hidden=true;
  if(window.compactShelf?.leaveForWidth(mode))return;
  send('size:'+mode+(reducedMotion.matches?':instant':''));
  browsing();
}
// Drive the Windows clip and the layout from the same set of rendered frames.
// The browser paints the silhouette, both fades, and the controls together.
let widthPlanId=0,widthFrameRequest=0,paintedFrame=null;
const shelfSurface=document.querySelector('main');
function paintShelfFrame(left,right){
  const ratio=devicePixelRatio,width=right-left;
  if(!paintedFrame)shelfSurface.style.marginLeft='0px';
  if(!paintedFrame || paintedFrame.width!==width || paintedFrame.ratio!==ratio)
    document.documentElement.style.setProperty('--shelf-width',(width/ratio)+'px');
  // Horizontal motion never invalidates inherited layout variables.
  if(!paintedFrame || paintedFrame.left!==left || paintedFrame.ratio!==ratio)
    shelfSurface.style.translate=(left/ratio)+'px 0';
  paintedFrame={left,right,width,ratio};
}
function animateWidth(plan){
  cancelAnimationFrame(widthFrameRequest);
  widthPlanId=plan.id;
  const from=paintedFrame || {left:plan.startLeft,right:plan.startRight};
  const start=performance.now();
  let finalFrames=0;
  function render(now){
    const t=Math.max(0,Math.min(1,(now-start)/plan.duration)),p=t*t*(3-2*t);
    const left=Math.round(from.left+(plan.endLeft-from.left)*p);
    // Opposite tie breaks preserve the midpoint of two mirrored pixel edges.
    const right=-Math.round(-(from.right+(plan.endRight-from.right)*p));
    paintShelfFrame(left,right);
    // Leave the terminal rectangle on screen before restoring the native input region.
    if(t===1)finalFrames++;
    if(t<1 || finalFrames>=3)send('widthFrame:'+plan.id+':'+left+':'+right+':'+(finalFrames>=3?'done':'moving'));
    if(finalFrames<3)widthFrameRequest=requestAnimationFrame(render);
  }
  widthFrameRequest=requestAnimationFrame(render);
}
const sizeButtons=Array.from(document.querySelectorAll('[data-size]'));
for(const button of sizeButtons)button.onclick=()=>requestWidth(button.dataset.size);
const sizeHandle=$('sizeHandle');
function cycleWidth(){
  const current=document.body.dataset.mode || 'classic';
  const next=sizeButtons[(sizeButtons.findIndex(button=>button.dataset.size===current)+1)%sizeButtons.length];
  requestWidth(next.dataset.size);
}
$('lyrics').onclick=()=>{
  $('options').hidden=true;
  if(window.compactShelf?.openLyrics())return;
  send(reducedMotion.matches?'lyrics:instant':'lyrics');
};
$('close').onclick = () => send('close');
$('refresh').onclick = () => { $('options').hidden = true; browsing(); send('reload'); };
document.addEventListener('pointerdown',e => {if (!$('options').hidden && !e.target.closest('#options,#menu')) { $('options').hidden=true; browsing(); }});
function scroll(e) {
  e.preventDefault();
  if(visible.length<2 || albumHolds.size || window.compactShelf?.locksAlbums)return;
  searchSelection=null;
  browsing();
  const delta=Math.abs(e.deltaX)>Math.abs(e.deltaY) ? e.deltaX : e.deltaY;
  const amount=Math.max(-3,Math.min(3,delta*(e.deltaMode===1?32:e.deltaMode===2?100:1)/100));
  const now=performance.now(), gap=now-wheelTime;
  const dest=wheelActive && motion ? motion.to : cursor;
  wheelSpeed=wheelActive && gap<100 ? .55*wheelSpeed+.45*amount/Math.max(8,gap) : 0;
  wheelTime=now;wheelActive=true;
  glideTo(dest+amount,26,false);
  clearTimeout(wheelRest);
  wheelRest=setTimeout(settleWheel,85);
}
function settleWheel(){
  if(albumHolds.size || !wheelActive)return;
  const tail=Math.max(-.65,Math.min(.65,wheelSpeed*32));
  const target=Math.round((motion?.to??cursor)+tail);
  finishWheel();glideTo(target,18,true);
}
// A right hold is a single transaction. Release, departure, or a source change
// aborts the gesture. The native host checks the requested direction again.
function setSearchBadge(node,album,receipt){
  const label=inAccount(album)?(source==='apple'?ui.save.inLibrary:ui.save.saved):'';
  // Animate only a confirmed change from a hold. Scrolling, new search
  // results and recurring account snapshots must not replay the animation.
  const changePending=album && source==='apple' && [...pendingSaves.values()].find(p=>sameDisc(p.album,album));
  // A remapped catalog card can be a new DOM element with no prior CSS state.
  if((node.classList.contains('saved-album')!==!!label ||
      (changePending && !changePending.animated && changePending.desired===!!label)) && node.classList.contains('cover')){
    node.classList.remove('badge-in','badge-out');
    if(album && !reducedMotion.matches && (receipt || pendingSaves.size)){
      const change=receipt && sameDisc(receipt.album,album)?receipt:
        [...pendingSaves.values()].find(p=>sameDisc(p.album,album));
      if(change && !change.animated && change.desired===!!label){
        change.animated=true;
        window.shelfRenderer?.restore();
        node.classList.add(label?'badge-in':'badge-out');
      }
    }
  }
  node.classList.toggle('saved-album',!!label);
  if(label){
    if(node.getAttribute('aria-description')!==label)node.setAttribute('aria-description',label);
  }else if(node.hasAttribute('aria-description'))node.removeAttribute('aria-description');
}
for(const type of ['animationend','animationcancel']){
  covers.addEventListener(type,e=>{
    if(e.animationName==='corner-in')e.target.classList.remove('badge-in');
    if(e.animationName==='corner-out')e.target.classList.remove('badge-out');
  });
}
let savedAlbums=new Set(),saveHold=null,saveSequence=0;
function inAccount(album){
  if(!album)return false;
  if(source==='apple'){
    return !!appleLibraryAlbum(album) || (!!album.storeId && album.storeId!=='0' && appleByStore.has(album.storeId));
  }
  return savedAlbums.has(album.id);
}
function refreshBadges(receipt){
  for(const [i,row] of Array.from(matches.children).entries()){
    const entry=results[i];
    setSearchBadge(row,lookup.classList.contains('open') && !entry?.singer && entry?.album);
  }
  const show=!!searchView && !window.compactShelf?.locksAlbums && !window.bottomShelf?.active;
  for(const card of nodes.values()){
    const a=show && visible.find(v=>v.id===card.dataset.id);
    setSearchBadge(card,a,receipt);
  }
}
function endSaveHold(commit=false){
  const h=saveHold;
  if(!h)return;
  saveHold=null;
  clearTimeout(h.timer);
  const valid=commit && h.provider===source && h.card.isConnected && h.card.dataset.id===h.album.id &&
    h.before===inAccount(h.album) && !document.hidden;
  h.ring.remove();
  if(h.card.hasPointerCapture(h.pointer))h.card.releasePointerCapture(h.pointer);
  if(h.grow){
    const transform=getComputedStyle(h.card).transform;
    h.grow.cancel();
    h.card.animate([{transform},{transform:h.base}],{duration:175,easing:'ease-out'});
  }
  releaseAlbums('save');
  if(!valid){saveNoticeUntil=0;status();return;}
  if(onlineSearch && ['cloudmusic','qq','kugou'].includes(source)){
    notice(ui.save.direct);return;
  }
  if(!onlineSearch || !['apple','netease','qqweb','kgweb'].includes(source) || h.album.temporary || /^(qq|kg)-single-/.test(h.album.id)){
    notice(ui.save.unsupported);return;
  }
  if(isCatalog() && !window.catalogPlayer?.site){notice(ui.save.login);return;}
  const linked=source==='apple' && appleLibraryAlbum(h.album);
  if(source==='apple' && h.before){
    if(!linked || !linked.artist || appleByName.get(albumKey(linked))!==linked ||
        (linked.storeId && linked.storeId!=='0' && appleByStore.get(linked.storeId)!==linked)){
      notice(ui.save.ambiguous);return;
    }
    askLibraryRemoval(linked,h.card);
    return;
  }
  submitAlbumChange(h.album,!h.before);
}
function scheduleSaveTimeout(request){
  clearTimeout(request.timeout);
  request.timeout=setTimeout(()=>{
    const entry=finishSave(request.serial);
    if(entry)notice(entry.provider==='apple'?ui.save.libraryUnconfirmed:ui.save.unconfirmed,entry.album);
  },45000);
}
function submitAlbumChange(album,desired){
  const serial=++saveSequence;
  savePending={serial,album,provider:source,desired,view:searchView};
  scheduleSaveTimeout(savePending);
  pendingSaves.set(serial,savePending);
  notice(ui.save.checking,album);
  const operation=desired?'add':source==='apple'?'removeConfirmed':'remove';
  send('albumSave:'+source+':'+serial+':'+operation+':'+album.id);
}
let removal=null;
function alignRemoval(){
  if(!removal)return;
  const r=shelfSurface.getBoundingClientRect(),style=removal.dialog.style;
  style.left=(r.left+r.width/2)+'px';style.top=(r.top+r.height/2)+'px';
}
function closeRemoval(restore=true){
  if(!removal)return;
  const {dialog,card}=removal;removal=null;
  dialog.close();dialog.remove();
  clearTimeout(noticeTimer);saveNoticeUntil=0;status();
  if(restore)(card.isConnected?card:stage).focus({preventScroll:true});
}
function currentRemovalTarget(){
  if(!removal || source!=='apple' || !onlineSearch)return;
  const {album}=removal;
  const current=appleByLocalId.get(album.id);
  if(!current || current.storeId!==album.storeId || albumKey(current)!==albumKey(album) ||
      appleByName.get(albumKey(current))!==current)return;
  if(current.storeId && current.storeId!=='0' && appleByStore.get(current.storeId)!==current)return;
  return current;
}
function askLibraryRemoval(album,card){
  if(removal)return;
  const dialog=document.createElement('dialog');
  dialog.id='libraryRemoval';
  dialog.setAttribute('aria-labelledby','removalTitle removalRecord');
  dialog.setAttribute('aria-describedby','removalNote');
  dialog.innerHTML='<section><h2 id="removalTitle"></h2><strong id="removalRecord"></strong><p id="removalNote"></p>'+
    '<div><button type="button" id="removalCancel" autofocus></button><button type="button" id="removalConfirm"></button></div></section>';
  document.body.append(dialog);
  $('removalTitle').textContent=ui.save.removeTitle;
  $('removalRecord').textContent=album.title+' · '+album.artist;
  $('removalRecord').title=$('removalRecord').textContent;
  $('removalNote').textContent=ui.save.removeWarning;
  $('removalCancel').textContent=ui.save.cancel;
  $('removalConfirm').textContent=ui.save.confirm;
  removal={dialog,album,card};
  $('removalCancel').onclick=()=>closeRemoval();
  dialog.oncancel=e=>{e.preventDefault();closeRemoval();};
  dialog.onclick=e=>{if(e.target===dialog)closeRemoval();};
  $('removalConfirm').onclick=()=>{
    if(removal?.dialog!==dialog)return;
    const current=currentRemovalTarget();
    closeRemoval();
    if(!current){notice(ui.save.libraryChanged);return;}
    submitAlbumChange(current,false);
  };
  clearTimeout(noticeTimer);saveNoticeUntil=0;status();
  alignRemoval();dialog.showModal();$('removalCancel').focus({preventScroll:true});
}
window.addEventListener('resize',alignRemoval);
window.addEventListener('blur',()=>closeRemoval(false));
stage.addEventListener('contextmenu',e=>{if(e.target.closest('.cover') || saveHold)e.preventDefault();});
stage.addEventListener('pointerdown',e=>{
  if(e.button!==2 || removal || gesture || pointerId!=null || saveHold || albumHolds.size || window.compactShelf?.locksAlbums || window.bottomShelf?.active)return;
  window.shelfRenderer?.restore();
  const card=e.target.closest('.cover')||document.elementFromPoint(e.clientX,e.clientY)?.closest('.cover');
  const album=card && visible.find(x=>x.id===card.dataset.id);
  if(!album)return;
  e.preventDefault();
  if(approvalSerial!==null){reviewApproval();return;}
  if(savePending && (source!=='apple' || pendingSaves.size>=4 || [...pendingSaves.values()].some(p=>sameDisc(p.album,album)))){
    notice(ui.save.busy||ui.save.checking);return;
  }
  finishWheel();browsing();stopRoll();holdAlbums('save');
  const before=inAccount(album);
  const ring=document.createElementNS('http://www.w3.org/2000/svg','svg');
  ring.setAttribute('viewBox','0 0 100 100');ring.setAttribute('aria-hidden','true');
  ring.classList.add('hold-ring');if(before)ring.classList.add('removing');
  const rect=document.createElementNS(ring.namespaceURI,'rect');
  for(const [k,v] of Object.entries({x:1,y:1,width:98,height:98,rx:3,pathLength:1}))rect.setAttribute(k,v);
  ring.append(rect);card.append(ring);
  const base=card.style.transform;
  const grow=reducedMotion.matches?null:card.animate([{transform:base},{transform:base+' scale(1.015)'}],
    {duration:1450,easing:'cubic-bezier(.18,.65,.28,1)',fill:'forwards'});
  if(!reducedMotion.matches)rect.animate([{strokeDashoffset:before?-1:1},{strokeDashoffset:0}],{duration:1500,fill:'forwards'});
  const h=saveHold={card,album,before,ring,base,grow,pointer:e.pointerId,provider:source,started:e.timeStamp};
  card.setPointerCapture(e.pointerId);
  notice(source==='apple'?(before?ui.save.libraryRemove:ui.save.libraryAdd):(before?ui.save.remove:ui.save.add));
  h.timer=setTimeout(()=>{if(h===saveHold)endSaveHold(true);},1500);
});
window.addEventListener('pointermove',e=>{
  if(!saveHold || e.pointerId!==saveHold.pointer)return;
  if(!(e.buttons&2) || document.elementFromPoint(e.clientX,e.clientY)?.closest('.cover')!==saveHold.card)endSaveHold();
});
// Disabling the search input blurs that element, not the window. A capture
// listener for blur would cancel the hold that dismissed the search panel.
window.addEventListener('blur',()=>endSaveHold());
for(const type of ['pointerup','pointercancel','lostpointercapture']){
  window.addEventListener(type,e=>{
    const h=saveHold;
    if(!h || e.pointerId!==h.pointer)return;
    endSaveHold(type==='pointerup' && e.button===2 && e.timeStamp-h.started>=1500 &&
      document.elementFromPoint(e.clientX,e.clientY)?.closest('.cover')===h.card);
  },true);
}
document.addEventListener('visibilitychange',()=>{if(document.hidden){endSaveHold();finishShelfExit();}});
reducedMotion.addEventListener('change',()=>{if(reducedMotion.matches)finishShelfExit();});
function resetSaves(){
  endSaveHold();
  for(const p of pendingSaves.values())clearTimeout(p.timeout);
  pendingSaves.clear();savePending=null;savedAlbums.clear();
  if(approvalSerial!==null)showApproval(null);
  clearTimeout(noticeTimer);saveNoticeUntil=0;
}
widgetEvents.addEventListener('message',({data:x})=>{
  if(x.type==='source'){
    checkAppleProgress=!!x.checkAppleProgress;
    closeRemoval(false);resetSaves();
  }else if(x.type==='viewport' && removal){
    requestAnimationFrame(alignRemoval);
  }else if(x.type==='libraryApproval' && source==='apple' && x.provider===source){
    const entry=pendingSaves.get(x.serial);
    if(!entry && x.serial!==0)return;
    if(x.waiting===false){
      if(x.serial!==approvalSerial)return;
      if(entry)scheduleSaveTimeout(entry);
      showApproval(null);
    }else{
      if(entry)clearTimeout(entry.timeout);
      showApproval(x.serial);
    }
  }else if(x.type==='cloudLists' && source===x.provider && !x.error){
    if(!x.signedIn || x.accountChanged){
      resetSaves();if(discPending)endPending();status();
    }else if(!x.more)savedAlbums.clear();
    if(x.signedIn)for(const item of x.lists||[]){
      if(item.album)savedAlbums.add((source==='qqweb'?'qq-':source==='netease'?'ne-':'kg-')+item.id);
    }
    refreshBadges();
  }else if(x.type==='albumSaved' && x.provider===source && pendingSaves.has(x.serial)){
    const receipt=finishSave(x.serial);
    const {album,desired}=receipt;
    if(source==='apple'){
      // The host sends a refreshed library before the receipt. Never turn
      // a response into a fake favorite or a persistent local green mark.
      const actual=inAccount(album);
      const confirmed=typeof x.saved==='boolean' && x.saved===desired && actual===desired;
      refreshBadges(receipt);
      notice(confirmed?(desired?ui.save.inLibrary:ui.save.fromLibrary):
        ui.save[x.error]||ui.save.libraryUnconfirmed,album);
      return;
    }
    if(typeof x.saved!=='boolean'){notice(ui.save[x.error]||ui.save.unconfirmed,album);return;}
    if(x.saved)savedAlbums.add(album.id);else savedAlbums.delete(album.id);
    window.catalogPlayer?.albumChanged?.(album,x.saved);
    refreshBadges(receipt);
    notice(x.saved!==desired?ui.save.changed:x.saved?ui.save.saved:ui.save.removed,album);
  }
});

stage.addEventListener('wheel',scroll,{passive:false});
let startY=0, direction=null, pulledCard=null, pressedCover=null;
for(const type of ['click','dblclick']){
  stage.addEventListener(type,e=>{
    if(suppressClick || !pressedCover || !pressedCover.isConnected || e.target.closest('.cover'))return;
    if(type==='click')pressedCover.click();
    else pressedCover.dispatchEvent(new MouseEvent('dblclick',{cancelable:true}));
  });
}
let startX=null, dragOrigin=0, dragTarget=0, dragSpeed=0, dragTime=0, pointerId=null;
stage.addEventListener('pointerdown',e=>{
  if(e.button!==0 || pointerId!==null || albumHolds.size || window.compactShelf?.locksAlbums)return;
  finishWheel();gesture=true;browsing();stopRoll();index=visible.length?wrap(Math.round(cursor),visible.length):0;
  // Stopping a GPU frame restores the buttons after the browser picked its target.
  pulledCard=e.target.closest('.cover') || document.elementFromPoint(e.clientX,e.clientY)?.closest('.cover');
  pressedCover=pulledCard;
  pointerId=e.pointerId;startX=e.clientX;startY=e.clientY;direction=null;dragOrigin=dragTarget=cursor;dragSpeed=0;dragTime=performance.now();suppressClick=false;
});
stage.addEventListener('pointermove',e=>{
  if(e.pointerId!==pointerId || startX===null || !visible.length)return;
  const dx=startX-e.clientX;
  const dy=e.clientY-startY;
  if(!direction){
    if(Math.max(Math.abs(dx),Math.abs(dy))<5)return;
    direction=Math.abs(dy)>Math.abs(dx)*1.15?'lyrics':'browse';
  }
  if(!suppressClick){stage.setPointerCapture(e.pointerId);suppressClick=true;}
  if(direction==='lyrics'){
    if(!pulledCard || !source)return;
    if(dy>0 && source!=='apple' && !isCatalog()){
      pulledCard.style.removeProperty('--pull');
      return;
    }
    pulledCard.classList.add('pulling');
    pulledCard.style.setProperty('--pull',reducedMotion.matches?'0px':Math.sign(dy)*Math.min(50,Math.abs(dy)*.52)+'px');
    return;
  }
  if(visible.length<2)return;
  searchSelection=null;
  const target=dragOrigin+dx/Math.max(60,coverSize*.52);
  const now=performance.now();
  dragSpeed=.4*dragSpeed+.6*(target-dragTarget)/Math.max(6,now-dragTime);
  dragTime=now;dragTarget=target;glideTo(target,52,false);
});
function endDrag(e){
  if(e.pointerId!==pointerId)return;
  pointerId=null;gesture=false;browsing();startX=null;
  const pulled=direction==='lyrics';
  let committedPull=false;
  if(pulledCard){
    pulledCard.classList.remove('pulling');pulledCard.style.removeProperty('--pull');
    const releasedPull=e.clientY-startY;
    if(pulled && e.type==='pointerup' && pulledCard.isConnected && source && Math.abs(releasedPull)>=42){
      // An upward pull belongs to the current track, even on a side cover.
      // Do not touch the selection, play queue, or the player's paused state.
      if(releasedPull<0){
        $('lyrics').click();
      }else if(source==='apple' || isCatalog()){
        const dest=visible.findIndex(a=>a.id===pulledCard.dataset.id);
        if(dest>=0){
          committedPull=true;
          const wasSide=dest!==wrap(Math.round(dragOrigin),visible.length);
          select(dest);
          if(wasSide)openSelected(visible[dest]);
          $('lyrics').click();
        }
      }
    }
    pulledCard=null;
  }
  if(pulled && !committedPull && visible.length && Math.abs(cursor-Math.round(cursor))>.001){
    glideTo(Math.round(cursor),19,true);
  }else if(!pulled && visible.length && (suppressClick || Math.abs(cursor-Math.round(cursor))>.001)){
    const coast=suppressClick && e.type==='pointerup' && performance.now()-dragTime<100 ? Math.max(-1.25,Math.min(1.25,dragSpeed*65)) : 0;
    glideTo(Math.round(dragTarget+coast),19,true);
  }
  setTimeout(()=>suppressClick=false,0);
}
window.addEventListener('pointerup',endDrag);stage.addEventListener('pointercancel',endDrag);
stage.addEventListener('lostpointercapture',e=>{if(e.target===stage && pointerId===e.pointerId)endDrag(e);});
window.addEventListener('blur',()=>{if(pointerId!==null)endDrag({pointerId,type:'pointercancel'});});
let gripPointer=null;
$('grip').addEventListener('pointerdown',e=>{
  if(e.button!==0 || !e.isPrimary || gripPointer!==null || e.target.closest('button,#lookup'))return;
  $('grip').setPointerCapture(e.pointerId);gripPointer=e.pointerId;
  holdAlbums('grip');shelfSurface.style.willChange='translate';send('dragStart');
});
$('grip').onpointermove=e=>{if(gripPointer===e.pointerId && $('grip').hasPointerCapture(e.pointerId))send('drag');};
// A release can arrive before capture is granted. Always restore native clipping.
function finishGrip(e){
  if(gripPointer===null || (e.pointerId!=null && e.pointerId!==gripPointer))return;
  const id=gripPointer;gripPointer=null;
  if($('grip').hasPointerCapture(id))$('grip').releasePointerCapture(id);
  send(reducedMotion.matches?'dragEnd:instant':'dragEnd');shelfSurface.style.willChange='';releaseAlbums('grip');
}
$('grip').onlostpointercapture=finishGrip;
for(const type of ['pointerup','pointercancel','blur'])window.addEventListener(type,finishGrip);
document.addEventListener('keydown',e=>{
  if(removal)return;
  if(saveHold && e.key==='Escape'){endSaveHold();e.preventDefault();return;}
  if(e.target.closest('#lookup,#playerControl') || e.isComposing)return;
  if(window.bottomShelf?.active)return;
  if(e.key==='ArrowLeft' || e.key==='ArrowRight'){
    if (!e.repeat) $(e.key==='ArrowLeft'?'prev':'next').click();
  }
  else if(e.key==='Enter' && !e.target.closest('button'))openSelected();
  else if(e.key===' ' && !e.target.closest('button'))$('transport').click();
  else if(e.key==='Escape'){
    if($('options').hidden && (searchView || submitted)){leaveResults();}
    else if($('options').hidden && searchSelection){searchSelection=null;browsingActive=false;follow();}
    else{$('options').hidden=true;browsing();}
  }else return;e.preventDefault();
});
widgetEvents.addEventListener('message',e=>{
  const x=e.data;
  if(x.type==='runningPlayers'){
    playerLabels=x.labels || ui.players;
    updatePlayers(window.catalogPlayer && x.installed?.includes('apple') ? [...x.players,'apple'] : x.players);
    if(x.labels && source && playerLabels[source]){
      $('filter').firstChild.textContent=playerName(source);
      playerButton.title=playerMenu.getAttribute('aria-label')+' · '+playerName(source);
      playerButton.setAttribute('aria-label',playerButton.title);
    }
    return;
  }
  if(x.type==='source'){
    resetShelfArtwork();cancelLookup();searchView=null;markView();source=x.source;onlineSearch=!!x.onlineSearch;updatePlayerButton();
    playerButton.title=playerMenu.getAttribute('aria-label')+' · '+playerName(source);
    playerButton.setAttribute('aria-label',playerButton.title);
    for(const row of playerMenu.children)row.setAttribute('aria-checked',String(row.dataset.player===source));
    document.body.classList.toggle('local-source',source!=='apple');
    document.body.classList.toggle('direct-source',isCatalog());
    $('filter').disabled=externalQueue();
    endPending();hideSearch();searchSelection=null;all=recentShelves.get(source)||[];media={};transportBusy=false;
    indexAppleLibrary();searchIndex=buildSearchIndex();
    updateList(false);status();
    if(source==='apple' && onlineSearch)send('apple:checkApproval');
  }else if(x.type==='library'){
    const first=!all.length;all=x.albums;
    if(source==='apple' || source==='files'){
      // A new snapshot may report the same filename after a partial write.
      for(const url of brokenArt.keys())if(url.startsWith('https://art.local/') || url.startsWith('shelf-art:'))brokenArt.delete(url);
    }
    indexAppleLibrary();
    if(removal && !currentRemovalTarget()){closeRemoval(false);notice(ui.save.libraryChanged);}
    const removed=confirmedRemovals();
    rebindAppleView(removed);searchIndex=buildSearchIndex();
    if(source==='files' && searchView){
      const key=searchView.artistKey;
      searchView.albums=key?[...(searchIndex.artists.get(key)?.albums||[])]:all;
      if(!searchView.albums.length){searchView=null;searchSelection=null;markView();}
    }
    if(lookup.classList.contains('open'))renderResults();
    if(first && !localStorage.getItem('scope') && !all.some(a=>a.favorite))mode='all';
    updateList(!first,false,removed);
  }else if(x.type==='libraryError'){
    if(!all.length){$('album').textContent=ui.libraryError;$('artist').textContent=x.message;}
    notice(x.message);
  }else if(x.type==='media'){const first=!media.title,previous=media;media=x.state;
    if(externalQueue()){
      const item=currentAlbum();
      if(item){
        const existing=all.find(a=>a.id===item.id);
        if(!existing){all=[item,...all].slice(0,16);recentShelves.set(source,all);}
        if(media.artwork)(existing || item).localArtwork=media.artwork;
        if(!existing){searchIndex=buildSearchIndex();if(lookup.classList.contains('open'))renderResults();}
      }
    }
    if(media.playing || !media.available)driveSound.stopPause();
    if(driveSoundEnabled && !pendingPlay && previous.playing && media.paused && media.title===previous.title)driveSound.pause();
    if(pendingPlay && !pendingPlay.waitForProgress && previous.available && !media.available)
      endPending(source==='apple'?ui.playTimeout:ui.playerTimeout);
    if(pendingPlay && !pendingPlay.waitForProgress && media.playing && (!pendingPlay.id || pendingPlay.id===currentAlbum()?.id) && matchesRequestedSong())confirmPlayback();
    status();
    const sameAlbum=media.albumId && media.albumId===previous.albumId &&
      media.artwork===previous.artwork && playingCard?.id===media.albumId;
    if(!sameAlbum || first)updateList(true,first);
    else if(previous.playing!==media.playing)follow();
  }
  else if(x.type==='albumProgress' && pendingPlay?.waitForProgress && x.serial===pendingPlay.serial && x.id===pendingPlay.id)confirmPlayback();
  else if(x.type==='playbackCheck' && x.playing && pendingPlay && !pendingPlay.waitForProgress && matchesRequestedSong() && (!pendingPlay.id || pendingPlay.id===(x.id || currentAlbum()?.id)))confirmPlayback();
  else if(x.type==='repeatState' && source==='apple'){
    media.repeatMode=x.mode;media.canRepeat=x.mode!=null;updateAlbumTransport();
  }
  else if(x.type==='albumCommandDone'){
    if(x.repeatMode)media.repeatMode=x.repeatMode;
    transportBusy=false;updateAlbumTransport();if(x.message)notice(x.message);
  }
  else if(x.type==='playFailed' && x.serial===pendingPlay?.serial)endPending(x.message);
  else if(x.type==='widthPlan')animateWidth(x);
  else if(x.type==='widthPlanEnd' && x.id===widthPlanId)cancelAnimationFrame(widthFrameRequest);
  else if(x.type==='dragPresented'){
    requestAnimationFrame(()=>requestAnimationFrame(()=>send('dragPresented:'+x.id)));
  }
  else if(x.type==='viewport'){
    if(x.stageWidth)stage.style.width=(x.stageWidth/devicePixelRatio)+'px';
    paintShelfFrame(x.left,x.right);
    if(x.transparentShelf)document.documentElement.classList.add('transparent-shelf');
  }else if(x.type==='size'){
    document.body.dataset.mode=x.mode;
    for(const button of document.querySelectorAll('[data-size]'))button.setAttribute('aria-pressed',String(button.dataset.size===x.mode));
  }
  else if(x.type==='idle' && x.sequence===browseSequence){browsingActive=false;follow();}
  else if(x.type==='notice')notice(x.message);
  else if(x.type==='pin'){
    for(const button of document.querySelectorAll('#pin,#bottomPin')){
      button.setAttribute('aria-pressed',String(!!x.pinned));
      button.title=x.pinned?ui.unpin:ui.pin;
      button.setAttribute('aria-label',button.title);
    }
  }
});
// The standalone Windows pane subscribes only while visible. A direct
// provider already owns the playback clock. Send new text once per sheet,
// then only the highlighted row. A stale pane must never seek a new song.
let paneOpen=false, sentSheet=null;
widgetEvents.addEventListener('message',({data:x})=>{
  if(x.type==='source'){paneOpen=false;sentSheet=null;return;}
  if(x.type==='lyricsWindow'){
    paneOpen=!!x.visible && source!=='apple' && (!x.source || x.source===source);
    sentSheet=null;
  }else if(x.type==='lyricsSeek'){
    if(paneOpen && isCatalog() && x.source===source && x.key && x.key===window.catalogPlayer.lyrics.key &&
       Number.isInteger(x.line) && x.line>=0 && x.line<window.catalogPlayer.lyrics.lines.length)
      send('miniSeek:'+x.key+':'+x.line);
    return;
  }else if(x.type!=='media' && x.type!=='netLyricsFrame')return;
  if(!paneOpen)return;
  const frame=isCatalog()?window.catalogPlayer.lyrics:null;
  const title=media.title || '',key=frame?.key || '',first=frame?.first ?? -1;
  const text=frame?.lines ?? (media.lyrics || '');
  const fileId=source==='files'?media.trackId:'';
  const same=sentSheet && sentSheet.key===key && sentSheet.title===title && sentSheet.text===text && sentSheet.fileId===fileId;
  if(same && sentSheet.first===first)return;
  const lines=same?null:frame?text:text.split(/\r?\n/).filter(Boolean);
  sentSheet={key,title,text,first,fileId};
  send('lyricsFrame:'+JSON.stringify({source,title,lines,first,key,fileId}));
});
new ResizeObserver(([entry])=>{
  finishShelfExit();
  const {width,height}=entry.contentRect;
  window.shelfRenderer?.resize(width,height);
  coverSize=Math.max(1,Math.floor(Math.min(height*.86,width*.40)));
  radius=Math.max(4,Math.ceil((width/2-coverSize*.45)/(coverSize*.34))+2);
  stage.style.setProperty('--size',coverSize+'px');layoutDirty=true;draw();
}).observe(stage);
window.shelfCheck=()=>{
  const before=index, scope=mode;
  const images=[...covers.querySelectorAll('img')].filter(i=>i.complete&&i.naturalWidth).length;
  stage.dispatchEvent(new WheelEvent('wheel',{deltaY:90,cancelable:true})); const advanced=index!==before;
  step(-1); const returned=index===before;
  toggleFilter();const switched=scope!==mode;toggleFilter();
  return {passed:advanced&&returned&&switched&&images>0,advanced,returned,switched,total:all.length,favorites:all.filter(a=>a.favorite).length,
    cached:all.filter(a=>a.cover).length,visibleImages:images,selected:visible[index]?.title};
};

