using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

// Use only this executable's taskbar button. Never reparent Explorer windows,
// hide another application, or assume a fixed taskbar alignment or language.
internal static class TaskbarSlot
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string caption);
    [DllImport("shell32.dll")]
    static extern int GetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)]out string id);

    internal static Rectangle Locate(Rectangle monitor,Rectangle work,string path,out IntPtr owner,out AutomationElement item){
        owner=IntPtr.Zero;item=null;
        if(work.Bottom>=monitor.Bottom)return Rectangle.Empty;
        try{
            string explicitId;
            if(GetCurrentProcessExplicitAppUserModelID(out explicitId)!=0)explicitId=null;
            foreach(var cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
                IntPtr tray=IntPtr.Zero;
                while((tray=FindWindowEx(IntPtr.Zero,tray,cls,null))!=IntPtr.Zero){
                    if(!Desktop.IsWindowVisible(tray) || !Desktop.Bounds(tray).IntersectsWith(monitor))continue;
                    var root=AutomationElement.FromHandle(tray);
                    // Request one snapshot from Explorer. Per-button Current calls
                    // cross process boundaries and can span two different layouts.
                    var cache=new CacheRequest {TreeScope=TreeScope.Element};
                    cache.Add(AutomationElement.AutomationIdProperty);
                    cache.Add(AutomationElement.IsOffscreenProperty);
                    cache.Add(AutomationElement.BoundingRectangleProperty);
                    AutomationElementCollection buttons;
                    using(cache.Activate()){
                        buttons=root.FindAll(TreeScope.Descendants,new PropertyCondition(
                            AutomationElement.ControlTypeProperty,ControlType.Button));
                    }
                    foreach(AutomationElement button in buttons){
                        var id=button.Cached.AutomationId;
                        if(id.StartsWith("Appid: ",StringComparison.OrdinalIgnoreCase))id=id.Substring(7);
                        if(!String.Equals(id,path,StringComparison.OrdinalIgnoreCase) &&
                            (String.IsNullOrEmpty(explicitId) || !String.Equals(id,explicitId,StringComparison.OrdinalIgnoreCase)))continue;
                        if(button.Cached.IsOffscreen)continue;
                        var b=button.Cached.BoundingRectangle;
                        if(b.IsEmpty)continue;
                        var rect=Rectangle.Round(new RectangleF((float)b.X,(float)b.Y,(float)b.Width,(float)b.Height));
                        if(monitor.Contains(rect) && rect.Top>=work.Bottom-2 && rect.Width>=24 && rect.Height>=24 && rect.Width<=rect.Height*1.7){
                            owner=tray;item=button;return rect;
                        }
                    }
                }
            }
        }catch(Exception ex){Debug.WriteLine(ex);}
        return Rectangle.Empty;
    }

    internal static Rectangle Place(Rectangle button,double scale){
        if(button.Width<24 || button.Height<24)return Rectangle.Empty;
        int side=Math.Min((int)Math.Round(38*scale),Math.Min(button.Width,button.Height)-4);
        return new Rectangle(button.Left+(button.Width-side)/2,button.Top+(button.Height-side)/2,side,side);
    }
}

internal sealed partial class Shelf
{
    readonly System.Windows.Forms.Timer bottomTimer=new System.Windows.Forms.Timer{Interval=650};
    bool bottomActive,bottomReading,bottomSettled,restoreLyrics,keepEmbedded;
    Rectangle bottomSlot,bottomDrawer,bottomWork,bottomPill,taskbarButtonBounds;
    Rectangle bottomReturnFrame;
    string bottomReturnMode;
    bool pillVisible;
    int bottomY,bottomSession;
    bool bottomAttached;
    async Task ReadSlot(bool entering,bool native=false){
        if(bottomReading || (entering && (bottomActive || dragging)))return;
        bottomReading=true;
        int session=bottomSession;
        try{
            if(entering){
                while(windowTimer.Enabled && !IsDisposed && !Disposing && session==bottomSession)
                    await Task.Delay(16);
                if(IsDisposed || Disposing || session!=bottomSession || dragging)return;
            }
            var screen=Screen.FromRectangle(visibleFrame);
            var monitor=screen.Bounds;var area=screen.WorkingArea;
            var exe=Application.ExecutablePath;
            IntPtr tray=IntPtr.Zero;
            AutomationElement item=null;
            var button=await Task.Run(()=>TaskbarSlot.Locate(monitor,area,exe,out tray,out item));
            // Explorer may not have created the button during startup.
            for(int retry=0;entering && button.IsEmpty && retry<2;retry++){
                await Task.Delay(135);
                if(IsDisposed || Disposing || session!=bottomSession || dragging)return;
                button=await Task.Run(()=>TaskbarSlot.Locate(monitor,area,exe,out tray,out item));
            }
            if(IsDisposed || Disposing || session!=bottomSession || (!entering && !bottomActive))return;
            if(entering && (dragging || revealingWidth || windowTimer.Enabled || Screen.FromRectangle(visibleFrame).WorkingArea!=area))return;
            if(!entering && !bottomSettled)return;
            // Mini may straddle monitors. The host only needs to cover this work area.
            if(!entering && (area!=bottomWork || Left>area.Left || Right<area.Right)){
                Post(new {type="bottomExit"});return;
            }
            var slot=TaskbarSlot.Place(button,scale);
            if(slot.IsEmpty){
                if(entering){
                    Notice(Edition.Text("未找到唱片架的任务栏图标，已保留当前布局","Taskbar icon unavailable · Layout unchanged"));
                }else if(!buttonHeld && ++missingSlots>=3){
                    bottomTimer.Stop();
                    Post(new {type="bottomExit"});
                }
                return;
            }
            missingSlots=0;
            trayHandle=tray;trayButton=item;taskbarButtonBounds=button;
            if(!entering && bottomSlot==slot){
                PlaceBadge();
                return;
            }
            if(entering){
                nativeRequested=native;
                bottomReturnFrame=visibleFrame;bottomReturnMode=sizeMode;
                bottomSession++;bottomActive=true;bottomSettled=false;
                restoreLyrics=lyrics!=null && lyrics.Visible;
                keepEmbedded=miniMode && embeddedLyrics!=null;
                if(restoreLyrics)lyrics.Hide();
                Desktop.SetPinned(Handle,true);
                Region=null;
            }
            bool wasNative=NativeBottom;
            bottomWork=area;bottomAttached=true;bottomSlot=slot;
            if(entering || wasNative!=NativeBottom)UpdateButtonMode();
            PlaceBadge();
            bottomY=monitor.Bottom-Height;
            int gap=(int)Math.Round(9*scale);
            int width=Math.Min((int)Math.Round(318*scale),area.Width-2*gap);
            int left=Math.Max(area.Left+gap,Math.Min(area.Right-width-gap,slot.Left+(slot.Width-width)/2));
            int edge=Math.Min(area.Bottom,slot.Top)-gap;
            bottomDrawer=Rectangle.FromLTRB(left,bottomY+gap,left+width,edge);
            int pillW=Math.Min(width,(int)Math.Round(244*scale)),pillH=(int)Math.Round(48*scale);
            bottomPill=new Rectangle(Math.Max(left,Math.Min(left+width-pillW,slot.Left+(slot.Width-pillW)/2)),edge-pillH,pillW,pillH);
            if(!entering)Desktop.Move(Handle,new Point(Left,bottomY));
            Post(new {type="bottomSlot",entering,attached=bottomAttached,native=NativeBottom,
                x=slot.X-SurfaceLeft,y=slot.Y-bottomY,side=slot.Width,
                left=left-SurfaceLeft,top=bottomDrawer.Top-bottomY,width,height=bottomDrawer.Height,carry=restoreLyrics,
                pillX=bottomPill.X-SurfaceLeft,pillY=bottomPill.Y-bottomY,pillWidth=pillW,pillHeight=pillH});
            if(entering){
                bottomTimer.Tick-=CheckSlot;bottomTimer.Tick+=CheckSlot;
                WaitForBottomFrame(bottomSession);
            }
        }finally{bottomReading=false;}
    }
    async void WaitForBottomFrame(int session){
        await Task.Delay(1800);
        if(!IsDisposed && !Disposing && session==bottomSession && bottomActive && !bottomSettled)LeaveBottom();
    }
    async void CheckSlot(object sender,EventArgs args){
        if(!bottomActive || !bottomSettled || IsDisposed || Disposing)return;
        try{await ReadSlot(false);EnsureBottomVisible();}catch(Exception ex){Debug.WriteLine(ex);}
    }
    void LeaveBottom(){
        StopLevelMeter();pillVisible=false;
        bottomTimer.Stop();bottomSession++;bottomActive=bottomSettled=false;
        nativeRequested=false;bottomAttached=false;trayButton=null;UpdateButtonMode();
        sizeMode=bottomReturnMode;
        var area=Screen.FromRectangle(bottomReturnFrame).WorkingArea;
        var target=bottomReturnFrame;
        if(!area.Contains(target)){
            target.Width=ModeWidth(area);
            target.X=PanelLeft(area,target.X,target.Width);
            target.Y=Math.Max(area.Top,Math.Min(target.Y,area.Bottom-target.Height));
        }
        visibleFrame=target;
        Desktop.Place(Handle,new Rectangle(area.Left,target.Top,area.Width,target.Height));
        PublishViewport();
        RoundCorners();SetDisplayMode();
        if(restoreLyrics){
            if(embeddedLyrics!=null){lyrics=embeddedLyrics;embeddedLyrics=null;}
            if(lyrics!=null)lyrics.Start(pinned,this);
        }
        if(!keepEmbedded)EndEmbeddedLyrics();
        keepEmbedded=restoreLyrics=false;
        if(miniMode)DockMini(false);
        Post(new {type="bottomClosed"});
    }
    async Task BottomCommand(string cmd){
        if(cmd=="bottom:enter" || cmd=="bottom:enter:native"){await ReadSlot(true,cmd=="bottom:enter:native");return;}
        if(!bottomActive)return;
        if(cmd.StartsWith("bottom:icon:",StringComparison.Ordinal)){SetArtwork(cmd.Substring(12));return;}
        if(cmd=="bottom:meter:on"){StartLevelMeter();return;}
        if(cmd=="bottom:meter:off"){StopLevelMeter();return;}
        if(cmd=="bottom:pill:on" || cmd=="bottom:pill:off"){
            pillVisible=cmd=="bottom:pill:on";return;
        }
        if(cmd=="bottom:leave"){LeaveBottom();return;}
        if(cmd=="bottom:unlock"){
            bottomSettled=false;bottomTimer.Stop();Region=null;
            // Invalidate in-flight slot reads and the entry watchdog before restoring.
            WaitForBottomFrame(++bottomSession);return;
        }
        int n;
        if(cmd.StartsWith("bottom:move:") && int.TryParse(cmd.Substring(12),out n)){
            if(!bottomSettled && n>=0 && n<=10000)
                Desktop.Move(Handle,new Point(Left,visibleFrame.Top+(int)Math.Round((bottomY-visibleFrame.Top)*n/10000.0)));
            return;
        }
        if(!cmd.StartsWith("bottom:clip:") || !int.TryParse(cmd.Substring(12),out n) || n<0 || n>10000)return;
        if(Top!=bottomY)Desktop.Move(Handle,new Point(Left,bottomY));
        var icon=bottomSlot;icon.Offset(-Left,-bottomY);
        var drawer=bottomDrawer;drawer.Offset(-Left,-bottomY);
        var region=new Region();region.MakeEmpty();
        // Keep the icon nearly square and clip the hover card to its capsule.
        int cornerDiameter=(int)Math.Round(6*scale);
        if(!NativeBottom)using(var path=RoundedPath(icon,cornerDiameter))region.Union(path);
        if(pillVisible && n==0){
            var pill=bottomPill;pill.Offset(-Left,-bottomY);
            using(var path=RoundedPath(pill,pill.Height))region.Union(path);
        }
        if(n>0){
            int h=(int)Math.Round(drawer.Height*n/10000.0);
            drawer.Y+=drawer.Height-h;drawer.Height=h;
            if(h>0)using(var path=RoundedPath(drawer,(int)Math.Round(42*scale)))region.Union(path);
        }
        Region=region;
        if(!bottomSettled){bottomSettled=true;bottomTimer.Start();}
    }
}
