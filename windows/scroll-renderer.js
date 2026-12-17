'use strict';
window.shelfRenderer=(()=>{
  // Use one GPU surface while the shelf moves. Keep native buttons for input,
  // accessibility, idle artwork, and the fallback on machines without WebGL.
  const rollCanvas=document.createElement('canvas');
  rollCanvas.style.cssText='position:absolute;inset:0;width:100%;height:100%;pointer-events:none';
  rollCanvas.hidden=true;rollCanvas.setAttribute('aria-hidden','true');
  stage.insertBefore(rollCanvas,covers);
  const sleeveTiles=new Map();
  let surfaceWidth=0,surfaceHeight=0,surfaceRatio=1;
  let gl=null,uniforms=null,gpuFailed=false,primeJob=0;
  const canRender=()=>source==='apple' || isCatalog();
  function primeVisibleSleeves(){
    if(!canRender() || primeJob || gpuFailed || motion || document.hidden || reducedMotion.matches || !window.requestIdleCallback)return;
    let i=0;
    const batch=deadline=>{
      primeJob=0;
      if(!canRender() || gpuFailed || motion || document.hidden || !surfaceWidth || !posed.length)return;
      try{
        if(!gl)initRollGpu();
        const end=Math.min(i+2,posed.length);
        while(i<end && deadline.timeRemaining()>3)sleeveTile(posed[i++].card);
        if(i<posed.length)primeJob=requestIdleCallback(batch);
      }catch{gpuFailed=true;clearTiles();}
    };
    primeJob=requestIdleCallback(batch);
  }
  function nativeFaces(){
    if(!rollCanvas.hidden){rollCanvas.hidden=true;covers.style.visibility='';placeCoverButtons();return true;}
  }
  function clearTiles(){
    if(gl)for(const tile of sleeveTiles.values())gl.deleteTexture(tile.texture);
    sleeveTiles.clear();
  }
  rollCanvas.addEventListener('webglcontextlost',e=>{e.preventDefault();nativeFaces();gl=null;uniforms=null;sleeveTiles.clear();gpuFailed=true;});
  rollCanvas.addEventListener('webglcontextrestored',()=>{gpuFailed=false;});
  function initRollGpu(){
    gl=rollCanvas.getContext('webgl',{alpha:false,antialias:false,depth:false,stencil:false});
    if(!gl)throw new Error('WebGL unavailable');
    const program=gl.createProgram();
    function attach(type,source){
      const shader=gl.createShader(type);gl.shaderSource(shader,source);gl.compileShader(shader);
      if(!gl.getShaderParameter(shader,gl.COMPILE_STATUS))throw new Error(gl.getShaderInfoLog(shader));
      gl.attachShader(program,shader);gl.deleteShader(shader);
    }
    attach(gl.VERTEX_SHADER,`
      attribute vec2 uv;
      uniform vec2 viewport;
      uniform vec4 rect;
      uniform vec4 pose;
      varying vec2 texCoord;
      void main(){
        vec2 p=rect.xy+rect.zw*uv;
        float w=1.0+p.x*pose.w/680.0;
        float x=pose.x+pose.y*p.x*pose.z;
        float y=viewport.y*.02+pose.y*p.y;
        gl_Position=vec4(2.0*x/viewport.x, .08*w-2.0*y/viewport.y, 0.0, w);
        texCoord=uv;
      }`);
    attach(gl.FRAGMENT_SHADER,`
      precision mediump float;
      uniform sampler2D art; varying vec2 texCoord;
      void main(){gl_FragColor=texture2D(art,texCoord);}
    `);
    gl.linkProgram(program);
    if(!gl.getProgramParameter(program,gl.LINK_STATUS))throw new Error(gl.getProgramInfoLog(program));
    gl.useProgram(program);
    const buffer=gl.createBuffer();gl.bindBuffer(gl.ARRAY_BUFFER,buffer);
    gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([0,0,1,0,0,1,1,1]),gl.STATIC_DRAW);
    const uv=gl.getAttribLocation(program,'uv');gl.enableVertexAttribArray(uv);gl.vertexAttribPointer(uv,2,gl.FLOAT,false,0,0);
    gl.clearColor(1,1,1,1);gl.enable(gl.BLEND);gl.blendFunc(gl.ONE,gl.ONE_MINUS_SRC_ALPHA);
    gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL,true);
    uniforms={viewport:gl.getUniformLocation(program,'viewport'),rect:gl.getUniformLocation(program,'rect'),pose:gl.getUniformLocation(program,'pose')};
  }
  function sizedCanvas(width,height){
    const canvas=document.createElement('canvas');
    canvas.width=Math.max(1,Math.ceil(width));canvas.height=Math.max(1,Math.ceil(height));
    return canvas;
  }
  function sleeveTile(card){
    const img=card.querySelector('img');
    if(img?.dataset.nativeOnly || card.classList.contains('catalog-only') || card.classList.contains('saved-album') || card.classList.contains('badge-out'))return null;
    const key=img?.complete && img.naturalWidth ? img.src : '';
    let tile=sleeveTiles.get(key);
    if(tile){sleeveTiles.delete(key);sleeveTiles.set(key,tile);return tile;}
    const size=coverSize,pad=10,reflection=Math.ceil(size*.15);
    const ratio=Math.min(2,surfaceRatio);
    const canvas=sizedCanvas((size+2*pad)*ratio,(size+2*pad+reflection)*ratio);
    const c=canvas.getContext('2d');c.scale(ratio,ratio);
    c.fillStyle='#dedee2';c.shadowColor='#22222218';c.shadowBlur=6*ratio;c.shadowOffsetY=3*ratio;
    c.beginPath();c.roundRect(pad,pad,size,size,6);c.fill();c.shadowColor='transparent';
    c.save();c.clip();
    if(key){
      const side=Math.min(img.naturalWidth,img.naturalHeight);
      c.drawImage(img,(img.naturalWidth-side)/2,(img.naturalHeight-side)/2,side,side,pad,pad,size,size);
    }else{
      c.font='36px Georgia';c.textAlign='center';c.textBaseline='middle';c.fillStyle='#97979d';c.fillText('♪',pad+size/2,pad+size/2);
    }
    c.restore();
    if(key){
      const top=pad+size+2,side=Math.min(img.naturalWidth,img.naturalHeight);
      c.save();c.beginPath();c.rect(pad,top,size,reflection);c.clip();
      c.save();c.translate(0,top+size);c.scale(1,-1);
      c.drawImage(img,(img.naturalWidth-side)/2,(img.naturalHeight-side)/2,side,side,pad,0,size,size);
      c.restore();
      const fade=c.createLinearGradient(0,top,0,top+reflection);
      fade.addColorStop(0,'rgba(0,0,0,.09)');fade.addColorStop(1,'transparent');
      c.globalCompositeOperation='destination-in';c.fillStyle=fade;c.fillRect(pad,top,size,reflection);c.restore();
    }
    const texture=gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D,texture);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
    try{gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,canvas);}
    catch(error){gl.deleteTexture(texture);throw error;}
    tile={texture,left:-size/2-pad,top:-size/2-pad,width:canvas.width/ratio,height:canvas.height/ratio};
    sleeveTiles.set(key,tile);
    if(sleeveTiles.size>Math.max(48,posed.length+12)){
      const oldest=sleeveTiles.keys().next().value;
      gl.deleteTexture(sleeveTiles.get(oldest).texture);sleeveTiles.delete(oldest);
    }
    return tile;
  }
  function paintRollSurface(poses){
    if(!canRender() || albumHolds.size || gpuFailed || !motion || departure || !surfaceWidth || !poses.length || document.hidden)return false;
    try{
      if(!gl)initRollGpu();
      gl.viewport(0,0,rollCanvas.width,rollCanvas.height);
      gl.clear(gl.COLOR_BUFFER_BIT);
      gl.uniform2f(uniforms.viewport,surfaceWidth,surfaceHeight);
      for(const p of poses.slice().sort((a,b)=>b.distance-a.distance)){
        const tile=sleeveTile(p.card),angle=p.tilt*Math.PI/180;
        if(!tile)return false;
        gl.bindTexture(gl.TEXTURE_2D,tile.texture);
        gl.uniform4f(uniforms.rect,tile.left,tile.top,tile.width,tile.height);
        gl.uniform4f(uniforms.pose,p.x,p.scale,Math.cos(angle),Math.sin(angle));
        gl.drawArrays(gl.TRIANGLE_STRIP,0,4);
      }
      rollCanvas.hidden=false;covers.style.visibility='hidden';return true;
    }catch{gpuFailed=true;clearTiles();return false;}
  }
  function resize(width,height){
    surfaceWidth=width;surfaceHeight=height;surfaceRatio=devicePixelRatio;
    rollCanvas.width=Math.ceil(width*surfaceRatio);rollCanvas.height=Math.ceil(height*surfaceRatio);
    clearTiles();
  }
  return {resize,paint:paintRollSurface,restore:nativeFaces,prime:primeVisibleSleeves};
})();
