using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// A pinned shortcut can mask WM_SETICON. In that case paint only the pixels
// over our own button, inside the taskbar. Explorer still gets all the input.
internal sealed class TaskbarBadge : NativeWindow
{
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte opacity,uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point point);
    [DllImport("user32.dll")] static extern bool InvalidateRect(IntPtr h,IntPtr rect,bool erase);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    IntPtr owner;
    Rectangle bounds;
    Icon picture;

    internal static bool HasShortcut(){
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        try{
            if(!Directory.Exists(folder))return false;
            foreach(var link in Directory.GetFiles(folder,"Self Coverflow*.lnk")){
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                try{
                    dynamic shortcut=shell.CreateShortcut(link);
                    try{if(String.Equals(shortcut.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))return true;}
                    finally{Marshal.ReleaseComObject(shortcut);}
                }finally{Marshal.ReleaseComObject(shell);}
            }
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex);}
        return false;
    }
    internal void Detach(){
        picture=null;owner=IntPtr.Zero;bounds=Rectangle.Empty;
        if(Handle==IntPtr.Zero)return;
        if(IsWindow(Handle))DestroyHandle();else ReleaseHandle();
    }
    internal void Place(IntPtr tray,Rectangle target,Icon icon){
        if(tray==IntPtr.Zero || icon==null){Detach();return;}
        var pos=target.Location;
        if(!ScreenToClient(tray,ref pos)){Detach();return;}
        target.Location=pos;
        if(owner!=tray || Handle==IntPtr.Zero){
            Detach();
            const int child=0x40000000,clipSiblings=0x04000000,layered=0x80000,transparent=0x20,noActivate=0x08000000,tool=0x80;
            try{
                CreateHandle(new CreateParams{Parent=tray,Style=child|clipSiblings,
                    ExStyle=layered|transparent|noActivate|tool,Width=target.Width,Height=target.Height});
                if(!SetLayeredWindowAttributes(Handle,0,255,2)){Detach();return;}
                owner=tray;
            }catch(System.ComponentModel.Win32Exception){Detach();return;}
        }
        if(picture==icon && target==bounds)return;
        picture=icon;
        if(bounds!=target){
            bounds=target;
            if(!SetWindowPos(Handle,IntPtr.Zero,pos.X,pos.Y,target.Width,target.Height,0x50)){Detach();return;}
        }
        InvalidateRect(Handle,IntPtr.Zero,false);
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x84){m.Result=new IntPtr(-1);return;}
        if(m.Msg==0x14){m.Result=new IntPtr(1);return;}
        base.WndProc(ref m);
        if(m.Msg==0xf && picture!=null && Handle!=IntPtr.Zero){
            using(var g=Graphics.FromHwnd(Handle)){
                g.Clear(Color.White);
                g.DrawIcon(picture,new Rectangle(Point.Empty,bounds.Size));
            }
        }
    }
}
