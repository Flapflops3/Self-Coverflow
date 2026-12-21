'use strict'
const $=s=>document.querySelector(s), all=s=>[...document.querySelectorAll(s)]
const lang=({zh:1,ja:2})[(new URLSearchParams(location.search).get('lang')||'en').slice(0,2)]||0
document.documentElement.lang=['en','zh-CN','ja'][lang]
const labels={
download:['Download','下载播放器','ダウンロード'],search:['Search albums and artists','搜索专辑和歌手','アルバム・アーティストを検索'],lyrics:['Show lyrics','查看歌词','歌詞を表示'],close:['Close','关闭','閉じる'],minimize:['Move to Bottom','收进任务栏','タスクバーに収納'],restore:['Restore shelf','还原唱片架','元に戻す'],more:['Choose layout','选择布局','表示を選ぶ'],prev:['Previous','上一首','前の曲'],next:['Next','下一首','次の曲'],play:['Play','播放','再生'],pause:['Pause','暂停','一時停止'],all:['All Albums','全部专辑','すべて'],fav:['Favorites','收藏','お気に入り'],empty:['No matches','没有匹配结果','該当なし'],info:['Browser demo · Original instrumentals with sample lyrics','在线体验 · 原创器乐片段与示例歌词','ブラウザ体験版 · オリジナルの器楽曲と歌詞サンプル'],
tip:['Drag to browse　·　Double-click to play　·　Pull up for lyrics','左右拖动翻唱片　·　双击播放　·　上拉看歌词','左右にドラッグで選択　·　ダブルクリックで再生　·　上に引いて歌詞を表示'],
touch:['Swipe to browse　·　Double-tap to play　·　Swipe up for lyrics','左右滑动翻唱片　·　轻点两下播放　·　上滑看歌词','スワイプで選択　·　ダブルタップで再生　·　上にスワイプで歌詞を表示'],
seek:['Select a line to jump to that moment','点任意一行跳到对应位置','歌詞を選ぶとその位置から再生'],
mini:['Swipe the cover or use the playback controls','滑动封面或使用播放控件','ジャケットをスワイプして選択'],
bottom:['Tap the taskbar cover to play or pause　·　Pull up for lyrics','点任务栏封面播放或暂停　·　上拉看歌词','タスクバーのジャケットで再生・停止　·　上に引いて歌詞を表示'],
error:['Could not load this track · Press play to retry','加载失败，点播放重试','再生ボタンで再試行'],
listen:['Play preview','试听','試聴'],playing:['Playing','正在播放','再生中'],paused:['Paused','已暂停','一時停止中']}
const t=k=>labels[k][lang], hint=$('#hint'),stage=$('#stage'),shelf=$('#shelf'),audio=$('#music'),pane=$('#pane'),lines=$('#lines'),menu=$('#menu'),results=$('#results'),find=$('#find'),input=$('#query'),dock=$('#dock')
function tip(el,id){el.title=t(id);el.setAttribute('aria-label',t(id))}
all('[data-t]').forEach(el=>el.textContent=t(el.dataset.t))
all('[data-tip]').forEach(el=>tip(el,el.dataset.tip))
input.placeholder=t('search');tip(input,'search');tip(stage,'tip')
const records=[
['After the Rain','North Window','#c8dddf','#f3c1a9','One drop on the sill|Two on my sleeve|The last bus sighs|The clouds take leave|Neon in a puddle|A shoe cuts through|Every little streetlight|Splits in two'],
['Paper Orbit','The Index','#f6c7af','#e4cfd2','I fold the corners in|You clear a space|A little paper moon|Above the plates|Once around the table|Twice around the light|One more crooked orbit|Then we say goodnight'],
['Night Signal','Studio Eight','#d6cfe6','#ecc9b7','One room still awake|Five floors below|A kettle starts to sing|A radio|Three notes through the wall|I tap out two|You leave the light on|I do too'],
['Tidal Forms','Mara Field','#c0dce6','#f3ddc2','Leave your shoes here|Where the grass gives way|Follow the silver line|Around the bay|The tide turns slowly|The boats lean in|We lose our footprints|And begin again'],
['Soft Geometry','Mono Type','#eee1ab','#bbd9d2','Rings from a coffee cup|Cut through the square|A table set for two|An extra chair|Your pencil finds a curve|Between the lines|I draw a little door|You draw the sky'],
['Solar Hours','Daymark','#f8d591','#f2c8b2','Sun on the dashboard|Dust in the air|A map in the glove box|We leave it there|The afternoon stretches|Over the pass|One orange circle|Caught in the glass'],
['Offset','Field Notes','#ccdae0','#cfc5bf','You count in fours|I count in threes|The brass comes early|Ahead of the keys|We miss the first beat|And land on the last|You nod to the drummer|He gives it some space'],
['Violet Street','Lumen','#d7cbe2','#f8cebe','Half past seven|The shops go dark|A violet awning|Across from the park|Two bikes at the corner|One missing wheel|A strip of sky|Between the steel'],
['Open Water','Low Coast','#c9d9ce','#efdfc9','Out past the harbor|The houses shrink|A gull hangs still|Above the brink|The motor quiets|We drift awhile|The shore is just a line|A crooked smile']
].map(([title,artist,air,sand,text],id)=>({title,artist,air,sand,lines:text.split('|'),id,img:'records/'+id+'.jpg'}))
const modes=['classic','half','full','mini','bottom'], reduce=matchMedia('(prefers-reduced-motion:reduce)')
let mode='classic',last='classic',list=records,pos=3,goal=3,selected=3,track=3,loaded=-1,drag=null,returnId,raf=0,anim,start=0,forever=false,activeLine=-1,wheelTimer,showTimer,closeTimer,manualUntil=0
const mod=(n,l=list.length)=>(n%l+l)%l, clamp=(x,a,b)=>Math.min(b,Math.max(a,x))
function button(parent,text,fn){const el=document.createElement('button');el.textContent=text;el.onclick=fn;parent.append(el);return el}
const palette={}
const tiles=records.map(r=>{
 const el=document.createElement('div'),img=new Image();img.src=r.img;img.alt=r.title+' · '+r.artist;img.draggable=false;el.className='album';el.dataset.id=r.id;el.style.setProperty('--cover','url('+r.img+')');el.append(img);stage.append(el)
 img.decode().then(()=>{
  const ctx=document.createElement('canvas').getContext('2d');ctx.canvas.width=6;ctx.canvas.height=12;ctx.drawImage(img,0,0,6,12)
  const pix=ctx.getImageData(0,0,6,12).data
  palette[r.id]=Array.from({length:6},(_,i)=>{
   let sum=[0,0,0];for(let j=0;j<12;j++)sum=sum.map((v,k)=>v+pix[(j*6+i)*4+k])
   return 'rgb('+sum.map(v=>Math.round(v/15)).join(',')+')'
  })
 }).catch(()=>{})
 return el
})
function draw(){
 const mid=Math.round(pos),id=list[mod(mid)].id
 if(id!==selected){selected=id;caption()}
 $('#count').textContent=String(mod(mid)+1).padStart(2,'0')+' / '+String(list.length).padStart(2,'0')
 const mini=mode==='mini',w=stage.offsetWidth,h=mini?123:stage.offsetHeight-36
 const spacing=Math.max(.215,Math.min(.401,(w/h-.97)/6.3))
 list.forEach((r,i)=>{
   const el=tiles[r.id],d=mod(i-pos+list.length/2)-list.length/2,a=Math.abs(d),u=Math.min(1,a),sign=Math.sign(d)
   const x=mini?d*126:sign*h*(u*.75+Math.max(a-1,0)*spacing)
   const rot=mini?0:-sign*(38*u+Math.min(5,Math.max(0,a-1)*2))
   const scale=mini?1:1-.09*u-.022*Math.max(a-1,0)
   const lift=drag?.vertical&&drag.id===r.id?drag.lift:0
   el.style.transform='translate3d('+x+'px,'+lift+'px,0) perspective('+(h*3.9)+'px) rotateY('+rot+'deg) scale('+scale+')'
   el.style.zIndex=String(Math.round(100-a*10))
   el.style.opacity=String(clamp((list.length/2-a)*2,0,1))
 })
}
function stop(){cancelAnimationFrame(raf);raf=0;anim=null;clearTimeout(wheelTimer);clearTimeout(returnId)}
function glide(to,vel=0){
 stop();goal=to
 const delta=to-pos
 if(reduce.matches||Math.abs(delta)<.001){pos=to;draw();return}
 const duration=Math.min(680,185+110*Math.sqrt(Math.abs(delta)))
 const slope=vel?clamp(vel*duration/delta,0,3):1.75,initial=pos
 start=performance.now()
 anim=now=>{
  const u=clamp((now-start)/duration,0,1)
  pos=initial+delta*u*(slope+(3-2*slope)*u+(slope-2)*u*u);draw()
  if(u<1)raf=requestAnimationFrame(anim)
  else{pos=goal;anim=null;raf=0;draw()}
 }
 raf=requestAnimationFrame(anim)
}
function focusRecord(id,vel=0){
 const index=list.findIndex(r=>r.id===id)
 if(index<0)return
 glide(Math.round(pos+mod(index-pos+list.length/2)-list.length/2),vel)
}
function follow(){clearTimeout(returnId);if(!forever&&!audio.paused)returnId=setTimeout(()=>{if(!drag&&!forever&&!audio.paused)focusRecord(track)},2650)}
function caption(){
 const r=records[selected]
 $('#caption h1').textContent=r.title;$('#caption div').textContent=r.artist
 document.body.style.setProperty('--air',r.air);document.body.style.setProperty('--sand',r.sand)
 sync()
}
function instruction(){hint.textContent=t(!pane.hidden?'seek':mode==='bottom'?'bottom':mode==='mini'?'mini':matchMedia('(pointer:coarse)').matches?'touch':'tip')}
function closeMenus(){menu.hidden=true;results.hidden=true;find.hidden=true;$('#more').setAttribute('aria-expanded',false);$('#filter').setAttribute('aria-expanded',false)}
function setMode(m){
 closeMenus();hideLyrics();drag=null;stop();pos=goal=Math.round(pos)
 if(mode!=='bottom')last=mode
 mode=m;document.body.dataset.mode=m
 shelf.inert=m==='bottom';dock.inert=m!=='bottom'
 all('#layouts button').forEach((el,i)=>el.setAttribute('aria-pressed',modes[i]===m))
 if(m==='bottom'&&loaded<0){track=selected;sync()}
 if(m==='bottom'){dock.classList.add('open');clearTimeout(showTimer);showTimer=setTimeout(()=>dock.classList.remove('open'),2600)}
 if(m==='mini'&&loaded>=0&&list.some(r=>r.id===track))focusRecord(track)
 instruction();draw()
}
function modeButton(p,m){return button(p,m[0].toUpperCase()+m.slice(1),()=>setMode(m))}
modes.forEach(m=>modeButton($('#layouts'),m))
$('#minus').onclick=()=>setMode('bottom');$('#restore').onclick=()=>setMode(last)
function popup(filter){
 const open=menu.hidden||menu.dataset.for!==(filter?'filter':'more')
 closeMenus();if(!open)return
 menu.dataset.for=filter?'filter':'more';menu.hidden=false;menu.style.left=filter?'14px':'auto';menu.style.right=filter?'auto':'14px';menu.replaceChildren()
 $(filter?'#filter':'#more').setAttribute('aria-expanded',true)
 if(!filter){modes.forEach(m=>modeButton(menu,m).setAttribute('aria-pressed',mode===m));return}
 for(const key of ['all','fav'])button(menu,t(key),()=>applyFilter(key)).setAttribute('aria-pressed',key===(list===records?'all':'fav'))
}
function applyFilter(key){
 stop();closeMenus();const id=selected
 list=key==='fav'?records.filter(r=>[0,3,5,7].includes(r.id)):records
 tiles.forEach((el,i)=>el.hidden=!list.includes(records[i]))
 pos=goal=Math.max(0,list.indexOf(records[id]));$('#filter span').textContent=t(key);draw()
}
$('#more').onclick=()=>popup(false);$('#filter').onclick=()=>popup(true)
function matches(){
 const q=input.value.trim().toLocaleLowerCase()
 return records.filter(r=>(r.title+' '+r.artist).toLocaleLowerCase().includes(q))
}
function jump(r){if(!r)return;applyFilter('all');forever=true;focusRecord(r.id)}
$('#search').onclick=()=>{closeMenus();input.value='';find.hidden=false;input.focus()}
$('#cancel').onclick=closeMenus
input.oninput=()=>{
 results.replaceChildren();results.hidden=!input.value.trim()
 for(const r of matches())button(results,r.title+' · '+r.artist,()=>jump(r))
 if(!results.children.length)results.innerHTML='<div class="empty">'+t('empty')+'</div>'
}
find.onsubmit=e=>{e.preventDefault();if(input.value.trim())jump(matches()[0]);else closeMenus()}
const pa='<svg viewBox="0 0 24 24"><path d="M5 3h5v18H5zM14 3h5v18h-5z"/></svg>',pl='<svg viewBox="0 0 24 24"><path d="M5 3.6Q5 2 6.6 3L21 11Q22.6 12 21 13L6.6 21Q5 22 5 20.4Z"/></svg>'
function sync(){
 const live=!audio.paused,r=records[track]
 for(const k of ['play','toggle']){
  const el=$('#'+k);el.innerHTML=live?pa:pl;tip(el,live?'pause':'play')
 }
 $('#status').textContent=loaded<0?t('listen'):t(live?'playing':'paused')+' · '+r.title
 for(const k of ['tile','dockplay']){const el=$('#'+k);el.querySelector('img').src=r.img;el.setAttribute('aria-label',t(live?'pause':'play')+' · '+r.title)}
 $('#dockplay b').textContent=r.title
}
function load(id){
 track=id
 if(loaded!==id){loaded=id;audio.src='records/'+id+'.mp3';audio.volume=.52;activeLine=-1;if(!pane.hidden)paintLyrics()}
 sync()
}
function resume(){audio.play().catch(err=>{if(err.name!=='AbortError')hint.textContent=t('error')})}
function play(id){forever=false;load(id);focusRecord(id);resume()}
function toggle(){if(mode!=='bottom'&&pane.hidden&&selected!==track&&audio.paused)play(selected);else if(!audio.paused)audio.pause();else if(loaded<0)play(selected);else resume()}
function skip(n){const idx=list.indexOf(records[loaded<0?selected:track]);play(list[mod((idx<0?Math.round(pos):idx)+n)].id)}
$('#play').onclick=$('#toggle').onclick=$('#dockplay').onclick=toggle
$('#status').onclick=()=>loaded<0?play(selected):focusRecord(track)
for(const [key,src,n] of [['back','prev',-1],['forward','next',1]]){
 $('#'+key).innerHTML=$('#'+src).innerHTML;tip($('#'+key),src);$('#'+key).onclick=$('#'+src).onclick=()=>skip(n)
}
audio.onplay=audio.onpause=sync
function light(){
 if(pane.hidden||!isFinite(audio.duration))return
 const i=clamp(Math.floor(8*audio.currentTime/audio.duration),0,7)
 if(i===activeLine||!lines.children[i])return
 activeLine=i;Array.from(lines.children).forEach((e,j)=>e.classList.toggle('lit',j===i))
 const el=lines.children[i];if(performance.now()>manualUntil)lines.scrollTo({top:el.offsetTop-lines.offsetTop-lines.clientHeight*.44,behavior:reduce.matches?'instant':'smooth'})
}
function paintLyrics(){
 const r=records[track];$('.top img').src=r.img;$('.top b').textContent=r.title;$('.top small').textContent=r.artist
 lines.replaceChildren();activeLine=-1;manualUntil=0
 r.lines.forEach((str,i)=>button(lines,str,()=>{
  const seek=()=>{if(track===r.id&&isFinite(audio.duration)){manualUntil=0;audio.currentTime=audio.duration*i/8+.012;activeLine=-1;light()}}
  if(isFinite(audio.duration))seek();else audio.addEventListener('loadedmetadata',seek,{once:true})
  resume()
 }))
 light()
}
function showLyrics(){clearTimeout(closeTimer);closeMenus();pane.classList.remove('leaving');pane.hidden=false;if(loaded<0)load(selected);paintLyrics();instruction()}
function hideLyrics(){if(pane.hidden)return;pane.classList.add('leaving');clearTimeout(closeTimer);closeTimer=setTimeout(()=>{pane.hidden=true;pane.classList.remove('leaving');instruction()},reduce.matches?0:190)}
$('#words').onclick=showLyrics;$('#hide').onclick=hideLyrics
lines.onwheel=lines.ontouchmove=()=>{manualUntil=performance.now()+2100}
audio.onloadedmetadata=audio.ontimeupdate=light
for(const meter of all('.meter'))for(let i=0;i<6;i++)meter.append(document.createElement('i'))
setInterval(()=>{
 if(mode!=='bottom'||document.hidden)return
 const sec=audio.currentTime/(audio.duration||20)*32
 all('.meter i').forEach((e,j)=>{
   const i=j%6
   e.style.setProperty('--tone',palette[track]?.[i]||'#366b7a')
   e.style.height=(audio.paused||reduce.matches?24:25+56*Math.abs(Math.sin(sec*Math.PI+i*.8+track)*Math.cos(sec*.8-i*.7)))+'%'
 })
},90)
let tapAt=0,tapId=-1
function gestures(el,isDock=false){
 el.onpointerdown=e=>{
   if(e.button!==0||!e.isPrimary||drag)return
   const id=Number(e.target.closest('.album')?.dataset.id??(isDock?track:selected))
   if(!isDock){stop();forever=false}
   drag={x:e.clientX,y:e.clientY,p:pos,last:pos,v:0,at:e.timeStamp,id,pointer:e.pointerId,vertical:false,moved:false,lift:0}
   el.setPointerCapture(e.pointerId)
 }
 el.onpointermove=e=>{
   if(!drag||drag.pointer!==e.pointerId)return
   const dx=e.clientX-drag.x,dy=e.clientY-drag.y
   if(!drag.moved){if(Math.hypot(dx,dy)<5)return;drag.moved=true;drag.vertical=Math.abs(dy)>Math.abs(dx)}
   if(drag.vertical){drag.lift=clamp(dy*.32,-32,14);if(isDock)el.style.translate='0 '+drag.lift+'px';else draw();return}
   if(isDock)return
   pos=drag.p-dx/clamp(stage.clientWidth*.19,78,162)
   const dt=Math.max(1,e.timeStamp-drag.at);drag.v+=((pos-drag.last)/dt-drag.v)*(1-Math.exp(-dt/38));drag.last=pos;drag.at=e.timeStamp;draw()
 }
 function finish(e,cancel){
   if(!drag||drag.pointer!==e.pointerId)return
   const d=drag;drag=null;el.style.translate=''
   if(!isDock)draw()
   if(cancel){if(!isDock)glide(Math.round(d.p));return}
   if(d.vertical&&e.clientY-d.y< -32){if(!isDock)glide(Math.round(pos));showLyrics();return}
   if(isDock){if(!d.moved)toggle();return}
   if(d.moved){
     let v=e.timeStamp-d.at>100?0:d.v*Math.exp(-(e.timeStamp-d.at)/55)
     const dx=e.clientX-d.x
     let target=Math.round(pos+clamp(v*148,-3,3))
     if(Math.abs(dx)>56&&target===Math.round(d.p))target-=Math.sign(dx)
     glide(target,v);follow();return
   }
   if(tapId===d.id&&e.timeStamp-tapAt<420){tapId=-1;play(d.id)}
   else{tapId=d.id;tapAt=e.timeStamp;focusRecord(d.id);follow()}
 }
 el.onpointerup=e=>finish(e,false);el.onpointercancel=el.onlostpointercapture=e=>finish(e,true)
}
gestures(stage);gestures($('#tile'),true)
$('#tile').onclick=e=>{if(e.detail===0)toggle()}
$('#tile').oncontextmenu=e=>{e.preventDefault();setMode(last)}
$('#hover').oncontextmenu=$('#tile').oncontextmenu
stage.addEventListener('wheel',e=>{
 if(e.ctrlKey||!pane.hidden||drag)return
 e.preventDefault();forever=false
 const delta=Math.abs(e.deltaX)>Math.abs(e.deltaY)?e.deltaX:e.deltaY
 const to=(wheelTimer?goal:pos)+clamp(delta*[1/100,1/3,4][e.deltaMode],-3,3)
 glide(to);wheelTimer=setTimeout(()=>{wheelTimer=0;glide(Math.round(goal));follow()},115)
},{passive:false})
document.addEventListener('pointerdown',e=>{
 if(!e.target.closest('.toolbar,.popup'))closeMenus()
 if(!pane.hidden&&!pane.contains(e.target)&&!e.target.closest('#words'))hideLyrics()
})
document.addEventListener('keydown',e=>{
 if(e.key==='Escape'){if(!pane.hidden)hideLyrics();else if(!find.hidden||!menu.hidden)closeMenus();else if(['bottom','mini'].includes(mode))setMode(mode==='mini'?'classic':last);else{forever=false;focusRecord(track)};return}
 if(e.target===input||e.altKey||e.ctrlKey||e.metaKey)return
 if(e.key==='ArrowLeft'||e.key==='ArrowRight'){e.preventDefault();const n=e.key==='ArrowRight'?1:-1;if(mode==='bottom'||!pane.hidden)skip(n);else{forever=false;glide(Math.round(goal)+n);follow()}}
 if(e.key==='ArrowUp'){e.preventDefault();mode==='mini'?setMode('classic'):showLyrics()}
 if(e.target.closest('button,a'))return
 if(e.key==='Enter')play(selected)
 if(e.code==='Space'){e.preventDefault();toggle()}
})
new ResizeObserver(draw).observe(stage)
const initialMode=new URLSearchParams(location.search).get('mode')
applyFilter('all');caption();setMode(modes.includes(initialMode)?initialMode:'classic')
