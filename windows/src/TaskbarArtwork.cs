using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

internal sealed partial class Shelf
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int style);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd,StringBuilder buffer,int capacity);

    // Explorer owns the entire button, including hit-testing, menu and reorder.
    // A pinned shortcut may additionally need a click-through image.
    readonly TaskbarBadge badge=new TaskbarBadge();
    IntPtr trayHandle;
    bool pinnedShortcut;
    void PlaceBadge(){
        if(!NativeBottom || !pinnedShortcut || artIcon==null){badge.Detach();return;}
        int size=Math.Min(bottomSlot.Width,(int)Math.Round(27*scale));
        int gap=(bottomSlot.Width-size)/2;
        int left=sorting ? dragCenter-size/2 : bottomSlot.X+gap;
        badge.Place(trayHandle,new Rectangle(left,bottomSlot.Y+gap,size,size),artIcon);
    }
    readonly Timer hoverCheck=new Timer {Interval=90};
    bool nativeRequested,nativeHover,addedMinimize,buttonHeld,sorting;
    int pressX,dragCenter,dragEpoch;
    AutomationElement trayButton;
    bool trackingButton;
    async void TrackButton(){
        var item=trayButton;
        if(item==null || trackingButton || !pinnedShortcut)return;
        trackingButton=true;
        int epoch=dragEpoch;
        try{
            // The shell constrains the drag image at either end of the row.
            // Read only this button while it moves, never the whole tree per frame.
            var rect=await Task.Run(()=>item.Current.BoundingRectangle);
            if(IsDisposed || Disposing || epoch!=dragEpoch || !sorting || !NativeBottom || rect.IsEmpty)return;
            int center=(int)Math.Floor(rect.Left+rect.Width/2);
            if(rect.Top<bottomWork.Bottom-2 || rect.Right>bottomWork.Right || rect.Left<bottomWork.Left ||
               rect.Width<24 || rect.Width>rect.Height*1.7 || center==dragCenter)return;
            dragCenter=center;PlaceBadge();
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
        finally{trackingButton=false;}
    }
    int hoverSince;
    bool wasOver,leftWasDown;
    int missingSlots;
    Icon shelfIcon,artIcon;
    bool NativeBottom {get{return bottomActive && nativeRequested && bottomAttached;}}

    static bool OverTaskbar(Point point){
        var root=GetAncestor(WindowFromPoint(point),2);
        if(root==IntPtr.Zero)return false;
        var name=new StringBuilder(80);
        GetClassName(root,name,name.Capacity);
        return name.ToString()=="Shell_TrayWnd" || name.ToString()=="Shell_SecondaryTrayWnd";
    }

    void SetArtwork(string encoded){
        if(!NativeBottom || encoded.Length>32768)return;
        if(encoded.Length==0){ResetArtwork();return;}
        try{
            using(var memory=new MemoryStream(Convert.FromBase64String(encoded)))
            using(var picture=new Bitmap(memory)){
                if(picture.Width!=64 || picture.Height!=64)return;
                var handle=picture.GetHicon();
                Icon next;
                try{next=(Icon)Icon.FromHandle(handle).Clone();}
                finally{DestroyIcon(handle);}
                if(shelfIcon==null)shelfIcon=Icon;
                var old=artIcon;
                Icon=artIcon=next;
                PlaceBadge();
                if(old!=null)old.Dispose();
            }
        }catch(ArgumentException){}catch(FormatException){}catch(ExternalException){}
    }
    void ResetArtwork(){
        badge.Detach();
        if(shelfIcon!=null){Icon=shelfIcon;shelfIcon=null;}
        if(artIcon!=null){artIcon.Dispose();artIcon=null;}
    }
    void UpdateButtonMode(){
        StopPreviewWatch();
        hoverCheck.Stop();nativeHover=buttonHeld=sorting=false;
        dragEpoch++;wasOver=false;leftWasDown=(Control.MouseButtons&MouseButtons.Left)!=0;
        hoverCheck.Interval=60;
        // A borderless window otherwise receives only the first taskbar click.
        const int styleIndex=-16,minimizeBox=0x20000;
        int style=GetWindowLong(Handle,styleIndex);
        if(NativeBottom && (style&minimizeBox)==0){
            SetWindowLong(Handle,styleIndex,style|minimizeBox);
            addedMinimize=true;
        }else if(!NativeBottom && addedMinimize){
            SetWindowLong(Handle,styleIndex,style&~minimizeBox);
            addedMinimize=false;
        }
        if(NativeBottom){
            pinnedShortcut=verify || TaskbarBadge.HasShortcut();
            hoverCheck.Tick-=CheckButtonHover;
            hoverCheck.Tick+=CheckButtonHover;
            hoverCheck.Start();
        }else ResetArtwork();
    }
    void CheckButtonHover(object sender,EventArgs e){
        if(!NativeBottom || !bottomSettled || Disposing || IsDisposed)return;
        SamplePointer(Cursor.Position,Control.MouseButtons);
    }
    void SamplePointer(Point cursor,MouseButtons buttons){
        // The art is inset on all four sides. Explorer starts its timer
        // anywhere on the full taskbar button, including the monitor edge.
        bool overButton=taskbarButtonBounds.Contains(cursor) && OverTaskbar(cursor);
        bool pressed=(buttons&MouseButtons.Left)!=0;
        if(pressed && !leftWasDown && overButton){
            buttonHeld=true;pressX=cursor.X;
            dragEpoch++;dragCenter=bottomSlot.Left+bottomSlot.Width/2;
        }
        leftWasDown=pressed;
        if(pressed && buttonHeld){
            // The pinned app image travels with Explorer's drag visual. Keep
            // the same input-transparent child alive for the entire gesture.
            if(Math.Abs(cursor.X-pressX)>=SystemInformation.DragSize.Width &&
                cursor.Y>=bottomSlot.Top-8 && cursor.Y<bottomSlot.Bottom+8)sorting=true;
            if(sorting)TrackButton();
        }else if(buttonHeld){
            buttonHeld=sorting=false;dragEpoch++;
            CheckSlot(this,EventArgs.Empty);
        }
        int interval=buttonHeld?15:overButton || (cursor.Y>=bottomWork.Bottom-16 && bottomWork.Left<=cursor.X && cursor.X<bottomWork.Right)?16:45;
        if(hoverCheck.Interval!=interval)hoverCheck.Interval=interval;
        // The WebView can have an empty visible region when folded, so its
        // JavaScript timers may be throttled. Time the dwell in the host.
        bool over=overButton && buttons==MouseButtons.None;
        int now=Environment.TickCount;
        bool entered=over && !wasOver;
        if(entered)hoverSince=now;
        wasOver=over;
        if(!verify)GuardButtonHover(over,entered,now);
        bool hovering=over && unchecked(now-hoverSince)>=135;
        if(pillVisible && !buttonHeld && (bottomPill.Contains(cursor) ||
           (cursor.Y>=bottomPill.Bottom && cursor.Y<taskbarButtonBounds.Top && cursor.X>=bottomPill.Left && cursor.X<bottomPill.Right)))hovering=true;
        if(nativeHover!=hovering){
            nativeHover=hovering;previewEpoch++;
            Post(new {type="bottomHover",hovering});
        }
        if(!verify && over)CheckShellPreview(now);
    }
    void EnsureBottomVisible(){
        if(!bottomActive || !bottomSettled || NativeBottom || !bottomAttached || IsDisposed || Disposing)return;
        var center=new Point(bottomSlot.Left+bottomSlot.Width/2,bottomSlot.Top+bottomSlot.Height/2);
        // Activating another taskbar item may promote the taskbar in the topmost band.
        // Repair only that case, without activating the player or covering a menu.
        if(OverTaskbar(center))Desktop.Raise(Handle);
    }
    protected override void OnActivated(EventArgs e){
        base.OnActivated(e);
        if(NativeBottom && bottomSettled && !Disposing && !(pillVisible && bottomPill.Contains(Cursor.Position)))
            Post(new {type="bottomActivate",toggle=false});
    }
}
