'use strict';
window.bottomShelf=(()=>{
  const labels=ui.bottom;
  const main=document.querySelector('main'),toolbar=$('options');
  const action=document.createElement('button');
  action.id='bottomMode';action.textContent=labels.mode;
  const minimize=document.createElement('button');
  minimize.id='toBottom';minimize.type='button';minimize.title=ui.minimize;
  minimize.setAttribute('aria-label',ui.minimize);
  $('menu').before(minimize);
  const modes=document.createElement('div'),miniButton=document.createElement('button');
  modes.className='dockModes';miniButton.id='miniModeButton';
  miniButton.textContent=labels.mini;
  modes.append(miniButton,action);toolbar.insertBefore(modes,$('switch'));
  const nativeSwitch=document.createElement('button');
  nativeSwitch.id='nativeTaskbar';nativeSwitch.type='button';nativeSwitch.setAttribute('role','switch');
  nativeSwitch.textContent=labels.native;nativeSwitch.title=labels.nativeHint;
  nativeSwitch.append(document.createElement('span'));modes.after(nativeSwitch);
  nativeSwitch.setAttribute('aria-checked',String(localStorage.getItem('nativeTaskbar')!=='false'));
  nativeSwitch.onclick=()=>{
    const checked=nativeSwitch.getAttribute('aria-checked')!=='true';
    nativeSwitch.setAttribute('aria-checked',String(checked));
    localStorage.setItem('nativeTaskbar',String(checked));
  };
  miniButton.onclick=()=>{
    toolbar.hidden=true;hideSearch();closePlayers();
    if(window.compactShelf.transitioning)return;
    if(window.compactShelf.locksAlbums)$('sizeHandle').click();
    else send(reducedMotion.matches?'foldShelf:instant':'foldShelf');
  };
  const dock=document.createElement('div');
  dock.id='bottomDock';dock.hidden=true;
  dock.innerHTML=`<button id="bottomCover"><span>♪</span><img alt="" draggable="false"><i></i><canvas id="coverLevel" aria-hidden="true"></canvas></button>
    <div id="levelPill" hidden><div class="pillArt"><img alt="" draggable="false" hidden></div><span></span><canvas aria-hidden="true"></canvas></div>
    <section id="bottomPanel" hidden>
      <img alt="" class="bottomTint" draggable="false">
      <header><div><b></b><span></span></div><button id="bottomRestore"><svg viewBox="0 0 24 24"><path d="M5 10V5h5m4 0h5v5M5 14v5h5m4 0h5v-5"/></svg></button></header>
      <div id="bottomLines"></div>
      <div class="bar"></div><button id="bottomHandle"></button>
    </section>`;
  document.body.append(dock);
  const tile=$('bottomCover'),panel=$('bottomPanel'),lines=$('bottomLines'),restore=$('bottomRestore');
  const photo=tile.querySelector('img'),heading=panel.querySelector('b'),byline=panel.querySelector('header span');
  const handle=$('bottomHandle');
  const pin=$('pin').cloneNode(true);
  pin.id='bottomPin';pin.type='button';pin.onclick=()=>send('pin');
  restore.before(pin);
  const pill=$('levelPill'),small=$('coverLevel'),large=pill.querySelector('canvas');
  const pillPhoto=pill.querySelector('img');
  const hoverTitle=pill.querySelector('span');
  pill.setAttribute('aria-label',labels.hint);
  const iconCanvas=document.createElement('canvas');
  iconCanvas.width=iconCanvas.height=64;
  let iconPending=0,iconTime=0,lastIcon='';
  function updateIcon(immediate=false){
    if(!slot?.native || closing)return;
    if(!immediate && !measuring)return;
    const delay=110-(performance.now()-iconTime);
    if(!immediate && delay>0){
      if(!iconPending)iconPending=setTimeout(()=>updateIcon(true),delay);
      return;
    }
    clearTimeout(iconPending);iconPending=0;iconTime=performance.now();
    let data='';
    if(!photo.hidden && photo.hasAttribute('crossorigin') && photo.complete && photo.naturalWidth){
      const c=iconCanvas.getContext('2d');
      const n=Math.min(photo.naturalWidth,photo.naturalHeight);
      c.clearRect(0,0,64,64);c.save();
      c.beginPath();c.roundRect(0,0,64,64,3);c.clip();
      c.fillStyle='white';c.fillRect(0,0,64,64);
      c.drawImage(photo,(photo.naturalWidth-n)/2,(photo.naturalHeight-n)/2,n,n,0,0,64,64);
      if(measuring && small.width===120){
        const shade=c.createLinearGradient(0,39,0,64);
        shade.addColorStop(0,'#10101600');shade.addColorStop(1,'#101016a6');
        c.fillStyle=shade;c.fillRect(0,39,64,25);c.drawImage(small,4,41,56,21);
      }
      c.restore();
      try{data=iconCanvas.toDataURL('image/png').split(',')[1];}
      catch{iconCanvas.width=64;}
    }
    if(lastIcon!==data){lastIcon=data;send('bottom:icon:'+data);}
  }
  // Only the text moves. Both title viewports stay constrained by their grid.
  const titleObserver=new ResizeObserver(entries=>{
    for(const {target,contentRect} of entries)scrollTitle(target,contentRect.width);
  });
  function scrollTitle(box,width){
    const run=box.firstElementChild;
    if(!run)return;
    for(const animation of run.getAnimations())animation.cancel();
    if(!width || reducedMotion.matches)return;
    const distance=run.offsetWidth-width;
    if(distance<=1)return;
    const duration=distance/28*1000+2300,pause=1150/duration;
    run.animate([{transform:'translateX(0)',offset:pause},
      {transform:'translateX(-'+distance+'px)',offset:1-pause},
      {transform:'translateX(-'+distance+'px)',offset:1}],
      {duration,iterations:Infinity,direction:'alternate',easing:'linear'});
  }
  function setTitle(box,text){
    if(box.title===text && box.firstElementChild)return;
    const run=document.createElement('strong');
    run.textContent=text;box.title=text;box.replaceChildren(run);
    titleObserver.unobserve(box);titleObserver.observe(box);
  }
  pillPhoto.onerror=()=>{pillPhoto.hidden=true;};
  let measuring=false,hoverTimer=0,decayTimer=0,lastPeak=0,average=0,gainScale=1;
  // A tiny, one-time artwork sample drives the colors. Never alter the displayed image.
  const neutral=[116,128,144],bars=6;
  const cssColor=a=>'rgb('+a.join(',')+')';
  const fallback=Array(bars).fill(neutral);
  let smallInk=fallback.map(cssColor),largeInk=smallInk;
  let track='',fingerprint=0,history=new Float32Array(15),mapping=[];
  function artworkPalette(image){
    // Each strip owns exactly one bar. Quantize only within that strip so a
    // bright accent on one side never recolors the other side of the cover.
    const side=36,span=side/bars,sample=document.createElement('canvas');
    sample.width=sample.height=side;
    const c=sample.getContext('2d',{willReadFrequently:true});
    const w=image.naturalWidth,h=image.naturalHeight,size=Math.min(w,h);
    c.drawImage(image,(w-size)/2,(h-size)/2,size,size,0,0,side,side);
    const pixels=c.getImageData(0,0,side,side).data;
    return Array.from({length:bars},(_,col)=>{
      const bins=new Map();
      for(let y=0;y<side;y++)for(let x=col*span;x<(col+1)*span;x++){
        const i=(y*side+x)*4;
        if(pixels[i+3]<160)continue;
        const r=pixels[i],g=pixels[i+1],b=pixels[i+2];
        const k=(r>>5)*64+(g>>5)*8+(b>>5);
        let bin=bins.get(k);
        if(!bin){bin=[0,0,0,0];bins.set(k,bin);}
        bin[0]+=r;bin[1]+=g;bin[2]+=b;bin[3]++;
      }
      let best=-1,pick=neutral;
      for(const [r,g,b,n] of bins.values()){
        const chroma=(Math.max(r,g,b)-Math.min(r,g,b))/n;
        const score=n*(1+Math.min(3,chroma/32));
        if(score>best){best=score;pick=[Math.round(r/n),Math.round(g/n),Math.round(b/n)];}
      }
      return pick;
    });
  }
  function colors(next){
    // Keep the hue and spatial order. Only lift very dark ink on the icon or
    // darken pale ink on white. Cache the strings instead of mixing every tick.
    smallInk=next.map(rgb=>{
      const light=.2126*rgb[0]+.7152*rgb[1]+.0722*rgb[2];
      const t=Math.max(0,(128-light)/Math.max(1,255-light));
      return cssColor(rgb.map(v=>Math.round(v+(255-v)*t)));
    });
    largeInk=next.map(rgb=>cssColor(onWhite(rgb,145)));
    dock.style.setProperty('--meter-ink',cssColor(next[2].map(v=>Math.round(v*.14))));
    renderLevel();
  }
  photo.onload=()=>{
    if(!photo.naturalWidth)return;
    try{colors(artworkPalette(photo));}catch{colors(fallback);}
    updateIcon(true);
  };
  function trackChanged(key){
    if(key===track)return;
    track=key;
    let hash=2166136261;
    for(let i=0;i<key.length;i++)hash=Math.imul(hash^key.charCodeAt(i),16777619);
    fingerprint=hash>>>0;
    // Vary how recent peaks travel between bars, including within one album.
    // The track only selects a layout; every height comes from real meter data.
    const n=fingerprint%4,spread=3+((fingerprint>>>5)%3);
    const origin=.33+((fingerprint>>>9)%35)/100;
    mapping=[];
    for(let col=0;col<bars;col++){
      const x=col/5;
      const dist=Math.abs(x-origin)/Math.max(origin,1-origin);
      const flow=[x,1-x,dist,1-dist][n];
      mapping.push(Math.round(flow*spread));
    }
    clearTimeout(decayTimer);average=lastPeak=0;history.fill(0);renderLevel();
  }
  // Keep pale album colors legible on the white hover card without tinting the cover.
  function onWhite(rgb,limit){
    const luma=.2126*rgb[0]+.7152*rgb[1]+.0722*rgb[2];
    return luma>limit?rgb.map(v=>Math.round(v*limit/luma)):rgb;
  }
  function drawMeter(canvas,mini){
    const ctx=canvas.getContext('2d');
    const w=120,h=mini?44:94;
    if(canvas.width!==w){canvas.width=w;canvas.height=h;}
    ctx.clearRect(0,0,canvas.width,canvas.height);
    const ink=mini?smallInk:largeInk;
    const stroke=mini?12:11;
    ctx.lineCap='round';ctx.lineWidth=stroke;
    for(let i=0;i<bars;i++){
      const delay=mapping[i]||0;
      const strength=(.82*history[delay]+.18*history[delay+1])*gainScale;
      const envelope=1-.15*Math.abs(i-2.5);
      const min=stroke+1;
      const height=min+(h-min)*clamp(strength)*envelope;
      const y=mini?h-height:(h-height)/2;
      ctx.strokeStyle=ink[i];
      ctx.beginPath();ctx.moveTo(i*20+10,y+stroke/2);
      ctx.lineTo(i*20+10,y+height-stroke/2);ctx.stroke();
    }
  }
  function renderLevel(){
    if(measuring)drawMeter(small,true);
    if(!pill.hidden)drawMeter(large,false);
    updateIcon();
  }
  function level(peak,gain){
    if(!measuring)return;
    clearTimeout(decayTimer);
    if(gain!=null)gainScale=Math.cbrt(clamp(gain/1000));
    // Compare each attack to the recent energy of this track. Master volume
    // controls the range, never the timing. No synthetic pulse during silence.
    const levelNow=clamp(peak/1000);
    if(!average)average=levelNow;
    const attack=clamp((levelNow-average)/Math.max(.01,average*.75));
    average+=(levelNow-average)*.105;
    const body=Math.sqrt(levelNow);
    const impulse=clamp(body*.56+attack*Math.min(.82,body*2.4));
    lastPeak=Math.max(impulse,lastPeak*.56);
    history.copyWithin(1,0,history.length-1);history[0]=lastPeak;
    renderLevel();
    if(history.some(n=>n>.015))decayTimer=setTimeout(()=>level(0),52);
  }
  function meter(run){
    if(measuring===run)return;
    measuring=run;small.hidden=!run;
    if(!run){clearTimeout(decayTimer);average=lastPeak=0;gainScale=1;history.fill(0);renderLevel();}
    send('bottom:meter:'+(run?'on':'off'));
    updateIcon(true);
  }
  function peek(value){
    clearTimeout(hoverTimer);
    if(!slot || closing || frame || value && (drag || open || progress>0))return;
    if(pill.hidden===!value)return;
    pill.hidden=!value;
    if(value)renderLevel();
    send('bottom:pill:'+(value?'on':'off'));
    if(progress===0)send('bottom:clip:0');
  }
  small.hidden=true;
  tile.onpointerenter=()=>{clearTimeout(hoverTimer);hoverTimer=setTimeout(()=>peek(true),160);};
  tile.onpointerleave=()=>peek(false);
  let slot=null,frame=0,slide=0,flight=0,progress=0,open=false,drag=null,closing=false;
  let subscribed=false,lyricKey='',current=-1,lastRows=[],startBox,storedOrigin,storedTransform;
  restore.title=labels.restore;
  handle.title=labels.collapse;
  tile.setAttribute('aria-controls','bottomPanel');
  const controls=['prev','transport','next'].map(id=>{
    const b=$(id).cloneNode(true);b.removeAttribute('id');b.dataset.control=id;
    b.onclick=()=>$(id).click();panel.querySelector('.bar').append(b);
    return b;
  });
  // Playback completion and timeouts can change the original controls without a media event.
  const controlObserver=new MutationObserver(syncControls);
  const clamp=n=>Math.min(1,Math.max(0,n));
  function update(){
    const playing=currentAlbum();
    const item=playing && (source!=='apple' || !playing.temporary || media.playing) ? playing :
      (visible[index]?.temporary?visible.find(a=>sleeveArt(a)):visible[index]);
    const url=sleeveArt(item) || (item===playing && usableArt(media.artwork)) || '';
    trackChanged(JSON.stringify([source,item?.id,media.trackId,media.title,media.artist]));
    if(photo.dataset.art!==url){
      photo.crossOrigin='anonymous';
      photo.dataset.art=url;photo.hidden=!url;
      const glow=panel.querySelector('.bottomTint');
      pillPhoto.hidden=!url;
      if(url)glow.src=pillPhoto.src=photo.src=url;
      else{for(const image of [photo,glow,pillPhoto])image.removeAttribute('src');colors(fallback);updateIcon(true);}
    }
    const title=(item===playing && media.title) || item?.title || playerName(source);
    setTitle(heading,title);setTitle(hoverTitle,title);
    meter(!!media.playing && !closing);
    byline.textContent=media.artist || item?.artist || playerName(source);
    tile.classList.toggle('playing',!!media.playing);
    tile.title=heading.textContent+' · '+labels.hint;
    tile.setAttribute('aria-label',tile.title);
    syncControls();
  }
  function syncControls(){
    if(!slot || closing)return;
    tile.classList.toggle('loading',!!pendingPlay);
    for(const b of controls){
      const original=$(b.dataset.control);
      b.className=original.className;b.disabled=original.disabled;b.title=original.title;
      b.setAttribute('aria-label',original.getAttribute('aria-label') || original.title);
    }
  }
  photo.onerror=()=>{
    if(photo.hasAttribute('crossorigin') && photo.dataset.art){
      photo.removeAttribute('crossorigin');photo.src=photo.dataset.art;
    }else{photo.hidden=true;colors(fallback);updateIcon(true);if(slot)artworkFailed(photo.dataset.art);}
  };
  function renderLines(rows=[],index=-1,key=''){
    if(key!==lyricKey || rows.length!==lastRows.length || rows.some((r,i)=>r!==lastRows[i])){
      lyricKey=key;lastRows=rows;current=-1;lines.replaceChildren();
    }
    if(!lines.childElementCount){
      (rows.length?rows:[ui.noLyrics]).forEach((text,i)=>{
        const row=document.createElement(key && rows.length?'button':'p');row.textContent=text;
        if(row.tagName==='BUTTON')row.onclick=()=>send('miniSeek:'+lyricKey+':'+i);
        lines.append(row);
      });
    }
    if(current===index)return;
    lines.children[current]?.classList.remove('current');
    current=index;
    const active=lines.children[current];
    if(active){
      active.classList.add('current');
      lines.scrollTo({top:Math.max(0,active.offsetTop-42),behavior:reducedMotion.matches?'instant':'smooth'});
    }
  }
  function lyrics(on){
    if(isCatalog()){
      const current=window.catalogPlayer.lyrics;
      if(on)renderLines(current.lines,current.first,current.key);
      return;
    }
    if(source!=='apple'){
      renderLines((media.lyrics || '').split(/\r?\n/).filter(Boolean));return;
    }
    // A carried pane stays embedded on the host while the drawer is collapsed.
    if(on===subscribed || (!on && slot.carry))return;
    subscribed=on;
    if(on)renderLines();
    send('miniLyrics:'+(on?'on':'off'));
  }
  function layout(box,el){
    el.style.left=box.x+'px';el.style.top=box.y+'px';
    el.style.width=box.w+'px';el.style.height=box.h+'px';
  }
  function show(p){
    if(p>0)peek(false);
    const wasHidden=panel.hidden;
    progress=clamp(p);panel.hidden=progress===0;
    if(wasHidden && progress>0)lines.scrollTop=Math.max(0,(lines.children[current]?.offsetTop || 0)-42);
    tile.setAttribute('aria-expanded',String(progress>0));
    panel.style.transform='translateY('+((1-progress)*slot.height)+'px)';
    panel.style.opacity=String(clamp(progress*3));
    send('bottom:clip:'+Math.round(progress*10000));
  }
  function settle(expanded){
    if(!slot || closing)return;
    cancelAnimationFrame(slide);
    open=expanded;
    if(open)lyrics(true);
    const start=progress,goal=Number(open),t0=performance.now();
    const duration=reducedMotion.matches?0:240*Math.sqrt(Math.abs(goal-start));
    function tick(now){
      const t=duration?clamp((now-t0)/duration):1;
      show(start+(goal-start)*(1-(1-t)**3));
      if(t<1)slide=requestAnimationFrame(tick);
      else{slide=0;if(!open)lyrics(false);}
    }
    tick(t0);
  }
  function fly(out){
    cancelAnimationFrame(frame);cancelAnimationFrame(slide);slide=0;
    closing=out;
    dock.dataset.settled='false';
    if(out){send('bottom:unlock');open=false;panel.hidden=true;progress=0;}
    const from=flight,to=out?0:1,t0=performance.now();
    const duration=reducedMotion.matches?0:(out?290:340)*Math.sqrt(Math.abs(from-to));
    function tick(now){
      const t=duration?clamp((now-t0)/duration):1;
      const p=flight=from+(to-from)*t*t*(3-2*t);
      const x=startBox.x+(slot.x-startBox.x)*p;
      const y=startBox.y+(slot.y-startBox.y)*p;
      const side=startBox.w+(slot.side-startBox.w)*p;
      main.style.transform='translate('+(x-startBox.x)+'px,'+(y-startBox.y)+'px) scale('+(1-.77*p)+')';
      main.style.opacity=String(1-clamp(p*1.8));
      tile.style.opacity=String(clamp(p*3.6));
      tile.style.transform='translate('+(x-slot.x)+'px,'+(y-slot.y)+'px) scale('+(side/slot.side)+')';
      send('bottom:move:'+Math.round(p*10000));
      if(t<1){frame=requestAnimationFrame(tick);return;}
      frame=0;
      if(out)send('bottom:leave');
      else{
        tile.style.removeProperty('transform');tile.focus({preventScroll:true});
        dock.dataset.settled='true';
        show(0);if(slot.carry)settle(true);
      }
    }
    tick(t0);
  }
  function leave(){if(slot && !closing){peek(false);meter(false);drag=null;fly(true);}}
  function cleanup(){
    controlObserver.disconnect();
    clearTimeout(iconPending);iconPending=0;lastIcon='';
    meter(false);pill.hidden=true;clearTimeout(hoverTimer);
    cancelAnimationFrame(frame);cancelAnimationFrame(slide);
    dock.hidden=panel.hidden=true;tile.setAttribute('aria-expanded','false');
    main.inert=false;main.style.opacity='';
    main.style.transform=storedTransform;main.style.transformOrigin=storedOrigin;
    slot=drag=null;subscribed=closing=open=false;frame=slide=flight=progress=0;
    releaseAlbums('bottom');
  }
  function receive(x){
    // A delayed geometry update cannot start a new session or replace the return frame.
    if(closing || (x.entering ? slot : !slot))return;
    const ratio=devicePixelRatio;
    const changed=slot?.native!==!!x.native;
    slot={x:x.x/ratio,y:x.y/ratio,side:x.side/ratio,height:x.height/ratio,carry:x.carry,native:!!x.native};
    dock.dataset.native=String(slot.native);
    if(changed)lastIcon='';
    layout({x:slot.x,y:slot.y,w:slot.side,h:slot.side},tile);
    layout({x:x.left/ratio,y:x.top/ratio,w:x.width/ratio,h:slot.height},panel);
    layout({x:x.pillX/ratio,y:x.pillY/ratio,w:x.pillWidth/ratio,h:x.pillHeight/ratio},pill);
    dock.dataset.attached=String(x.attached);
    if(!x.entering){show(progress);if(changed)updateIcon(true);return;}
    holdAlbums('bottom');
    for(const id of ['prev','transport','next','status'])
      controlObserver.observe($(id),{attributes:true,attributeFilter:['class','disabled','title','aria-label']});
    const r=main.getBoundingClientRect();
    const card=main.classList.contains('mini')?$('miniSleeve').getBoundingClientRect():posed.find(p=>p.position===Math.round(cursor))?.card.getBoundingClientRect();
    startBox=card?{x:card.left,y:card.top,w:card.width}:{x:r.left+r.width/2-30,y:60,w:60};
    storedOrigin=main.style.transformOrigin;storedTransform=main.style.transform;
    main.style.transformOrigin=(startBox.x-r.left)+'px '+(startBox.y-r.top)+'px';
    main.inert=true;dock.hidden=false;panel.hidden=true;
    update();updateIcon(true);fly(false);
  }
  let pendingMinimize=0;
  function enterBottom(){
    pendingMinimize=0;
    if(slot || closing)return;
    if(window.compactShelf.transitioning){
      pendingMinimize=requestAnimationFrame(enterBottom);
      return;
    }
    send(nativeSwitch.getAttribute('aria-checked')==='true'?'bottom:enter:native':'bottom:enter');
  }
  minimize.onclick=action.onclick=()=>{
    toolbar.hidden=true;hideSearch();closePlayers();
    if(!pendingMinimize)enterBottom();
  };
  tile.oncontextmenu=e=>{e.preventDefault();leave();};
  restore.onclick=leave;handle.onclick=()=>settle(false);
  tile.onclick=e=>{if(e.detail===0 && !frame)$('transport').click();};
  function start(e){
    if(!slot || closing || frame || e.button!==0 || !e.isPrimary || drag)return;
    const fromPill=e.currentTarget===pill;
    if(!fromPill)peek(false);
    cancelAnimationFrame(slide);slide=0;
    drag={id:e.pointerId,x:e.clientX,y:e.clientY,p:progress,moved:false,el:fromPill?dock:e.currentTarget};
    drag.el.setPointerCapture(e.pointerId);
  }
  function move(e){
    if(!drag || drag.id!==e.pointerId)return;
    const dy=drag.y-e.clientY;
    if(!drag.moved && Math.hypot(e.clientX-drag.x,dy)<5)return;
    drag.moved=true;
    const p=clamp(drag.p+dy/Math.min(140,slot.height*.7));
    if(p>0)lyrics(true);
    show(p);
  }
  function finish(e,cancel){
    if(!drag || (e.pointerId!=null && e.pointerId!==drag.id))return;
    if(!cancel)move(e);
    const g=drag;drag=null;
    if(g.el.hasPointerCapture(g.id))g.el.releasePointerCapture(g.id);
    if(cancel)settle(open);
    else if(g.moved)settle(progress>(open ? .75 : .22));
    else if(g.el===tile || g.el===dock){settle(open);$('transport').click();update();}
    else settle(open);
  }
  pill.onpointerdown=start;
  pill.oncontextmenu=e=>{e.preventDefault();leave();};
  dock.onpointermove=e=>{if(drag?.el===dock)move(e);};
  dock.onpointerup=e=>{if(drag?.el===dock)finish(e,false);};
  dock.onpointercancel=dock.onlostpointercapture=e=>{if(drag?.el===dock)finish(e,true);};
  for(const el of [tile,panel.querySelector('header')]){
    el.onpointerdown=e=>{if(el===tile || !e.target.closest('button'))start(e);};
    el.onpointermove=move;el.onpointerup=e=>{
      if(el===tile && e.button===2){e.preventDefault();leave();return;}
      finish(e,false);
    };
    el.onpointercancel=el.onlostpointercapture=e=>finish(e,true);
  }
  window.addEventListener('blur',()=>{
    finish({},true);
    if(slot && open && !closing && pin.getAttribute('aria-pressed')!=='true')settle(false);
  });
  document.addEventListener('keydown',e=>{
    if(!slot)return;
    if(e.key==='Escape'){if(open)settle(false);else leave();}
    else if(!frame && e.key==='ArrowUp')settle(true);
    else if(!frame && e.key==='ArrowDown')settle(false);
    else return;
    e.preventDefault();e.stopImmediatePropagation();
  },true);
  window.addEventListener('shelf-art-change',()=>{if(slot)update();});
  widgetEvents.addEventListener('message',({data:x})=>{
    if(x.type==='bottomSlot')receive(x);
    else if(slot?.native && x.type==='bottomHover'){
      if(!drag)peek(x.hovering);
    }
    else if(slot?.native && x.type==='bottomActivate' && !frame && !closing && !drag){
      peek(false);settle(x.toggle?!open:true);
    }
    else if(slot && x.type==='bottomLevel')level(x.peak,x.gain);
    else if(slot && x.type==='bottomClosed')cleanup();
    else if(slot && x.type==='bottomExit')leave();
    else if(slot && x.type==='miniLyrics' && subscribed)renderLines(x.lines,x.first,x.key);
    else if(slot && isCatalog() && x.type==='netLyricsFrame' && (open || progress>0))renderLines(x.lines,x.first,x.key);
    else if(slot && ['media','library','libraryArt','lookupArt','playFailed','albumCommandDone','source'].includes(x.type)){
      update();if(x.type==='source')leave();
      else if(x.type==='media' && source!=='apple' && !isCatalog() && (open || progress>0))lyrics(true);
    }
  });
  return {get active(){return !!slot;}};
})();
