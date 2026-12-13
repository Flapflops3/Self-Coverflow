using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

internal sealed partial class Shelf
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string caption);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint process);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr wp,IntPtr lp);
    delegate void PreviewShown(IntPtr subscription,uint kind,IntPtr window,int objectId,int child,uint thread,uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,PreviewShown notify,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr subscription);
    [StructLayout(LayoutKind.Sequential)]
    struct PreviewRect {public int left,top,right,bottom;}
    [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr window,out PreviewRect rect);
    const string IslandClass="XamlExplorerHostIslandWindow",IslandPreview="TaskbarExtendedUIFlyout";

    // Only consider transient Explorer surfaces. A XAML popup class alone
    // cannot distinguish a thumbnail from a jump list or a different app.
    static readonly string[] previewClasses={
        "TaskListThumbnailWnd","Microsoft.UI.Content.PopupWindowSiteBridge",
        "Xaml_WindowedPopupClass","tooltips_class32"
    };
    int previewEpoch,previewTick;
    bool readingPreview;
    IntPtr previewWatch,watchedTray;
    PreviewShown previewShown;
    int leaveTick,verifiedTick,hoverGeneration;
    Rectangle verifiedButton;
    bool verifyingButton;
    IntPtr hiddenFlyout;
    int hiddenTick;

    void StopPreviewWatch(){
        if(watchedTray!=IntPtr.Zero || !verifiedButton.IsEmpty)hoverGeneration++;
        verifiedButton=Rectangle.Empty;
        hiddenFlyout=IntPtr.Zero;
        if(previewWatch!=IntPtr.Zero)UnhookWinEvent(previewWatch);
        previewWatch=watchedTray=IntPtr.Zero;
    }
    bool OverOwnButton(){
        if(trayHandle==IntPtr.Zero || trayButton==null || !NativeBottom || !bottomSettled ||
           buttonHeld || Control.MouseButtons!=MouseButtons.None)return false;
        var p=Cursor.Position;
        return taskbarButtonBounds.Contains(p) && GetAncestor(WindowFromPoint(p),2)==trayHandle;
    }
    bool VerifiedHover(){
        return watchedTray==trayHandle && !verifiedButton.IsEmpty && verifiedButton==taskbarButtonBounds &&
            unchecked((uint)(Environment.TickCount-verifiedTick))<200 && OverOwnButton();
    }
    // UI Automation crosses into Explorer and can take an entire frame.
    // Do the round trip before SHOW, never inside its callback.
    async void VerifyHoveredButton(){
        if(verifyingButton || !OverOwnButton())return;
        var button=trayButton;
        var bounds=taskbarButtonBounds;
        int generation=hoverGeneration,started=Environment.TickCount;
        verifyingButton=true;
        try{
            var rect=await Task.Run(()=>button.Current.BoundingRectangle);
            if(generation!=hoverGeneration || IsDisposed || Disposing || bounds!=taskbarButtonBounds)return;
            if(rect.IsEmpty || !OverOwnButton() || Math.Abs(rect.Left-bounds.Left)>1 ||
               Math.Abs(rect.Top-bounds.Top)>1 || Math.Abs(rect.Right-bounds.Right)>1 ||
               Math.Abs(rect.Bottom-bounds.Bottom)>1){StopPreviewWatch();return;}
            verifiedButton=bounds;
            verifiedTick=started;
            if(VerifiedHover())SendHoverLeave();
        }catch(Exception ex){
            if(generation==hoverGeneration)StopPreviewWatch();
            System.Diagnostics.Debug.WriteLine(ex);
        }finally{verifyingButton=false;}
    }

    // End only Explorer's hover on this button before its preview delay
    // expires. Windows retains all presses, releases, drags and menu actions.
    void GuardButtonHover(bool over,bool entered,int now){
        if(!over){StopPreviewWatch();return;}
        if(!entered && watchedTray==trayHandle && unchecked((uint)(now-leaveTick))<90)return;
        leaveTick=now;
        try{
            if(!OverOwnButton()){StopPreviewWatch();return;}
            uint pid;
            uint thread=GetWindowThreadProcessId(trayHandle,out pid);
            if(thread==0 || pid==0)return;
            if(watchedTray!=trayHandle){
                StopPreviewWatch();
                watchedTray=trayHandle;
                if(previewShown==null)previewShown=OnPreviewShown;
                // Out-of-process accessibility notifications from just the
                // taskbar thread, only for the duration of this hover.
                const uint show=0x8002;
                previewWatch=SetWinEventHook(show,show,IntPtr.Zero,previewShown,pid,thread,0);
            }
            VerifyHoveredButton();
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
    }
    void SendHoverLeave(){
        uint pid;
        uint thread=GetWindowThreadProcessId(trayHandle,out pid);
        if(thread==0 || pid==0)return;
        const uint leave=0x02a3;
        var bridge=FindWindowEx(trayHandle,IntPtr.Zero,"Windows.UI.Composition.DesktopWindowContentBridge",null);
        var input=bridge==IntPtr.Zero?IntPtr.Zero:FindWindowEx(bridge,IntPtr.Zero,"Windows.UI.Input.InputSite.WindowClass",null);
        uint childPid;
        // On some Windows 11 builds the hit window is MSTaskSwWClass,
        // not the XAML bridge. Cancel its hover before the flyout is born.
        var hit=WindowFromPoint(Cursor.Position);
        if(hit!=IntPtr.Zero && hit!=trayHandle && hit!=bridge && hit!=input &&
           GetAncestor(hit,2)==trayHandle && GetWindowThreadProcessId(hit,out childPid)==thread && childPid==pid)
            PostMessage(hit,leave,IntPtr.Zero,IntPtr.Zero);
        PostMessage(trayHandle,leave,IntPtr.Zero,IntPtr.Zero);
        if(bridge!=IntPtr.Zero && GetWindowThreadProcessId(bridge,out childPid)==thread && childPid==pid)
            PostMessage(bridge,leave,IntPtr.Zero,IntPtr.Zero);
        if(input!=IntPtr.Zero && GetWindowThreadProcessId(input,out childPid)==thread && childPid==pid)
            PostMessage(input,leave,IntPtr.Zero,IntPtr.Zero);
    }
    void OnPreviewShown(IntPtr subscription,uint kind,IntPtr window,int objectId,int child,uint thread,uint time){
        if(subscription!=previewWatch || window==IntPtr.Zero || objectId!=0 || child!=0 ||
           IsDisposed || Disposing || !wasOver || !NativeBottom)return;
        try{
            DismissButtonPreview(window);
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
    }

    static bool PreviewAnchor(Rectangle popup,Rectangle button,Rectangle work){
        if(popup.Width<=0 || popup.Height<=0 || popup.Height>button.Height*6 ||
           popup.Width>button.Width*12 || popup.Bottom>button.Top+button.Height/2 ||
           popup.Bottom<work.Bottom-button.Height || !popup.IntersectsWith(work))return false;
        int cx=button.Left+button.Width/2;
        return cx>=popup.Left && cx<popup.Right;
    }

    static bool PreviewLabel(string label,string title){
        return !String.IsNullOrWhiteSpace(label) && (label==title || label=="Self Coverflow" ||
            label=="Self Coverflow (English)" || label=="Self Coverflow (中文)");
    }

    // Windows 11 uses a screen-sized XAML host for taskbar thumbnails. Only
    // its region is visible, and UI Automation exposes no album/window label.
    static bool AnchoredIsland(Rectangle visible,Rectangle button,Rectangle work){
        if(!PreviewAnchor(visible,button,work))return false;
        int center=button.Left+button.Width/2;
        int expected=Math.Max(work.Left+visible.Width/2,Math.Min(work.Right-visible.Width/2,center));
        return Math.Abs(visible.Left+visible.Width/2-expected)<=Math.Max(5,button.Width/3);
    }
    // During its opening animation the shell can grow a thumbnail from
    // one side. Only accept an offset region for a newly opened flyout
    // after a sustained hover, never a neighbour's existing preview.
    static bool OpeningIsland(Rectangle visible,Rectangle button,Rectangle work,Rectangle pill,
                              int dwell,int sinceHidden){
        if(dwell<260 || sinceHidden<0 || sinceHidden>110 || !PreviewAnchor(visible,button,work))return false;
        int cx=button.Left+button.Width/2;
        // Explorer can start with a short title strip inside this button's
        // horizontal span before expanding it into a full thumbnail.
        if(visible.Height<=button.Height/2 && visible.Width<=button.Width*2)
            return Math.Abs(visible.Left+visible.Width/2-cx)<button.Width/2;
        return visible.Contains(cx,pill.Top+pill.Height/2) &&
            Math.Abs(visible.Left+visible.Width/2-cx)<=button.Width*3/2;
    }
    bool DismissButtonPreview(IntPtr shown){
        if(!wasOver || !VerifiedHover())return false;
        IntPtr popup=IntPtr.Zero;
        while((popup=FindWindowEx(IntPtr.Zero,popup,IslandClass,IslandPreview))!=IntPtr.Zero){
            if(shown!=IntPtr.Zero && shown!=popup)continue;
            if(!Desktop.IsWindowVisible(popup)){
                if(shown==IntPtr.Zero){hiddenFlyout=popup;hiddenTick=Environment.TickCount;}
                continue;
            }
            if(popup!=GetForegroundWindow() && HideAnchoredPreview(popup))return true;
        }
        return false;
    }
    bool HideAnchoredPreview(IntPtr popup){
        uint shell,owner;
        var thread=GetWindowThreadProcessId(trayHandle,out shell);
        if(thread==0 || GetWindowThreadProcessId(popup,out owner)!=thread || owner!=shell)return false;
        PreviewRect region;
        if(GetWindowRgnBox(popup,out region)<2)return false;
        var bounds=Desktop.Bounds(popup);
        var visible=Rectangle.FromLTRB(region.left,region.top,region.right,region.bottom);
        visible.Offset(bounds.Location);
        int now=Environment.TickCount;
        bool own=AnchoredIsland(visible,verifiedButton,bottomWork) ||
            (hiddenFlyout==popup && pillVisible && OpeningIsland(visible,verifiedButton,bottomWork,bottomPill,
                unchecked(now-hoverSince),unchecked(now-hiddenTick)));
        return own && VerifiedHover() && ShowWindowAsync(popup,0);
    }

    static bool IsShelfPreview(IntPtr popup,string title){
        try{
            var element=AutomationElement.FromHandle(popup);
            var cache=new CacheRequest {TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
            cache.Add(AutomationElement.ControlTypeProperty);
            cache.Add(AutomationElement.NameProperty);
            AutomationElementCollection nodes;
            using(cache.Activate()){
                nodes=element.FindAll(TreeScope.Subtree,System.Windows.Automation.Condition.TrueCondition);
            }
            bool matched=false;
            foreach(AutomationElement node in nodes){
                var type=node.Cached.ControlType;
                if(type==ControlType.Menu || type==ControlType.MenuItem || type==ControlType.MenuBar ||
                   type==ControlType.Edit || type==ControlType.Tree || type==ControlType.CheckBox)return false;
                if(PreviewLabel(node.Cached.Name,title))matched=true;
            }
            return matched;
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);return false;}
    }

    bool PreviewTarget(IntPtr popup,string cls,out Rectangle rect){
        rect=Rectangle.Empty;
        if(popup==IntPtr.Zero || popup==Handle || popup==GetForegroundWindow() ||
           trayHandle==IntPtr.Zero || !Desktop.IsWindowVisible(popup))return false;
        uint shell,owner;
        if(GetWindowThreadProcessId(trayHandle,out shell)==0 ||
           GetWindowThreadProcessId(popup,out owner)==0 || owner!=shell)return false;
        var name=new StringBuilder(96);
        GetClassName(popup,name,name.Capacity);
        if(name.ToString()!=cls)return false;
        rect=Desktop.Bounds(popup);
        return PreviewAnchor(rect,bottomSlot,bottomWork);
    }

    async void CheckShellPreview(int now){
        try{if(DismissButtonPreview(IntPtr.Zero))return;}
        catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
        if(readingPreview || unchecked((uint)(now-previewTick))<125)return;
        previewTick=now;
        int epoch=previewEpoch,session=bottomSession;
        var slot=taskbarButtonBounds;
        readingPreview=true;
        try{
            foreach(string cls in previewClasses){
                IntPtr popup=IntPtr.Zero;
                while((popup=FindWindowEx(IntPtr.Zero,popup,cls,null))!=IntPtr.Zero){
                    Rectangle bounds;
                    if(!PreviewTarget(popup,cls,out bounds))continue;
                    string title=Text;
                    bool matched=await Task.Run(()=>IsShelfPreview(popup,title));
                    if(IsDisposed || Disposing || epoch!=previewEpoch || session!=bottomSession ||
                       !NativeBottom || !bottomSettled || !nativeHover || slot!=taskbarButtonBounds ||
                       Control.MouseButtons!=MouseButtons.None || !slot.Contains(Cursor.Position) || !OverTaskbar(Cursor.Position))return;
                    Rectangle current;
                    if(matched && PreviewTarget(popup,cls,out current) && bounds==current)
                        ShowWindowAsync(popup,0); // SW_HIDE only for this verified transient preview
                }
            }
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
        finally{readingPreview=false;}
    }
}
