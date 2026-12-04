(async () => {
  const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
  const until = async (test, label) => {
    window.checkStep = label;
    for(let i=0;i<180;i++){if(test())return;await delay(60);}
    throw new Error(label + ' ' + JSON.stringify({source,media,count:all.length,notice:$('status').textContent}));
  };
  const card = title => [...nodes.values()].find(node => node.getAttribute('aria-label').startsWith(title+' ·'));
  const open = title => card(title).dispatchEvent(new MouseEvent('dblclick',{bubbles:true}));
  const plays = (album,title) => media.album===album && media.title===title && media.playing && !pendingPlay;
  await until(()=>source==='files' && all.length===4,'four albums');
  for(const album of ['MP3','FLAC']){
    await until(()=>card(album)?.querySelector('img')?.naturalWidth>0,album+' embedded art decoded');
  }
  for(const album of ['Plain flac','Plain mp3']){
    if(!card(album) || card(album).querySelector('img'))throw new Error('fallback cover '+album);
    open(album);await until(()=>plays(album,'sample 1'),'untagged '+album);
  }
  open('MP3');await until(()=>plays('MP3','Track 1'),'MP3 play');
  await delay(600);
  $('transport').click();await until(()=>media.paused && !media.playing,'pause');
  $('transport').click();await until(()=>plays('MP3','Track 1'),'resume');
  $('next').click();await until(()=>plays('MP3','Track 2'),'next');
  $('prev').click();await until(()=>plays('MP3','Track 1'),'previous');
  for(const mode of ['album','one','off']){
    $('repeat').click();await until(()=>media.repeatMode===mode,'repeat '+mode);
  }
  await until(()=>plays('MP3','Track 2'),'automatic next track');
  open('FLAC');await until(()=>plays('FLAC','Track 1'),'FLAC play');
  await delay(600);
  await until(()=>media.paused && media.album==='FLAC','end of album');
  window.checkResult='pass';
})().catch(error=>window.checkResult=String(error));
