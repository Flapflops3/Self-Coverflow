#if !LOCAL_FILES
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

internal static partial class MusicClient {
    // Detect the native dialog without inspecting its text or invoking any
    // of its buttons. A regular search SuggestionsPopup must never qualify.
    internal static IntPtr ApprovalWindow(){
        try{
            var root=MainWindow();
            if(root!=null && LibraryDialog(root))return root.CurrentNativeWindowHandle;
        }catch(COMException){}
        catch(InvalidOperationException){}
        catch(ArgumentException){}
        return IntPtr.Zero;
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    internal static bool PresentApproval(IntPtr window,IntPtr owner,bool explicitReview){
        if(window==IntPtr.Zero)return false;
        IntPtr front=GetForegroundWindow();
        // A slow lookup must not steal focus from an unrelated application.
        if(!explicitReview && front!=owner && front!=window)return false;
        if(IsIconic(window))ShowWindowAsync(window,9);
        if(front!=window)SetForegroundWindow(window);
        return true;
    }
}

internal sealed partial class Shelf {
    bool reviewingApple;
    int approvalSerial=-1;
    async Task ReviewAppleApproval(){
        if(verify || source!="apple" || reviewingApple)return;
        reviewingApple=true;
        try{
            var hwnd=await Task.Run(()=>MusicClient.ApprovalWindow());
            if(IsDisposed || Disposing || source!="apple")return;
            if(hwnd!=IntPtr.Zero){
                if(approvalSerial<0)await WaitForAppleApproval(0,hwnd,true,()=>false);
                else{
                    if(!bottomActive && pinned)Desktop.SetPinned(Handle,false);
                    MusicClient.PresentApproval(hwnd,Handle,true);
                }
            }else await Reload(true);
        }finally{reviewingApple=false;}
    }

    // An open dialog is not a network timeout. Keep one observer for the
    // current response, then give the library its own time to synchronize.
    async Task WaitForAppleApproval(int serial,IntPtr hwnd,bool present,Func<bool> stale){
        if(hwnd==IntPtr.Zero || approvalSerial>=0 || stale())return;
        int revision=sourceRevision;
        approvalSerial=serial;
        Post(new{type="libraryApproval",provider="apple",serial,waiting=true});
        try{
            if(present && MusicClient.PresentApproval(hwnd,Handle,serial==0) && !bottomActive && pinned)
                Desktop.SetPinned(Handle,false);
            int misses=0;
            while(!stale() && !IsDisposed && !Disposing && revision==sourceRevision && misses<2){
                await Task.Delay(misses==0?900:180);
                if(stale() || IsDisposed || Disposing || revision!=sourceRevision)break;
                var current=await Task.Run(()=>MusicClient.ApprovalWindow());
                misses=current==hwnd?0:misses+1;
            }
        }finally{
            approvalSerial=-1;
            if(!Disposing && !IsDisposed){
                if(pinned && !bottomActive && !Desktop.IsTopmost(Handle))SetDisplayMode();
                if(revision==sourceRevision)Post(new{type="libraryApproval",provider="apple",serial,waiting=false});
            }
        }
    }

    async Task FindExistingAppleApproval(){
        if(verify || source!="apple" || approvalSerial>=0)return;
        int revision=sourceRevision;
        var hwnd=await Task.Run(()=>MusicClient.ApprovalWindow());
        if(hwnd==IntPtr.Zero || revision!=sourceRevision || IsDisposed || Disposing)return;
        await WaitForAppleApproval(0,hwnd,false,()=>false);
        if(!IsDisposed && !Disposing && revision==sourceRevision)await Reload(true);
    }
}
#endif
