using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Shelf
{
    // Measure the presented cover relative to the two visible edges, not just
    // DOM coordinates. A native clipping region can lag or lead WebView2.
    async Task<bool> VerifyDragFrames(){
        var reports=new List<object>();
        var area=verificationScreen.WorkingArea;
        var core=view.CoreWebView2;
        Desktop.SetPinned(Handle,true);
        await Task.Delay(400);
        var y=json.Deserialize<double>(await core.ExecuteScriptAsync(@"(()=>{
            finishWheel();stopRoll();cursor=index=0;draw();holdAlbums('probe');
            const card=posed.find(p=>p.position===0).card;
            const marker=document.createElement('i');
            marker.style.cssText='position:absolute;top:40%;height:20%;left:50%;width:6px;background:#ff00ee';
            card.append(marker);
            const r=marker.getBoundingClientRect();
            const strip=document.createElement('div');
            strip.style.cssText='position:absolute;inset:15px 0 auto;height:16px;background:#007bff;z-index:9999';
            document.querySelector('main').append(strip);
            return r.top+r.height/2;
        })()"));
        bool passed=true;
        foreach(var mode in new[]{"classic","half"}){
            ChangeWidth(mode,true);
            int width=ModeWidth(area),top=area.Top+60;
            var origin=new Rectangle(area.Left+(area.Width-width)/2,top,width,Height);
            PlaceShelf(origin);
            await Task.Delay(300);
            var start=new Point(origin.Left+width/2,top+20);
            BeginWindowDrag(start);
            var offsets=new List<int>();
            var widths=new List<int>();
            var errors=new List<int>();
            int stale=0,lastEdge=-1,lastTarget=-1;
            int missing=0,releaseMisses=0,diagonalMisses=0,edgeMisses=0;
            int scanHeight=(int)Math.Round(y*scale)-(int)Math.Round(22*scale)+1;
            using(var bmp=new Bitmap(area.Width,scanHeight))
            using(var g=Graphics.FromImage(bmp)){
                var row=new int[area.Width*2];
                Action scan=()=>{
                    CaptureBand(g,area.Left,ScreenBounds().Top+(int)Math.Round(22*scale),bmp.Size);
                    var bits=bmp.LockBits(new Rectangle(Point.Empty,bmp.Size),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    System.Runtime.InteropServices.Marshal.Copy(bits.Scan0,row,0,area.Width);
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bits.Scan0,bits.Stride*(scanHeight-1)),row,area.Width,area.Width);
                    bmp.UnlockBits(bits);
                };
                Func<bool> aligned=()=>{
                    int l=Array.IndexOf(row,unchecked((int)0xff007bff),0,area.Width);
                    int r=Array.LastIndexOf(row,unchecked((int)0xff007bff),area.Width-1,area.Width);
                    int expected=ScreenBounds().Left-area.Left+width/2;
                    return l>=0 && Math.Abs((l+r+1)/2-expected)<=2;
                };
                for(int i=0;i<68;i++){
                    MoveDragCursor(new Point(start.X+(int)Math.Round(270*Math.Sin(i*Math.PI/33)),start.Y));
                    await Task.Delay(8);
                    DwmFlush();
                    scan();
                    int l=Array.IndexOf(row,unchecked((int)0xff007bff),0,area.Width),r=Array.LastIndexOf(row,unchecked((int)0xff007bff),area.Width-1,area.Width);
                    int center=Array.IndexOf(row,unchecked((int)0xffff00ee),area.Width)-area.Width;
                    if(l<0 || center<0){missing++;continue;}
                    int target=ScreenBounds().Left-area.Left;
                    errors.Add(Math.Abs((l+r+1)/2-target-width/2));
                    if(l==lastEdge && Math.Abs(target-lastTarget)>2)stale++;
                    lastEdge=l;lastTarget=target;
                    widths.Add(r-l+1);offsets.Add(center-(l+r)/2);
                }
                for(int i=0;i<28;i++){
                    MoveDragCursor(new Point(start.X+8*i,start.Y+5*i));
                    await Task.Delay(8);
                    DwmFlush();scan();
                    if(!aligned())diagonalMisses++;
                }
                MoveDragCursor(new Point(start.X+185,start.Y));
                await Task.Delay(150);
                await Command("dragEnd:instant");
                for(int i=0;i<10;i++){
                    DwmFlush();scan();
                    if(!aligned())releaseMisses++;
                }
                if(Screen.AllScreens.Length==1)foreach(bool right in new[]{false,true}){
                    var before=ScreenBounds();
                    var grab=new Point(before.Left+width/2,top+20);
                    int prior=resizeEvents;
                    BeginWindowDrag(grab);
                    int edge=right?area.Right-width:area.Left;
                    for(int d=0;d<=60;d+=10)
                        MoveDragCursor(new Point(edge+width/2+(right?d:-d),grab.Y));
                    await Command("dragEnd");
                    await Task.Delay(320);
                    DwmFlush();scan();
                    if(resizeEvents!=prior || ScreenBounds().Left!=edge || !aligned() || Region==null)edgeMisses++;
                }
            }
            int jitter=offsets.Count==0?-1:offsets.Max()-offsets.Min();
            int widthDrift=widths.Count==0?-1:widths.Max()-widths.Min();
            errors.Sort();
            reports.Add(new {mode,frames=offsets.Count,missing,jitter,widthDrift,stale,diagonalMisses,releaseMisses,edgeMisses,
                meanErrorPx=errors.Count==0?-1:Math.Round(errors.Average(),2),
                p95ErrorPx=errors.Count==0?-1:errors[(errors.Count-1)*95/100]});
            passed &= missing==0 && widthDrift<=2 && jitter<=2 && stale<=3 && diagonalMisses<=2 &&
                releaseMisses==0 && edgeMisses==0 && errors.Count>0 && errors.Average()<=4;
        }
        File.WriteAllText(Path.Combine(profile,"drag-frames.json"),json.Serialize(reports));
        return passed;
    }
}
