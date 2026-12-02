using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Shelf
{
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint operation);
    static void CaptureBand(Graphics target,int x,int y,Size size){
        var screen=GetDC(IntPtr.Zero);var dst=target.GetHdc();
        try{if(!BitBlt(dst,0,0,size.Width,size.Height,screen,x,y,0x40CC0020))throw new InvalidOperationException("Desktop capture failed");}
        finally{target.ReleaseHdc(dst);ReleaseDC(IntPtr.Zero,screen);}
    }

    // One desktop scanline per presented frame. The blue bar spans the renderer,
    // green marks the shelf's layout center, and the backdrop is dark gray.
    async Task<bool> VerifyWidthFrames(){
        var area=Screen.FromRectangle(ScreenBounds()).WorkingArea;
        var band=new Rectangle(area.Left,ScreenBounds().Top,area.Width,Height);
        var reports=new List<object>();
        bool passed=true;
        using(var backdrop=new Form {FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=false,
                StartPosition=FormStartPosition.Manual,Bounds=band,BackColor=Color.FromArgb(44,44,44)}){
            backdrop.TopMost=true;backdrop.Show();Owner=backdrop;Desktop.SetPinned(Handle,true);Activate();view.Focus();
            var albumY=json.Deserialize<double>(await view.CoreWebView2.ExecuteScriptAsync(@"(()=>{
                const strip=document.createElement('div'),center=document.createElement('div');
                strip.style.cssText='position:absolute;left:0;right:0;top:18px;height:12px;background:#007bff;z-index:9998;pointer-events:none';
                center.style.cssText='position:absolute;left:50%;top:17px;width:10px;height:13px;background:#00ff44;z-index:9999;pointer-events:none';
                document.querySelector('main').append(strip,center);
                const blue=document.createElement('div');
                blue.style.cssText='position:absolute;left:0;right:0;height:8px;background:#007bff;z-index:1900;pointer-events:none';
                blue.style.top=(50-stage.getBoundingClientRect().top)+'px';stage.append(blue);
                for(const side of ['left','right']){
                    const edge=center.cloneNode();edge.style.left='auto';edge.style[side]='15px';
                    edge.style.background='#ff7700';center.parentNode.append(edge);
                }
                finishWheel();stopRoll();cursor=index=Math.round(cursor);draw();
                const card=posed.find(p=>p.position===cursor).card;
                const marker=document.createElement('i');
                marker.style.cssText='position:absolute;top:44%;height:12%;left:50%;width:6px;background:#ff00ee;pointer-events:none';
                card.append(marker);const r=marker.getBoundingClientRect();return r.top+r.height/2;
            })()"));
            await Task.Delay(300);
            var dir=Path.Combine(Path.GetTempPath(),"Self-Coverflow-width-frames");
            Directory.CreateDirectory(dir);
            var screens=Screen.AllScreens;
            foreach(var screen in screens)
            foreach(double fy in new[]{0.0,.5,1.0})
            foreach(double fx in new[]{0.0,.5,1.0}){
                if(Environment.GetCommandLineArgs().Contains("--width-quick") && (fx!=.5 || fy!=0))continue;
                area=screen.WorkingArea;verificationScreen=screen;
                var position=new Point(area.X+(int)((area.Width-ModeWidth(area))*fx),area.Y+(int)((area.Height-Height)*fy));
                MoveWithSnap(position,area);
                band=new Rectangle(area.Left,ScreenBounds().Top,area.Width,Height);backdrop.Bounds=band;
                await Task.Delay(190);
                string previous="classic";
                foreach(var mode in new[]{"wide","half","classic","half","wide","classic","interrupted"}){
                    bool interrupted=mode=="interrupted";
                    var from=ScreenBounds();
                    var y=band.Top+(int)Math.Round(24*scale);
                    var depth=(int)Math.Round(54*scale)-(y-band.Top);
                    var albumDepth=(int)Math.Round(albumY*scale)-(y-band.Top);
                    var readyCapture=new TaskCompletionSource<bool>();
                    bool done=false;
                    var frames=Task.Run(()=>{
                        var rows=new List<int[]>();
                        using(var bmp=new Bitmap(band.Width,albumDepth+1))
                        using(var g=Graphics.FromImage(bmp)){
                            var pixels=new int[band.Width*3];
                            var timeout=Stopwatch.StartNew();
                            while(!System.Threading.Volatile.Read(ref done) && timeout.ElapsedMilliseconds<4000){
                                DwmFlush();
                                CaptureBand(g,band.Left,y,bmp.Size);
                                var bits=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                                Marshal.Copy(bits.Scan0,pixels,0,band.Width);
                                Marshal.Copy(IntPtr.Add(bits.Scan0,bits.Stride*depth),pixels,band.Width,band.Width);
                                Marshal.Copy(IntPtr.Add(bits.Scan0,bits.Stride*albumDepth),pixels,band.Width*2,band.Width);bmp.UnlockBits(bits);
                                rows.Add((int[])pixels.Clone());readyCapture.TrySetResult(true);
                            }
                        }
                        return rows;
                    });
                    await Task.WhenAny(readyCapture.Task,frames);
                    await view.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-size="+(interrupted?"wide":mode)+"]').click()");
                    if(interrupted){
                        await Task.Delay(90);
                        await view.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-size=half]').click()");
                        await Task.Delay(65);
                        await view.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-size=classic]').click()");
                    }
                    await Task.Delay(650);System.Threading.Volatile.Write(ref done,true);
                    var rowsCaptured=await frames;var to=ScreenBounds();
                    int blanks=0,reversals=0,missingCenter=0,centerReversals=0,maxCenterError=0,missingControls=0;
                    int oldLeft=-1,oldRight=-1,oldCenter=-1,asymmetricGlow=0,detachedGlow=0,maxGlowError=0,exposedBacking=0;
                    int albumJitter=0,oldAlbum=-1,missingAlbum=0,anchorJitter=0;
                    using(var image=new Bitmap(band.Width,rowsCaptured.Count)){
                        for(int i=0;i<rowsCaptured.Count;i++){
                            var row=rowsCaptured[i];int left=-1,right=-1,center=-1,count=0,controls=0;
                            int album=Array.IndexOf(row,unchecked((int)0xffff00ee),band.Width*2,band.Width);
                            if(album<0)missingAlbum++;else album-=band.Width*2;
                            for(int x=0;x<band.Width;x++){
                                int pixel=row[x]&0xffffff;
                                if(pixel==0x007bff || pixel==0x00ff44 || pixel==0xff7700){
                                    if(left<0)left=x;right=x;count++;
                                    if(pixel==0x00ff44 && center<0)center=x;
                                    if(pixel==0xff7700)controls++;
                                }
                            }
                            if(left<0 || right-left+1-count>3)blanks++;
                            if(center<0)missingCenter++;
                            if(controls<2*(int)(8*scale))missingControls++;
                            if(left>=0 && right>left){
                                // The region is open during animation. Outside the visible
                                // shelf the desktop backdrop must remain unobscured.
                                if((left>18 && (row[left-18]&0xffffff)!=0x2c2c2c) ||
                                    (right+18<band.Width && (row[right+18]&0xffffff)!=0x2c2c2c))exposedBacking++;
                                int fade=Math.Max(1,(int)Math.Round((right-left+1)*.04));
                                bool asymmetric=false,detached=false;
                                foreach(double fraction in new[]{.15,.5,.85}){
                                    int inset=(int)Math.Round(fade*fraction);
                                    int l=(row[band.Width+left+inset]>>16)&255,r=(row[band.Width+right-inset]>>16)&255;
                                    int expected=(int)Math.Round(255*(1-fraction));
                                    int error=Math.Max(Math.Abs(l-expected),Math.Abs(r-expected));
                                    maxGlowError=Math.Max(maxGlowError,error);asymmetric|=Math.Abs(l-r)>20;detached|=error>28;
                                }
                                if(asymmetric)asymmetricGlow++;if(detached)detachedGlow++;
                            }
                            if(center>=0 && left>=0)maxCenterError=Math.Max(maxCenterError,Math.Abs(center-(left+right)/2));
                            if(i>0 && left>=0 && oldLeft>=0){
                                if(!interrupted && ((left-oldLeft)*Math.Sign(to.Left-from.Left)<0 || (right-oldRight)*Math.Sign(to.Right-from.Right)<0))reversals++;
                                int direction=Math.Sign(to.Left+to.Right-from.Left-from.Right);
                                bool fixedCenter=fx==.5 && (interrupted || direction==0);
                                if(center>=0 && oldCenter>=0 && ((!interrupted && (center-oldCenter)*direction<0) || (fixedCenter && center!=oldCenter)))centerReversals++;
                                if(album>=0 && oldAlbum>=0 && ((!interrupted && (album-oldAlbum)*direction<0) || (fixedCenter && album!=oldAlbum)))albumJitter++;
                                if((fx==0 && left!=oldLeft) || (fx==1 && right!=oldRight))anchorJitter++;
                            }
                            oldLeft=left;oldRight=right;oldCenter=center;oldAlbum=album;
                            // Retain only instrument colors in the diagnostic image.
                            for(int x=0;x<band.Width;x++){
                                int c=row[x]&0xffffff;
                                if(c!=0x007bff && c!=0x00ff44 && c!=0xff7700)row[x]=unchecked((int)0xff2c2c2c);
                            }
                            var bits=image.LockBits(new Rectangle(0,i,image.Width,1),System.Drawing.Imaging.ImageLockMode.WriteOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            Marshal.Copy(row,0,bits.Scan0,band.Width);image.UnlockBits(bits);
                        }
                        image.Save(Path.Combine(dir,screen.DeviceName.Substring(screen.DeviceName.LastIndexOf((char)92)+1)+"-"+fx+"-"+fy+"-"+previous+"-"+mode+".png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                    passed &= rowsCaptured.Count>=8 && blanks==0 && reversals==0 && missingCenter==0 && centerReversals==0 &&
                        maxCenterError<8 && missingControls==0 && asymmetricGlow==0 && detachedGlow==0 && exposedBacking==0 &&
                        !revealingWidth && to.Width==ModeWidth(area) && to.Y==from.Y && area.Contains(to) && albumJitter==0 && anchorJitter==0 && missingAlbum==0;
                    reports.Add(new {monitor=screen.DeviceName,fx,fy,previous,mode,frames=rowsCaptured.Count,blanks,reversals,missingCenter,centerReversals,maxCenterError,missingControls,asymmetricGlow,detachedGlow,maxGlowError,exposedBacking,albumJitter,anchorJitter,missingAlbum});previous=mode;
                }
            }
            File.WriteAllText(Path.Combine(dir,"report.json"),json.Serialize(reports));
            Owner=null;
        }
        return passed;
    }
}
