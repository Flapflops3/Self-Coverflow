'use strict';

// Both gestures use the same coordinates on the way out and on the way back.
// Keep the native frame anchored to the work area while its visible silhouette changes.
window.compactShelf = (() => {
  const main=document.querySelector('main'), surface=$('foldSurface'), sleeve=$('miniSleeve');
  const rail=$('miniRail'), drawer=$('miniLyrics'), lines=$('miniLines'), handle=$('sizeHandle');
  const pin=$('pin'), menu=$('menu'), options=$('options'), bar=document.querySelector('.bar');
  const gallery=document.querySelector('.gallery'), header=$('grip');
  const clamp=value=>Math.max(0,Math.min(1,value));
  const mix=(a,b,t)=>a+(b-a)*t;
  const railHeight=60;
  // Map pointer travel directly to *visible rim pixels*. The slope rises
  // continuously from zero toward 1, so the rim never overtakes the pointer.
  function rimTravel(pull){
    const p=Math.max(0,pull-4);
    return p*p/(p+165);
  }
  const foldThreshold=rimTravel(116);
  let fold=0,reveal=0,press=0,mini=false,opened=false,docked=false,widthMoving=false;
  let frame=0,gesture=null,ignoreClick=false,subscribed=false,lastShape='',geometry=null;
  let lyricRows=[],lyricIndex=-1,lyricKey='',trackKey='';
  const photo=sleeve.querySelector('img');
  photo.onerror=()=>{photo.hidden=true;};
  rail.setAttribute('role','button');rail.tabIndex=0;rail.setAttribute('aria-label',ui.railLyrics);
  function label(){
    const description=mini?ui.handleMini:docked?ui.handleWidth:handle.getAttribute('data-width-label');
    handle.setAttribute('aria-label',description);handle.title=description;
    rail.setAttribute('aria-expanded',String(opened));
  }
  handle.dataset.widthLabel=handle.getAttribute('aria-label');
  document.addEventListener('pointerdown',()=>document.documentElement.classList.add('pointer-input'),true);
  document.addEventListener('keydown',e=>{if(e.key==='Tab')document.documentElement.classList.remove('pointer-input');},true);
  function art(){
    const album=currentAlbum();
    const url=album?.cover ? 'https://art.local/'+encodeURIComponent(album.cover) : media.artwork || album?.localArtwork || '';
    if(url!==(photo.dataset.url || '')){
      photo.dataset.url=url;photo.hidden=!url;
      if(url)photo.src=url;else photo.removeAttribute('src');
    }
    photo.alt=album?.title || '';sleeve.title=album?.title || '';
  }
  function bounds(){
    const w=main.offsetWidth,h=main.offsetHeight;
    const r=stage.getBoundingClientRect(),m=main.getBoundingClientRect();
    const local=el=>({x:el.offsetLeft+el.offsetWidth/2,y:el.offsetTop+el.offsetHeight/2});
    const front=posed.find(item=>item.position===Math.round(cursor))?.card.getBoundingClientRect();
    const side=front?.width || Math.max(1,coverSize);
    const artTop=front?front.top-m.top-main.clientTop:r.top-m.top+r.height*.48-side/2;
    const artLeft=front?front.left-m.left-main.clientLeft:(w-side)/2;
    return {w,h,side,artTop,artLeft,
      width:Math.min(320,w-12),pin:local(pin),menu:local(menu),barY:bar.offsetTop+bar.offsetHeight/2};
  }
  function box(el,x,y,w,h){
    Object.assign(el.style,{left:x+'px',top:y+'px',width:w+'px',height:h+'px'});
  }
  function shape(rects,w,h){
    const encoded=rects.map(([x,y,width,height,radius])=>[x/w,y/h,width/w,height/h,radius/h]
      .map(n=>Math.round(n*10000)).join(',')).join(';');
    if(encoded!==lastShape){lastShape=encoded;send('shape:'+encoded);}
  }
  function paint(){
    const active=fold>0;
    main.classList.toggle('folding',active);main.classList.toggle('mini',mini);
    document.documentElement.classList.toggle('cutout',active);
    sleeve.hidden=rail.hidden=!active;drawer.hidden=!active || reveal<=0;
    gallery.inert=active;
    for(const el of [$('filter'),$('lookup'),$('playerControl')])el.inert=active;
    if(!active){
      for(const el of [handle,bar,pin,menu,options])el.style.removeProperty('transform');
      handle.style.removeProperty('top');handle.style.removeProperty('--dot-gap');
      handle.style.removeProperty('--segment');options.style.removeProperty('top');options.style.removeProperty('right');
      if(lastShape){lastShape='';send('shape:');}
      return;
    }
    const {w,h,width,side,artTop:startTop,artLeft,pin:pinStart,menu:menuStart,barY}=geometry;
    const railY=h-railHeight-1,inset=(w-width)/2;
    const artRest=railY-110,travel=railY-8;
    const drawerTop=railY-travel*reveal;
    const x=inset*fold,y=railY*fold,panelW=w-2*x,panelH=mix(h,railHeight,fold);
    // Both directions use the actual contact point, even with a different cover size.
    const contact=clamp((y-startTop)/Math.max(1,railY-startTop));
    const morph=contact*contact*(3-2*contact);
    const finalSize=Math.min(130,width*.51),artSize=mix(side,finalSize,morph);
    const artTop=mix(startTop,artRest,morph)+press*fold;
    const artX=mix(artLeft,(w-finalSize)/2,morph),buttonY=railY+35;
    box(surface,x,y,panelW,panelH);surface.style.borderRadius=mix(16,0,fold)+'px';
    box(sleeve,artX,artTop,artSize,artSize);
    box(rail,inset,railY,width,railHeight);
    // The rail stays at the taskbar. Keep the readable lines above the fixed artwork.
    box(drawer,inset,drawerTop,width,railY-drawerTop+3);
    lines.style.height=Math.max(0,artRest-drawerTop)+'px';
    const handoff=clamp(contact*5);
    main.style.setProperty('--deck-opacity',String(Math.max(0,1-fold*1.9)));
    gallery.style.setProperty('--deck-opacity',String(1-handoff));
    sleeve.style.opacity=String(handoff);
    rail.style.opacity=String(fold);
    bar.style.transform='translateY('+((buttonY-barY)*fold)+'px)';
    function moveButton(el,start,endX){
      el.style.transform='translate('+((endX-start.x)*fold)+'px,'+((buttonY-start.y)*fold)+'px)';
    }
    moveButton(pin,pinStart,inset+23);moveButton(menu,menuStart,w-inset-23);
    handle.style.top=y+'px';handle.style.setProperty('--segment',mix(28/3,4,fold)+'px');
    handle.style.setProperty('--dot-gap',(3*fold)+'px');
    options.style.right=(inset+4)+'px';
    options.style.top=Math.max(0,Math.min(railY+48,h-options.offsetHeight-2))+'px';
    const rects=[[x,y,panelW,panelH,mix(16,0,fold)],[artX,artTop,artSize,artSize,6]];
    if(!drawer.hidden)rects.push([inset,drawerTop,width,railY-drawerTop+3,0]);
    if(!options.hidden)rects.push([options.offsetLeft,options.offsetTop,options.offsetWidth,options.offsetHeight,12]);
    shape(rects,w,h);
  }
  function sheet(rows,index,key=''){
    lyricKey=key;
    if(rows.length!==lyricRows.length || rows.some((v,i)=>v!==lyricRows[i])){
      lyricRows=rows;lyricIndex=-2;
      lines.replaceChildren(...(rows.length?rows:[ui.noLyrics]).map((line,i)=>{
        const el=document.createElement(key && rows.length?'button':'p');el.textContent=line;
        if(el.tagName==='BUTTON')el.onclick=()=>send('miniSeek:'+lyricKey+':'+i);
        return el;
      }));
    }
    if(!lines.childElementCount){const empty=document.createElement('p');empty.textContent=ui.noLyrics;lines.append(empty);}
    if(index===lyricIndex)return;
    lines.children[lyricIndex]?.classList.remove('current');lyricIndex=index;
    const row=lines.children[index];
    if(row){row.classList.add('current');lines.scrollTop=Math.max(0,row.offsetTop-10);}
  }
  function subscribe(value){
    value=value && source==='apple';
    if(value!==subscribed){subscribed=value;send('miniLyrics:'+(value?'on':'off'));}
  }
  function settle(toMini,toOpen,after){
    cancelAnimationFrame(frame);frame=0;
    holdAlbums('compact');
    const startFold=fold,startReveal=reveal,startPress=press,t0=performance.now();
    const targetFold=toMini?1:0,targetReveal=toMini && toOpen?1:0;
    if(mini!==toMini)send(toMini?'miniMode:on':opened?'miniMode:restore':'miniMode:off');
    mini=toMini;opened=!!targetReveal;label();updateAlbumTransport();
    if(toOpen)subscribe(true);
    const duration=reducedMotion.matches?0:Math.max(120,310*Math.sqrt(Math.max(Math.abs(targetFold-fold),Math.abs(targetReveal-reveal))));
    function tick(now){
      const t=duration?clamp((now-t0)/duration):1,ease=1-(1-t)**3;
      fold=mix(startFold,targetFold,ease);reveal=mix(startReveal,targetReveal,ease);press=mix(startPress,0,ease);paint();
      if(t<1){frame=requestAnimationFrame(tick);return;}
      frame=0;
      if(toMini)art();
      if(!gesture)releaseAlbums('compact');
      updateAlbumTransport();
      if(toMini && !toOpen)send('miniFolded');
      if(!opened)subscribe(false);
      else if(lines.children[lyricIndex])lines.scrollTop=Math.max(0,lines.children[lyricIndex].offsetTop-10);
      if(after)after();
    }
    tick(t0);
  }
  function start(e){
    if(e.button!==0 || !e.isPrimary || gesture)return;
    ignoreClick=false;
    const onHandle=e.currentTarget===handle;
    const canFold=docked && !widthMoving && document.body.dataset.mode==='classic';
    if(!onHandle && !mini)return;
    holdAlbums('compact');
    if(!fold){geometry=bounds();art();hideSearch();closePlayers();}
    options.hidden=true;
    gesture={id:e.pointerId,el:e.currentTarget,y:e.screenY,x:e.screenX,fold,reveal,press,onHandle,canFold,moved:false,kind:null};
    e.currentTarget.setPointerCapture(e.pointerId);
  }
  function drag(e){
    const g=gesture;if(!g || e.pointerId!==g.id)return;
    g.lastX=e.screenX;g.lastY=e.screenY;
    const dy=e.screenY-g.y,dx=e.screenX-g.x;
    if(!g.kind){
      const horizontal=Math.abs(dx),vertical=Math.abs(dy);
      if(Math.max(horizontal,vertical)<6)return;
      if(Math.max(horizontal,vertical)<15 && Math.min(horizontal,vertical)*1.35>Math.max(horizontal,vertical)){
        g.moved=true;return;
      }
      if(mini && horizontal>=vertical){
        g.kind='slide';send('miniDrag:start');
      }else if(!mini && horizontal>=vertical){
        g.kind='move';send('dragStart');
      }else{
        if(!g.canFold){g.moved=true;return;}
        g.kind=g.onHandle && (!mini || dy<0)?'fold':g.el===sleeve?'press':'lyrics';
        cancelAnimationFrame(frame);frame=0;
        g.fold=fold;g.reveal=reveal;g.press=press;
      }
    }
    g.moved=true;
    if(g.kind==='move'){send('drag');e.preventDefault();return;}
    if(g.kind==='slide'){send('miniDrag:'+Math.round(dx/geometry.w*10000));e.preventDefault();return;}
    if(!g.canFold)return;
    const travel=Math.abs(dy);
    const distance=Math.sign(dy)*(travel+13*Math.expm1(-travel/13));
    if(g.kind==='fold'){
      const rimRange=Math.max(1,geometry.h-railHeight-1);
      const change=mini?distance/(geometry.h*.40):Math.sign(dy)*rimTravel(travel)/rimRange;
      fold=clamp(g.fold+change);reveal=g.reveal*fold;
    }else if(g.kind==='press'){
      press=Math.max(0,Math.min(48,g.press+48*(1-Math.exp(-Math.max(0,dy)/56))));
    }else{
      reveal=clamp(g.reveal+distance/28);if(reveal>0)subscribe(true);
    }
    paint();e.preventDefault();
  }
  function finish(e,cancel=false){
    const g=gesture;if(!g || (e.pointerId!=null && e.pointerId!==g.id))return;
    if(!cancel && Number.isFinite(e.screenY) && (e.screenX!==g.lastX || e.screenY!==g.lastY))drag(e);
    gesture=null;
    if(g.el.hasPointerCapture(g.id))g.el.releasePointerCapture(g.id);
    if(!g.kind){
      ignoreClick=g.moved;
      if(fold!==Number(mini) || reveal!==Number(opened))settle(mini,opened);
      else if(!frame){if(mini)art();releaseAlbums('compact');}
      return;
    }
    ignoreClick=true;
    if(g.kind==='slide' || g.kind==='move'){
      send(g.kind==='slide'?'miniDrag:end':reducedMotion.matches?'dragEnd:instant':'dragEnd');
      if(!frame){if(mini)art();releaseAlbums('compact');}return;
    }
    if(!g.canFold){if(!frame)releaseAlbums('compact');return;}
    if(cancel){settle(mini,opened);return;}
    if(g.kind==='press'){settle(true,opened || press>=26);return;}
    if(g.kind==='fold'){
      const toMini=mini?fold>.66:fold*(geometry.h-railHeight-1)>=foldThreshold;
      settle(toMini,toMini && opened);
    }else settle(true,reveal>(opened ? .67 : .33));
  }
  for(const el of [handle,rail,bar,sleeve]){
    el.addEventListener('pointerdown',e=>{if(el!==bar || !e.target.closest('button'))start(e);});
    el.addEventListener('pointermove',drag);el.addEventListener('pointerup',finish);
    el.addEventListener('pointercancel',e=>finish(e,true));
    el.addEventListener('lostpointercapture',e=>finish(e,true));
  }
  handle.onclick=e=>{if(ignoreClick && e.detail)return;if(mini)settle(false,false);else cycleWidth();};
  handle.onkeydown=e=>{
    if(e.key==='Enter' || e.key===' '){e.preventDefault();e.stopPropagation();if(!e.repeat)handle.click();}
    else if(e.key==='ArrowDown' && docked && !widthMoving && !mini && document.body.dataset.mode==='classic'){
      e.preventDefault();geometry=bounds();art();settle(true,false);
    }else if(e.key==='ArrowUp' && mini){e.preventDefault();settle(false,false);}
  };
  rail.onclick=e=>{if(mini && (!ignoreClick || !e.detail))settle(true,!opened);};
  rail.onkeydown=e=>{if(e.key==='Enter' || e.key===' '){e.preventDefault();e.stopPropagation();rail.click();}};
  window.addEventListener('blur',()=>finish({},true));
  new MutationObserver(()=>{if(fold)paint();}).observe(options,{attributes:true,attributeFilter:['hidden']});
  new ResizeObserver(()=>{if(fold){geometry=bounds();paint();}}).observe(main);
  window.chrome.webview.addEventListener('message',({data:x})=>{
    if(x.type==='widthMotion'){widthMoving=x.active;}
    else if(x.type==='dock'){
      docked=!!x.bottom;label();
      if(!docked && (mini || fold || gesture)){finish({},true);settle(false,false);}
    }else if(x.type==='size' && x.mode!=='classic' && (mini || fold)){settle(false,false);}
    else if(x.type==='carryLyrics' && mini){reveal=1;settle(true,true);}
    else if(x.type==='miniLyrics' && subscribed)sheet(x.lines,x.first,x.key);
    else if(['media','source','library'].includes(x.type)){
      if(fold && !gesture && !frame)art();
      const key=JSON.stringify([source,media.title,media.artist]);
      if(trackKey!==key){trackKey=key;sheet([],-1);subscribe(opened);}
      if(source!=='apple')sheet((media.lyrics || '').split(/\r?\n/).filter(Boolean),-1);
    }
  });
  label();sheet([],-1);
  return {
    get locksAlbums(){return mini || fold>0;},
    leaveForWidth(mode){
      if(!fold && !mini)return false;
      settle(false,false,()=>requestWidth(mode));return true;
    },
    openLyrics(){if(!mini)return false;settle(true,true);return true;}
  };
})();
