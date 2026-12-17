'use strict';

// The two native hosts own file access and decoding. Both use this same album queue.
window.filesPlayer = (() => {
  const english=document.documentElement.lang.startsWith('en');
  const copy=english ? {
    files:'Add files…', folder:'Add a folder…', empty:'Build your record shelf',
    hint:'Choose MP3 or FLAC files with Add files…', error:'Could not play this file.', scan:'Reading music files…',
    skipped:n=>n+' missing or unreadable file(s).'
  } : {
    files:'添加文件…', folder:'添加文件夹…', empty:'把本地唱片放上架', hint:'点击「添加文件」选择 MP3 或 FLAC',
    error:'无法播放这个文件。', scan:'正在读取音乐文件…', skipped:n=>'有 '+n+' 个文件已移动或无法读取。'
  };
  function emit(type,details){widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type,...details}}));}
  const host=value=>window.chrome.webview.postMessage(value);
  const folder=document.createElement('button');
  folder.type='button'; folder.textContent=copy.folder;
  $('options').insertBefore(folder,$('close'));
  folder.onclick=()=>{$('options').hidden=true;host('pickFolder');};
  $('filter').title=copy.files;
  const albums=new Map();
  let album=null,track=null,playing=false,ended=false,generation=0,serial=0;
  let repeatMode=localStorage.getItem('files-repeat') || 'off';
  function status(){
    emit('media',{state:{
      available:!!track,title:track?.title || '',trackId:track?.id,albumId:album?.id,album:album?.title,artist:track?.artist,
      playing,paused:!!track && !playing,canPlay:albums.size>0,canPause:playing,
      canStep:(album?.tracks.length || 0)>1,canRepeat:albums.size>0,repeatMode
    }});
  }
  function play(group,index){
    if(!group?.tracks[index]){emit('playFailed',{serial,message:copy.error});return;}
    album=group;track=group.tracks[index];ended=false;playing=false;
    host('filePlay:'+ ++generation +':'+track.id);
  }
  function command(value){
    if(value.startsWith('open:')){
      const split=value.indexOf(':',5);serial=Number(value.slice(5,split));
      const key=value.slice(split+1),last=key.lastIndexOf(':');
      if(albums.has(key))play(albums.get(key),0);
      else play(albums.get(key.slice(0,last)),Number(key.slice(last+1)));
    }else if(value.startsWith('resume:')){
      serial=Number(value.slice(7));
      if(track && !ended)host('fileResume');
      else if(track)play(album,album.tracks.findIndex(t=>t.id===track.id));
      else play(albums.get(visible[index]?.id) || albums.values().next().value,0);
    }else if(value==='toggle'){host('filePause');}
    else if(value==='syncPlayback'){status();}
    else if(value==='nextTrack' || value==='previousTrack'){
      if(album)play(album,wrap(album.tracks.findIndex(t=>t.id===track.id)+(value==='nextTrack'?1:-1),album.tracks.length));
      emit('albumCommandDone',{});
    }else if(['repeatOne','repeatAlbum','repeatOff'].includes(value)){
      repeatMode={repeatOne:'one',repeatAlbum:'album',repeatOff:'off'}[value];
      localStorage.setItem('files-repeat',repeatMode);status();emit('albumCommandDone',{repeatMode});
    }else return false;
    return true;
  }
  widgetEvents.addEventListener('message',({data})=>{
    if(data.type==='fileLibrary'){
      if(source!=='files'){
        emit('runningPlayers',{players:[],labels:{files:copy.files}});
        emit('source',{source:'files'});
      }
      const groups=new Map();
      for(const t of data.tracks){
        const id=JSON.stringify([t.albumArtist,t.album]);
        if(!groups.has(id))groups.set(id,{id,title:t.album,artist:t.albumArtist,localArtwork:'',tracks:[]});
        const group=groups.get(id);group.tracks.push(t);
        if(!group.localArtwork && t.art)group.localArtwork=t.art;
      }
      albums.clear();
      for(const group of [...groups.values()].sort((a,b)=>a.title.localeCompare(b.title)||a.artist.localeCompare(b.artist))){
        group.tracks.sort((a,b)=>a.disc-b.disc || a.number-b.number || a.title.localeCompare(b.title) || a.id.localeCompare(b.id));
        albums.set(group.id,group);
      }
      if(track){
        // Rescans can reorder a disc or move a track to a different album.
        const next=albums.get(album.id);
        album=next?.tracks.some(t=>t.id===track.id)?next:
          [...albums.values()].find(a=>a.tracks.some(t=>t.id===track.id));
        track=album?.tracks.find(t=>t.id===track.id);
        if(!track){
          ++generation;host('filePause');playing=ended=false;
          emit('playFailed',{serial,message:copy.error});
        }
      }
      emit('library',{albums:[...albums.values()]});status();
      if(data.skipped)notice(copy.skipped(data.skipped));
    }else if(data.type==='fileScan'){notice(copy.scan);}
    else if(data.type==='fileState' && data.generation===generation && track){
      playing=data.state==='playing';
      if(data.state==='ended'){
        const i=album.tracks.findIndex(t=>t.id===track.id);
        if(repeatMode==='one')play(album,i);
        else if(i+1<album.tracks.length || repeatMode==='album')play(album,(i+1)%album.tracks.length);
        else {ended=true;status();}
      }else if(data.state==='error'){
        ended=true;status();emit('playFailed',{serial,message:copy.error});notice(copy.error);
      }else status();
    }
  });
  return {command,copy};
})();
