'use strict';

// All direct providers share the audio clock, queue, selection and lyric view.
// Only explicit collection IDs persist. Searches and URLs stay volatile.
window.catalogPlayer=(()=>{
  const isCatalog=(id=source)=>['netease','qqweb','kgweb'].includes(id);
  const textForSource=()=>source==='netease'?ui.netease:{...ui.netease,...ui.catalog,...(source==='qqweb'?ui.qqImport:{})};
  let copy=ui.netease;
  const storageKey=()=>source+'.collection';
  const defaultHint=query.placeholder,emptySearch=$('searchEmpty').textContent,filterTitle=$('filter').title;
  const host=value=>window.chrome.webview.postMessage(value);
  function emit(type,fields){widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type,...fields}}));}
  let librarySerial=0,streamSerial=0,collection=null,album=null,trackIndex=0;
  let audio=null,watchdog=0,repeat='off',loading=null;
  let collectionAlbums=[],timed=[],frame={lines:[],first:-1,key:''};
  let useSite=false,remote=null,ownLists=[],resumeChoice=false,autoLibrary=false;
  function updateLists(data){
    ownLists=data.signedIn?data.lists || []:[];
    if(!document.createElement)return;
    const list=$('cloudLists');
    list.replaceChildren(new Option(ui.account.lists,''));
    let albums;
    for(const [index,item] of ownLists.entries()){
      if(item.album && !albums){
        albums=document.createElement('optgroup');albums.label=ui.account.albums;list.append(albums);
      }
      (item.album?albums:list).append(new Option(item.favorite?ui.account.favorites:item.name,String(index)));
    }
    list.hidden=!ownLists.length;
  }
  const siteKey=(id=source)=>id+'.useSite';
  let lastListsAt=0;
  function refreshFavorites(){
    if(!useSite || !isCatalog() || !lastListsAt || Date.now()-lastListsAt<45000 || loading || resumeChoice)return;
    lastListsAt=Date.now();host('site:lists');
  }
  function albumChanged(group,saved){
    if(!useSite || !isCatalog())return;
    const prefix=source==='qqweb'?'qq-':source==='netease'?'ne-':'kg-';
    if(!group.id.startsWith(prefix))return;
    const id=group.id.slice(prefix.length);
    const lists=ownLists.filter(x=>!x.album || String(x.id)!==id);
    if(saved)lists.push({id,name:group.title,album:true});
    updateLists({signedIn:true,lists});
    lastListsAt=Date.now();
  }
  function setSite(on){
    lastListsAt=0;
    useSite=on;
    if(!on && typeof savedAlbums!=='undefined'){savedAlbums.clear();refreshBadges();}
    if(isCatalog())localStorage.setItem(siteKey(),on?'1':'0');
    updateLists({});
  }
  function account(){
    if(!isCatalog())return;
    $('options').hidden=true;hideSearch();
    if(!useSite){resetAudio();album=null;endPending();setSite(true);state();layoutDirty=true;draw();}
    autoLibrary=true;resumeChoice=false;host('site:login');
  }
  function guest(){
    autoLibrary=resumeChoice=false;
    if(useSite){
      resetAudio();host('site:guest');album=null;endPending();setSite(false);
      if(loading?.personal){++librarySerial;loading=null;}
      if(collection?.personal){collection=null;collectionAlbums=[];emit('library',{albums:[]});}
      state();layoutDirty=true;draw();
    }
    if(!all.length)showSearch();
  }
  function clearPersonal(){
    if(typeof resetShelfArtwork==='function')resetShelfArtwork();
    if(loading?.personal){++librarySerial;loading=null;}
    if(collection?.personal){
      // Local artist results can still reference the previous account's albums.
      if(typeof searchView!=='undefined' && searchView && !searchView.serial)leaveResults();
      resetAudio();endPending();collection=null;collectionAlbums=[];album=null;
      emit('library',{albums:[]});state();
    }
  }
  // Only an explicit menu choice can open a login window. Source updates also
  // arrive on startup and when a desktop player quits.
  let pendingChoice=null,choice;
  function alignChoice(){
    // The WebView includes offscreen space for dragging and widening the shelf.
    const rect=shelfSurface.getBoundingClientRect();
    choice.style.left=(rect.left+rect.width/2)+'px';
    choice.style.top=(rect.top+rect.height/2)+'px';
  }
  function chooseSource(id){
    pendingChoice=null;resumeChoice=false;
    if(!isCatalog(id))return false;
    if(localStorage.getItem(siteKey(id))==='1'){
      // A remembered web preference only initiates a check in that site's
      // profile. It never grants access to the previous listener's library.
      if(id!==source){pendingChoice={id,site:true,resume:true};return false;}
      resumeChoice=true;autoLibrary=!album && !loading;
      host('site:lists');return true;
    }
    promptSource(id);
    return true;
  }
  function promptSource(id){
    if(!choice || choice.open)return;
    choice.dataset.provider=id;
    $('providerTitle').textContent=ui.catalog[id];
    alignChoice();
    choice.showModal();
  }
  function openPersonal(item){
    if(typeof searchView!=='undefined' && searchView)leaveResults();
    load({kind:item.album?'album':'personal',id:item.id,personal:true});
  }
  function confirmSource(site){
    const id=choice.dataset.provider;
    choice.close();
    if(id===source){if(site)account();else guest();return;}
    pendingChoice={id,site};
    endPending();host('source:'+id);
  }
  if(document.createElement){
    choice=document.createElement('dialog');
    choice.id='providerChoice';
    choice.setAttribute('aria-labelledby','providerTitle');
    choice.setAttribute('aria-describedby','providerHint');
    choice.innerHTML=`<section>
      <h2 id="providerTitle"></h2><p id="providerHint"></p>
      <button type="button" id="providerLogin" autofocus></button>
      <button type="button" id="providerGuest"></button>
      <button type="button" id="providerCancel"><svg viewBox="0 0 16 16" aria-hidden="true"><path d="M4 4l8 8M12 4l-8 8"/></svg></button>
    </section>`;
    document.body.append(choice);
    $('providerHint').textContent=ui.account.hint;
    $('providerLogin').textContent=ui.account.login;
    $('providerGuest').textContent=ui.account.guest;
    $('providerCancel').setAttribute('aria-label',ui.account.cancel);
    $('providerLogin').onclick=()=>confirmSource(true);
    $('providerGuest').onclick=()=>confirmSource(false);
    $('providerCancel').onclick=()=>choice.close();
    choice.onclick=e=>{if(e.target===choice)choice.close();};
    choice.onkeydown=e=>e.stopPropagation();
    const lists=document.createElement('select');lists.id='cloudLists';lists.hidden=true;
    lists.setAttribute('aria-label',ui.account.lists);
    lists.onchange=()=>{
      const item=ownLists[lists.value];lists.selectedIndex=0;
      if(!item)return;
      $('options').hidden=true;openPersonal(item);
    };
    $('lyrics').before(lists);
  }
  function publishLyrics(){
    emit('netLyricsFrame',frame);
  }
  function syncLyrics(){
    const time=remote?.time ?? audio?.currentTime ?? 0;
    let lo=0,hi=timed.length;
    while(lo<hi){
      const mid=(lo+hi)>>1;
      if(timed[mid].time<=time)lo=mid+1;else hi=mid;
    }
    if(frame.first!==lo-1){frame.first=lo-1;publishLyrics();}
  }
  function setLyrics(text){
    timed=[];
    const offset=Number(text.match(/\[offset:([+-]?\d+)\]/i)?.[1] || 0)/1000;
    for(const line of text.split(/\r?\n/)){
      const tags=[...line.matchAll(/\[(\d{1,3}):([0-5]\d(?:[.:]\d{1,3})?)\]/g)];
      const body=line.slice((tags.at(-1)?.index || 0)+(tags.at(-1)?.[0].length || 0)).trim();
      if(body)for(const tag of tags)timed.push({time:Math.max(0,+tag[1]*60+Number(tag[2].replace(':','.'))-offset),body});
    }
    timed.sort((a,b)=>a.time-b.time);
    frame={lines:timed.map(t=>t.body),first:-2,key:timed.length?'ne-'+streamSerial:''};
    syncLyrics();
  }

  function parse(text){
    if(source==='qqweb'){
      const match=text.trim().match(/^https:\/\/(?:i2\.y\.qq\.com\/a|y\.qq\.com\/n\/ryqq(?:_v2)?)\/(album(?:Detail)?|playlist)\/([A-Za-z0-9]{1,32})\/?(?:[?#].*)?$/i);
      if(!match)return null;
      const kind=match[1].toLowerCase()==='playlist'?'playlist':'album';
      return validId(kind,match[2])?{kind,id:match[2]}:null;
    }
    if(source!=='netease')return null;
    const value=text.trim();
    if(/^[1-9]\d{0,17}$/.test(value))return {kind:'playlist',id:value};
    const link=value.match(/https?:\/\/(?:y\.)?music\.163\.com\/[^\s]+/i);
    if(!link)return null;
    const path=link[0].replace(/\/#\//,'/').replace(/\/m\//,'/');
    const match=path.match(/^https?:\/\/(?:y\.)?music\.163\.com\/(album|playlist)(?:\/|\?(?:[^#\s]*?&)?id=)([1-9]\d{0,17})(?!\d)/i);
    return match ? {kind:match[1].toLowerCase(),id:match[2]} : null;
  }
  function validId(kind,id){
    return source==='qqweb' && kind==='album'?/^[a-zA-Z0-9]{5,32}$/.test(id):/^[1-9]\d{0,17}$/.test(id);
  }
  function load(item){
    if(typeof searchView!=='undefined' && (searchView || submitted))leaveResults();
    autoLibrary=false;
    if(loading?.kind===item.kind && loading.id===item.id)return;
    loading={...item,streamAtStart:streamSerial};
    hideSearch();
    notice(copy.loading);
    host(source+':'+item.kind+':'+ ++librarySerial+':'+item.id);
  }
  function submit(online=false){
    const item=parse(query.value);
    if(item){if(typeof searchView!=='undefined' && searchView)leaveResults();load(item);return true;}
    if(/https?:\/\//i.test(query.value)){notice(copy.badLink);return true;}
    if(online && query.value.trim()){
      load({kind:'search',id:encodeURIComponent(Array.from(query.value.trim()).slice(0,96).join(''))});return true;
    }
    return false;
  }
  function resetAudio(){
    if(remote && isCatalog())host('site:stop');
    remote=null;
    ++streamSerial;
    clearTimeout(watchdog);
    const previous=audio;
    audio=null;
    setLyrics('');
    if(previous){previous.pause();previous.removeAttribute('src');previous.load();}
  }
  function state(){
    const track=album?.tracks[trackIndex];
    const playing=remote?!remote.paused && !remote.ended:!!audio && !audio.paused && !audio.ended && audio.readyState>=2;
    emit('media',{state:{
      available:!!track,playing,paused:!!track && !playing && !!(remote?.paused || audio?.paused),
      title:track?.title || '',trackId:track?.id,artist:track?.artist,album:album?.title,albumId:album?.id,
      canPlay:!!track || all.length>0 || (typeof searchView!=='undefined' && !!searchView),canPause:playing,canStep:album?.tracks.length>1,
      canRepeat:!!track || all.length>0,repeatMode:repeat
    }});
  }
  function fail(message){
    resetAudio();album=null;trackIndex=0;
    if(pendingPlay)endPending();
    state();
    notice(message);
  }
  function play(group,i){
    if(group?.discKey && !group.tracks.length){requestDisc(group,play);return;}
    if(typeof cancelDisc==='function')cancelDisc();
    if(!group?.tracks?.[i]){endPending(copy.failed);return;}
    if(group.tracks[i].locked && !useSite){
      if(pendingPlay)endPending();
      if(audio?.ended)state();
      notice(copy.unavailable);return;
    }
    resetAudio();
    album=group;trackIndex=i;
    const request=streamSerial;
    watchdog=setTimeout(()=>{if(request===streamSerial)fail(copy.audioError);},18000);
    if(useSite && source!=='qqweb'){
      remote={time:0,paused:true,ended:false};
      state();
      host(source+':site:'+request+':'+group.tracks[i].id);
      return;
    }
    host(source+(useSite?':account:':':stream:')+request+':'+group.tracks[i].id);
  }
  function playError(player,error){
    if(player!==audio)return;
    // A pause can interrupt the play() promise before the first audio frame.
    if(error?.name==='AbortError'){
      if(player.paused){clearTimeout(watchdog);endPending();state();}
      return;
    }
    fail(copy.audioError);
  }
  function attachStream(url,alternate){
    if(!url){fail(copy.unavailable);return;}
    const player=audio=new Audio();
    const track=album.tracks[trackIndex];
    player.ontimeupdate=player.onseeked=()=>{if(audio===player)syncLyrics();};
    player.onplaying=()=>{if(audio===player){clearTimeout(watchdog);state();}};
    player.onpause=()=>{if(audio===player && !player.ended)state();};
    player.onerror=()=>{
      if(audio!==player)return;
      if(alternate && !player.currentTime){
        const next=alternate;alternate=null;
        player.onloadedmetadata=begin;player.src=next;
      }else fail(copy.audioError);
    };
    player.onended=()=>{
      if(audio!==player)return;
      const next=repeat==='one'?trackIndex:trackIndex+1;
      if(next<album.tracks.length || repeat==='album')play(album,next%album.tracks.length);
      else state();
    };
    const begin=()=>{
      if(audio!==player)return;
      player.onloadedmetadata=null;
      if(track.duration && (!Number.isFinite(player.duration) || Math.abs(player.duration-track.duration)>3)){
        fail(copy.unavailable);return;
      }
      host(source+':lyrics:'+streamSerial+':'+track.id);
      player.play().catch(error=>playError(player,error));
    };
    if(track.duration){player.preload='auto';player.onloadedmetadata=begin;}
    player.src=url;
    if(!track.duration)begin();
  }
  function command(value){
    if(!isCatalog())return false;
    const [action,,id,track='0']=value.split(':');
    if(action==='miniSeek'){
      const row=timed[Number(id)];
      if((remote || audio) && row && value.split(':')[1]===frame.key){
        if(remote)host('site:'+streamSerial+':'+row.time);
        else{audio.currentTime=row.time;syncLyrics();}
      }
    }else if(action==='open')play((typeof searchView!=='undefined' && searchView?.albums.find(a=>a.id===id)) || all.find(a=>a.id===id) || (album?.id===id?album:null),Number(track));
    else if(action==='resume'){
      if(remote){endPending();host('site:'+streamSerial+':resume');return true;}
      if(audio?.onloadedmetadata)return true;
      if(audio && !audio.ended){
        const player=audio;
        player.play().then(()=>{if(audio===player)state();}).catch(error=>playError(player,error));
      }else play(album || visible[index],album?trackIndex:(visible[index]?.hitIndex??0));
    }else if(action==='toggle'){
      if(remote)host('site:'+streamSerial+':pause');else audio?.pause();
    }
    else if(action==='nextTrack' || action==='previousTrack'){
      if(album)play(album,wrap(trackIndex+(action==='nextTrack'?1:-1),album.tracks.length));
      emit('albumCommandDone',{});
    }else if(['repeatOne','repeatAlbum','repeatOff'].includes(action)){
      repeat={repeatOne:'one',repeatAlbum:'album',repeatOff:'off'}[action];
      state();emit('albumCommandDone',{repeatMode:repeat});
    }else if(action==='reload'){if(collection)load(collection);else showSearch();}
    else if(action!=='syncPlayback')return false;
    return true;
  }
  widgetEvents.addEventListener('message',({data})=>{
    if(choice?.open && data.type==='viewport')alignChoice();
    if(data.type==='source'){
      if(choice?.open)choice.close();
      const selected=pendingChoice?.id===source?pendingChoice:null;
      pendingChoice=null;
      resetAudio();++librarySerial;album=null;collection=null;loading=null;collectionAlbums=[];
      const active=isCatalog();
      setSite(active && (selected ? selected.site : localStorage.getItem(siteKey())==='1'));
      resumeChoice=!!selected?.resume;autoLibrary=useSite;
      copy=textForSource();repeat='off';
      query.placeholder=active?copy.input:defaultHint;
      $('filter').title=active?copy.input:filterTitle;
      $('searchEmpty').textContent=emptySearch;
      if(!active)return;
      if(useSite){
        if(selected?.site && !selected.resume)account();
        else host('site:lists');
        return;
      }
      if(source==='kgweb'){showSearch();return;}
      const saved=localStorage.getItem(storageKey())?.split(':');
      if(saved && ['album','playlist'].includes(saved[0]) && validId(saved[0],saved[1])){
        collection={kind:saved[0],id:saved[1]};
        load(collection);
      }else showSearch();
    }else if(useSite && data.type==='cloudLists' && data.provider===source){
      const prompt=resumeChoice;
      resumeChoice=false;
      if(data.error){notice(ui.account.failed);return;}
      if(!data.signedIn){
        clearPersonal();
        setSite(false);autoLibrary=false;
        if(prompt)promptSource(source);
        return;
      }
      if(data.accountChanged){
        clearPersonal();autoLibrary=true;
      }
      lastListsAt=Date.now();
      if(data.more && !data.accountChanged)data={...data,lists:[...(data.lists||[]),...ownLists.filter(x=>x.album)]};
      updateLists(data);
      const initial=ownLists.find(item=>item.favorite) || ownLists[0];
      if(!initial && data.more)return;
      if(autoLibrary && initial && !loading && !album && !query.value && !searchView && !submitted){
        openPersonal(initial);
      }else if(!initial)notice(data.unavailable?ui.account.unavailable:ui.account.empty);
      autoLibrary=false;
    }else if(remote && data.provider===source && data.serial===streamSerial){
      if(data.type==='siteStream'){
        remote=null;attachStream(data.url);
      }else if(data.type==='siteReady'){
        // The official page requires a manual play action. A direct stream
        // instead stays pending until its HTML audio element actually plays.
        clearTimeout(watchdog);endPending();
        host(source+':lyrics:'+streamSerial+':'+album.tracks[trackIndex].id);
        notice(ui.account.ready);
      }else if(data.type==='siteTime'){
        const changed=remote.paused!==data.paused || remote.ended!==data.ended;
        remote=data;syncLyrics();if(changed)state();
      }else if(data.type==='siteClosed'){
        remote=null;resetAudio();endPending();album=null;state();
      }
    }else if(isCatalog() && data.type==='netLibrary' && data.serial===librarySerial){
      const item=loading;loading=null;
      if(!item)return;
      if(item.kind==='search'){
        if(!data.albums?.length){notice(data.error?copy.searchFailed:copy.noResults);return;}
        clearTimeout(noticeTimer);
        const groups=new Map(data.albums.map(a=>[a.id,a]));
        for(const a of [...collectionAlbums,...(album?[album]:[])]){
          const hit=groups.get(a.id);
          if(!hit){groups.set(a.id,a);continue;}
          if(!hit.localArtwork && a.localArtwork)hit.localArtwork=a.localArtwork;
          const ids=new Set(hit.tracks.map(t=>t.id));
          hit.tracks.push(...a.tracks.filter(t=>!ids.has(t.id)));
        }
        searchSelection=data.albums[0].id;
        emit('library',{albums:[...groups.values()]});
        if(!album)state();
        return;
      }
      if(!data.albums?.length){notice(item.personal && !data.error?ui.account.empty:copy.failed);return;}
      // A newer search may have started playing while this playlist was loading.
      if(item.streamAtStart===streamSerial && !searchView && !submitted){
        resetAudio();album=null;endPending();searchSelection=null;
      }
      collection=item;collectionAlbums=data.albums;
      if(!collection.personal)localStorage.setItem(storageKey(),collection.kind+':'+collection.id);
      clearTimeout(noticeTimer);
      emit('library',{albums:data.albums});
      state();
    }else if(source==='kgweb' && data.type==='catalogCovers' && data.serial===librarySerial){
      for(const {id,url} of data.covers){
        const item=all.find(a=>a.id===id);
        if(item)item.localArtwork=url;
        if(album?.id===id)album.localArtwork=url;
      }
      emit('library',{albums:all});
    }else if(isCatalog() && data.type==='netLyrics' && data.serial===streamSerial){
      setLyrics(data.text || '');
    }else if(isCatalog() && data.type==='netStream' && data.serial===streamSerial){
      if(data.provider && data.provider!==source)return;
      if(data.error)fail(copy.audioError);
      else if(data.subscription)fail(ui.qqImport.subscription);
      else if(!data.url && source==='qqweb' && useSite)fail(ui.qqImport.restricted);
      else{
        if(data.duration && album)album.tracks[trackIndex].duration=data.duration;
        attachStream(data.url,data.alternate);
      }
    }
  });
  query.addEventListener('input',()=>{
    if(!isCatalog() || !query.value.trim())return;
    const link=parse(query.value);
    if(!link || /^\d{1,4}$/.test(query.value.trim()))return;
    $('searchEmpty').textContent=copy.open;
    if(link){matches.replaceChildren();$('searchPanel').hidden=false;$('searchEmpty').hidden=false;}
  });
  return {command,submit,account,chooseSource,albumChanged,refreshFavorites,get playingAlbum(){return isCatalog()?album:null;},get site(){return useSite;},get copy(){return textForSource();},get active(){return isCatalog();},get time(){return audio?.currentTime??remote?.time??0;},get lyrics(){return frame;}};
})();
