using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed partial class Shelf : Form
{
    readonly WebView2 view=new WebView2();
    readonly JavaScriptSerializer json=new JavaScriptSerializer { MaxJsonLength=16*1024*1024 };
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer {Interval=2000};
    readonly System.Windows.Forms.Timer browseTimer=new System.Windows.Forms.Timer {Interval=2500};
    long browseSequence;
    readonly string baseDir=AppDomain.CurrentDomain.BaseDirectory;
    readonly string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Edition.Profile);
    readonly bool verify;
    string lastRunningPlayers;
    DateTime nextPlayerScan,nextInstallScan;
    HashSet<string> registeredPlayers=new HashSet<string>();
    string[] installedPlayers=new string[0];
    bool scanningPlayers;
    async Task RefreshRunningPlayers()
    {
        if(scanningPlayers || DateTime.UtcNow<nextPlayerScan)return;
        scanningPlayers=true;
        try {
        nextPlayerScan=DateTime.UtcNow.AddSeconds(4);
            var players=await Task.Run(()=>{
                var running=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var process in Process.GetProcesses()){
                    using(process){
                        try{running.Add(process.ProcessName);}
                        catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                    }
                }
                var result=new List<string>();
                if(running.Contains("AppleMusic"))result.Add("apple");
                if(running.Contains("Spotify"))result.Add("spotify");
                if(running.Contains("QQMusic") || running.Contains("QQMusicPlayer"))result.Add("qq");
                if(running.Contains("cloudmusic"))result.Add("cloudmusic");
                if(running.Contains("KuGou") || running.Contains("KGMusic"))result.Add("kugou");
                return result;
            });
            if(DateTime.UtcNow>=nextInstallScan){
                nextInstallScan=DateTime.UtcNow.AddSeconds(30);
                try{registeredPlayers=await Task.Run(()=>InstalledPlayers.Discover());}
                catch(Exception ex){Debug.WriteLine(ex);nextInstallScan=DateTime.UtcNow.AddSeconds(5);}
            }
            ApplyPlayerInventory(registeredPlayers,players);
        } finally {scanningPlayers=false;}
    }

    void ApplyPlayerInventory(HashSet<string> registered,List<string> players)
    {
        foreach(string id in sources.Where(IsDirect))if(!players.Contains(id))players.Add(id);
        installedPlayers=sources.Where(p=>registered.Contains(p) || players.Contains(p)).ToArray();
        string key=string.Join(",",players)+"|"+string.Join(",",installedPlayers);
        if(key==lastRunningPlayers)return;
        lastRunningPlayers=key;
        if(!verify && !installedPlayers.Contains(source))
            SelectSource(players.FirstOrDefault() ?? installedPlayers.FirstOrDefault() ?? "");
        Post(new {type="runningPlayers",players,installed=installedPlayers});
    }
    string source;
    int sourceRevision;
    static readonly string[] sources={"apple","spotify","qq","kugou","cloudmusic","netease","qqweb","kgweb"};
    internal static bool IsDirect(string id){return id=="netease" || id=="qqweb" || id=="kgweb";}
    internal static bool ValidSource(string value){return sources.Contains(value);}
    internal static string SavedSource(){
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Edition.Profile,"source.txt");
        try{if(File.Exists(file)){var value=File.ReadAllText(file).Trim();if(ValidSource(value))return value;}}
        catch(IOException){}catch(UnauthorizedAccessException){}
        return "apple";
    }
    List<Album> albums=new List<Album>();
    bool reading,polling,ready,dragging;
    long librarySnapshot;
    bool pinned;
    LyricsPane lyrics;
    LyricsPane embeddedLyrics;
    bool miniMode;
    Rectangle miniSlideStart,dragArea;
    bool? lastBottomDock;
    string silhouette="";
    int panelInset;
    Rectangle foldAnchor,foldWork;
    int foldOffset,foldInset;
    int lyricSession;
    string songTitle="";
    readonly int snapDistance;
    readonly double scale;
    string sizeMode="classic";
    int anchorX;
    Point landing;
    readonly System.Windows.Forms.Timer windowTimer=new System.Windows.Forms.Timer {Interval=15};
    readonly Stopwatch windowClock=new Stopwatch();
    Rectangle motionStart,motionEnd;
    Rectangle visibleFrame;
    bool revealingWidth;
    int dragFrameId;
    bool movingSurface;
    int widthSequence;
    int motionDuration;
    int resizeEvents;
    bool settling,glidingToDock;
    Screen verificationScreen;
    int visiblePositions,positionsOutsideMonitor;
    int request;
    readonly SemaphoreSlim transportCommands=new SemaphoreSlim(1,1);
    int verifiedToggles,verifiedOpens;
    string albumQueueId;
    Point dragCursor,dragOrigin;
    long dbStamp=-1,artStamp=-1;

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams{
        get{var cp=base.CreateParams;const int NoRedirectionBitmap=0x00200000;cp.ExStyle|=NoRedirectionBitmap;return cp;}
    }
    public Shelf(bool verifyUI)
    {
        verify=verifyUI;
#if LOCAL_FILES
        source="files"; Text=Edition.Text("唱片架 · 本地文件","Self Coverflow · Local Files");
#else
        source=verify?"apple":SavedSource();
        Text=SourceTitle(source);
#endif
        FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;
        using(var g=Graphics.FromHwnd(IntPtr.Zero)) scale=g.DpiX/96.0;
        snapDistance=(int)Math.Round(14*scale);
        ClientSize=new Size((int)Math.Round(472*scale),(int)Math.Round(306*scale));
        BackColor=Color.White;StartPosition=FormStartPosition.Manual;
        if(verify)verificationScreen=Screen.AllScreens.FirstOrDefault(s=>!s.Primary) ?? Screen.PrimaryScreen;
        var screen=(verificationScreen ?? Screen.FromPoint(Cursor.Position)).WorkingArea;
        Location=new Point(screen.Right-Width-32,screen.Top+44);
        anchorX=Left+Width/2;
        Directory.CreateDirectory(profile);
        string config=Path.Combine(profile,"window.txt");
        if(!verify && File.Exists(config)) try {
            var parts=File.ReadAllLines(config); var pt=new Point(int.Parse(parts[0]),int.Parse(parts[1]));
            var savedScreen=parts.Length>=9 ? Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==parts[6]) : null;
            int oldX,oldY;
            if(savedScreen!=null && int.TryParse(parts[7],out oldX) && int.TryParse(parts[8],out oldY)){
                var origin=savedScreen.WorkingArea.Location;
                pt.Offset(origin.X-oldX,origin.Y-oldY);
            }
            if(savedScreen!=null || Screen.AllScreens.Any(s=>s.WorkingArea.Contains(new Point(pt.X+Width/2,pt.Y+35)))) Location=pt;
            pinned=parts.Length>3 && parts[3]=="pinned";
            sizeMode=parts.Length>4 && (parts[4]=="half" || parts[4]=="wide") ? parts[4] : "classic";
            anchorX=Left+Width/2;
            int savedAnchor;
            if(parts.Length>5 && int.TryParse(parts[5],out savedAnchor))anchorX=savedAnchor+pt.X-int.Parse(parts[0]);
        } catch(IOException) {} catch(FormatException) {} catch(IndexOutOfRangeException) {}
        var area=Screen.FromRectangle(Bounds).WorkingArea;
        anchorX=Math.Max(area.Left,Math.Min(anchorX,area.Right));
        Width=ModeWidth(area);
        Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-Width)),Math.Max(area.Top,Math.Min(Top,area.Bottom-Height)));
        visibleFrame=Bounds;
        Bounds=new Rectangle(area.Left,visibleFrame.Y,area.Width,visibleFrame.Height);
        RoundCorners();SizeChanged+=delegate {RoundCorners();};
        windowTimer.Tick+=delegate {TickWindow();};
        Icon=new Icon(Path.Combine(baseDir,"app","record.ico"));
        Controls.Add(view);LayoutSurface();
        ClientSizeChanged+=delegate { resizeEvents++;LayoutSurface(); };
        browseTimer.Tick+=delegate {browseTimer.Stop();Post(new {type="idle",sequence=browseSequence});};
        Shown+=async delegate { try { await Initialize(); } catch(Exception ex) { Fail(ex); } };
        FormClosing+=delegate {

#if LOCAL_FILES
            StopFilePlayer();
#else
            Playback.Changed=null;CancelNetEase();CancelOnline();StopSite();siteClock.Dispose();
#endif
            StopPreviewWatch();StopLevelMeter();bottomTimer.Dispose();hoverCheck.Dispose();ResetArtwork();timer.Stop();browseTimer.Stop();windowTimer.Stop(); request++;
            if(lyrics!=null)lyrics.Close();
            EndEmbeddedLyrics();
            SavePosition();
        };
    }
    void SavePosition()
    {
        if(verify || WindowState==FormWindowState.Minimized) return;
        try {
            var bounds=ScreenBounds();var pos=bounds.Location;var monitor=Screen.FromRectangle(bounds);
            File.WriteAllLines(Path.Combine(profile,"window.txt"),new[]{pos.X.ToString(),pos.Y.ToString(),"window",pinned?"pinned":"normal",sizeMode,anchorX.ToString(),monitor.DeviceName,monitor.WorkingArea.X.ToString(),monitor.WorkingArea.Y.ToString()});
        } catch(IOException) {}
    }
    void RoundCorners()
    {
        if(bottomActive)return;
        if(revealingWidth || movingSurface){if(Region!=null)Region=null;return;}
        if(silhouette.Length>0){ApplySilhouette();return;}
        var r=new Rectangle(visibleFrame.X-Left,0,visibleFrame.Width,visibleFrame.Height);
        if(r.Width<=0 || r.Height<=0)return;
        using(var path=RoundedPath(r,(int)(32*scale)))Region=new Region(path);
    }
    static System.Drawing.Drawing2D.GraphicsPath RoundedPath(Rectangle r,int diameter){
        var path=new System.Drawing.Drawing2D.GraphicsPath();
        if(diameter<=0){path.AddRectangle(r);return path;}
        int d=Math.Min(Math.Min(r.Width,r.Height),Math.Max(1,diameter));
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    int ModeWidth(Rectangle area)
    {
        if(sizeMode=="wide")return area.Width;
        if(sizeMode=="half")return area.Width/2;
        return Math.Min(area.Width,(int)Math.Round(472*scale));
    }
    void LayoutSurface()
    {
        // A movable WebView child keeps the host confined to its monitor.
        // Allow one shelf travel across the desktop, but keep the actual
        // album stage at one screen so a drag never allocates more covers.
        int w=ClientSize.Width;
        int narrow=Math.Min(w/2,(int)Math.Round(344*scale));
        // The temporary host spanning two monitors already has spare space.
        int travel=ClientSize.Width>Screen.FromRectangle(visibleFrame).WorkingArea.Width ? 0 : w-narrow;
        int x=visibleFrame.Left-Left-(w+travel-visibleFrame.Width)/2;
        view.Bounds=new Rectangle(Math.Max(-travel,Math.Min(0,x)),0,w+travel,ClientSize.Height);
        PublishViewport();
    }
    int SurfaceLeft { get {return Left+view.Left;} }
    void PublishViewport(){
        if(ClientSize.Width>0)Post(new {type="viewport",left=visibleFrame.Left-SurfaceLeft,right=visibleFrame.Right-SurfaceLeft,stageWidth=ClientSize.Width,transparentShelf=true});
    }
    Rectangle ScreenBounds() {return visibleFrame;}
    void PlaceShelf(Rectangle next){
        if(next==visibleFrame)return;
        var previous=visibleFrame;
        visibleFrame=next;
        if(!revealingWidth && next.Size==previous.Size && (movingSurface || next.Left!=previous.Left) &&
           CanSlideSurface(next)){
            // Move the already composed surface, not the HTML. Preserve full
            // work-area coverage for the next size animation and Bottom.
            int x=view.Left+next.Left-previous.Left;
            int min=ClientSize.Width-view.Width+Math.Min(0,next.Left-Left);
            int max=Math.Max(0,next.Right-Right);
            int clamped=Math.Max(min,Math.Min(max,x));
            if(clamped!=view.Left)Desktop.Move(view.Handle,new Point(clamped,0));
            if(x!=clamped)PublishViewport();
            if(previous.Y!=next.Y)Desktop.Move(Handle,new Point(Left,next.Y));
            else if(lyrics!=null && lyrics.Visible)lyrics.SetBoundsFromShelf();
            if(!movingSurface)RoundCorners();
            return;
        }
        if(!revealingWidth){
            var area=Screen.FromRectangle(next).WorkingArea;
            int left=area.Left,right=area.Right;
            if(next.Left<left || next.Right>right){
                // Use both surfaces while the shelf straddles the seam. Keeping
                // their outer edges fixed avoids resizing the WebView every pixel.
                foreach(var monitor in Screen.AllScreens){
                    if(!monitor.Bounds.IntersectsWith(next))continue;
                    left=Math.Min(left,monitor.WorkingArea.Left);
                    right=Math.Max(right,monitor.WorkingArea.Right);
                }
                left=Math.Min(left,next.Left);right=Math.Max(right,next.Right);
            }
            // A vertical glide changes neither the local clip nor the WebView layout.
            bool translateOnly=next.X==previous.X && next.Size==previous.Size &&
                left==Left && right-left==Width && Region!=null;
            if(translateOnly)Desktop.Move(Handle,new Point(left,next.Y));
            else{
                Desktop.Place(Handle,new Rectangle(left,next.Y,right-left,next.Height));
                RoundCorners();PublishViewport();
            }
        }
        AnnounceDock();
        if(lyrics!=null)lyrics.SetBoundsFromShelf();
    }
    bool CanSlideSurface(Rectangle next){
        var area=movingSurface?dragArea:Screen.FromRectangle(next).WorkingArea;
        if(Left!=area.Left || Width!=area.Width)return false;
        if(next.Left+panelInset>=Left && next.Right-panelInset<=Right)return true;
        // At an outside edge, let the monitor clip the overflow instead of
        // resizing the browser by a pixel for each mouse movement. At a seam
        // the normal spanning path must paint the portion on the other display.
        if(!movingSurface)return false;
        foreach(var monitor in Screen.AllScreens)
            if(monitor.WorkingArea!=area && monitor.Bounds.IntersectsWith(next))return false;
        return true;
    }
    void AnnounceDock(){
        if(!ready || !IsHandleCreated)return;
        var r=ScreenBounds();var area=Screen.FromRectangle(r).WorkingArea;
        bool bottom=Math.Abs(r.Bottom-area.Bottom)<=Math.Max(1,(int)Math.Round(scale*2));
        if((miniMode && !bottom) || bottom==lastBottomDock)return;
        lastBottomDock=bottom;Post(new {type="dock",bottom});
    }
    void FollowLyricsFold(string shape){
        if(lyrics==null || !lyrics.Visible)return;
        var shelf=ScreenBounds();
        if(shape.Length==0){lyrics.FollowFold(shelf,0,shelf.Width,null);return;}
        var panel=shape.Split(';')[0].Split(',');
        int y,width;
        if(panel.Length==5 && Region!=null && int.TryParse(panel[1],out y) && int.TryParse(panel[2],out width))
            using(var outline=Region.Clone()){
                outline.Translate(Left-shelf.X,0);
                lyrics.FollowFold(shelf,(int)Math.Round(y*shelf.Height/10000.0),(int)Math.Round(width*shelf.Width/10000.0),outline);
            }
    }
    void ApplySilhouette(){
        var region=new Region();region.MakeEmpty();
        foreach(var block in silhouette.Split(';')){
            var parts=block.Split(',');
            if(parts.Length!=5 && parts.Length!=6)continue;
            var n=new int[5];bool valid=true;
            for(int i=0;i<5;i++)if(!int.TryParse(parts[i],out n[i]) || Math.Abs((long)n[i])>20000)valid=false;
            if(!valid || n[2]<=0 || n[3]<=0)continue;
            int width=visibleFrame.Width;
            var rect=new Rectangle(visibleFrame.X-Left+(int)Math.Round(n[0]*width/10000.0),(int)Math.Round(n[1]*Height/10000.0),
                Math.Max(1,(int)Math.Round(n[2]*width/10000.0)),Math.Max(1,(int)Math.Round(n[3]*Height/10000.0)));
            using(var path=RoundedPath(rect,(int)Math.Round(n[4]*Height/5000.0))){
                int angle;
                if(parts.Length==6 && int.TryParse(parts[5],out angle) && angle>=-1500 && angle<=1500){
                    using(var rotation=new System.Drawing.Drawing2D.Matrix()){
                        rotation.RotateAt(angle/100f,new PointF(rect.Left+rect.Width/2f,rect.Top+rect.Height/2f));
                        path.Transform(rotation);
                    }
                }
                region.Union(path);
            }
        }
        Region=region;
    }
    // Non-Apple panes are display clients of the shelf's current player.
    // Never open another playback session just to read lyrics.
    sealed class LyricsFrame {
        public string source {get;set;}
        public string title {get;set;}
        public string[] lines {get;set;}
        public string fileId {get;set;}
        public int first {get;set;}
        public string key {get;set;}
    }
    LyricsPane NewLyricsPane(bool instant){
        var pane=new LyricsPane(ScreenBounds,scale,instant);
        var provider=source;
        if(provider!="apple")pane.UseExternal((key,line)=>{
            if(pane==lyrics && pane.Visible && source==provider && IsDirect(provider))
                Post(new {type="lyricsSeek",source=provider,key,line});
        });
        pane.VisibleChanged+=delegate{
            if(!Disposing && !IsDisposed)Post(new {type="lyricsWindow",source=provider,visible=pane.Visible && pane==lyrics});
        };
        pane.PinButton.Click+=delegate{TogglePin();};
        pane.BottomButton.Click+=async delegate{await view.CoreWebView2.ExecuteScriptAsync("$('toBottom').click()");};
        pane.FormClosed+=delegate{
            if(lyrics==pane){lyrics=null;Post(new {type="lyricsWindow",visible=false});}
        };
        return pane;
    }
    void EndEmbeddedLyrics(){
        if(embeddedLyrics!=null){embeddedLyrics.StopEmbedded();embeddedLyrics=null;}
    }
    protected override void WndProc(ref Message message)
    {
        if(bottomActive && message.Msg==0x112 && (message.WParam.ToInt64()&0xfff0)==0xf020){
            if(NativeBottom){
                if(bottomSettled)Post(new {type="bottomActivate",toggle=true});
                return;
            }
            Post(new {type="bottomExit"});return;
        }
        base.WndProc(ref message);
        if(message.Msg==0x1c && message.WParam==IntPtr.Zero && bottomSettled && !NativeBottom && IsHandleCreated)
            BeginInvoke((Action)EnsureBottomVisible);
        // Re-anchor Mini after a taskbar or display work area change.
        if((message.Msg==0x1a || message.Msg==0x7e) && miniMode && !bottomActive && IsHandleCreated)
            BeginInvoke((Action)delegate{if(miniMode && miniSlideStart.IsEmpty)DockMini(false);});
        if(message.Msg==0x47)AnnounceDock();
        if(message.Msg==0x47 && lyrics!=null && !lyrics.IsDisposed)lyrics.SetBoundsFromShelf();
        if(verificationScreen!=null && (message.Msg==0x47 || message.Msg==0x18) && Desktop.IsWindowVisible(message.HWnd)){
            visiblePositions++;
            if(!visibleFrame.IsEmpty && (!verificationScreen.Bounds.Contains(ScreenBounds()) ||
                !verificationScreen.Bounds.Contains(Desktop.Bounds(message.HWnd))))positionsOutsideMonitor++;
        }
    }
    // The first shape is the visible white panel. The window around it
    // keeps its Classic width throughout the fold and the return animation.
    static int ReadPanelInset(string shape,int width){
        int comma=shape.IndexOf(','),fraction;
        if(comma<1 || !int.TryParse(shape.Substring(0,comma),out fraction) ||
           fraction<0 || fraction>=5000)return 0;
        return (int)Math.Round(width*fraction/10000.0);
    }
    int FoldX(int inset){
        if(foldInset<=0)return visibleFrame.Left;
        return foldAnchor.Left+(int)Math.Round(foldOffset*(double)inset/foldInset);
    }
    int PanelLeft(Rectangle area,int x,int width,bool snap=false){
        int left=area.Left-panelInset,right=area.Right-width+panelInset;
        if(snap && Math.Min(Math.Abs(x-left),Math.Abs(x-right))<=snapDistance)
            return Math.Abs(x-left)<Math.Abs(x-right)?left:right;
        return Math.Max(left,Math.Min(x,right));
    }
    void DockMini(bool instant,bool snap=false){
        if(bottomActive || IsDisposed || Disposing || !IsHandleCreated)return;
        var origin=ScreenBounds();
        var area=Screen.FromRectangle(origin).WorkingArea;
        var target=new Rectangle(PanelLeft(area,origin.X,origin.Width,snap),
            area.Bottom-origin.Height,origin.Width,origin.Height);
        if(origin==target){AnnounceDock();return;}
        if(glidingToDock && windowTimer.Enabled && target==motionEnd)return;
        int duration=target.Y==origin.Y?145:Math.Min(420,210+Math.Abs(target.Y-origin.Y)/5);
        if(snap)anchorX=target.Left+target.Width/2;
        AnimateWindow(target,instant?0:duration,true,true);
    }
    void AnimateWindow(Rectangle target,int duration,bool release,bool glide=false)
    {
        glidingToDock=glide;
        windowTimer.Stop();motionStart=ScreenBounds();motionEnd=target;motionDuration=duration;settling=release;
        if(duration==0 || motionStart==target){FinishWindow(target);return;}
        if(!release){
            revealingWidth=true;RoundCorners();
            Post(new {type="widthMotion",active=true});
            Post(new {type="widthPlan",id=++widthSequence,startLeft=motionStart.Left-SurfaceLeft,startRight=motionStart.Right-SurfaceLeft,
                endLeft=target.Left-SurfaceLeft,endRight=target.Right-SurfaceLeft,duration});
        }
        windowClock.Restart();windowTimer.Start();
    }
    void FinishWindow(Rectangle target){
        windowTimer.Stop();glidingToDock=false;
        bool reveal=revealingWidth;revealingWidth=false;
        if(reveal)Post(new {type="widthPlanEnd",id=widthSequence});
        PlaceShelf(target);
        if(movingSurface && !dragging)FinishDragSurface();
        if(reveal){RoundCorners();PublishViewport();Post(new {type="widthMotion",active=false});}
        SavePosition();
    }
    void TickWindow()
    {
        if(revealingWidth){
            // A minimized or suspended WebView may never present another frame.
            if(windowClock.ElapsedMilliseconds>motionDuration+1000)FinishWindow(motionEnd);
            return;
        }
        double t=Math.Min(1,windowClock.Elapsed.TotalMilliseconds/motionDuration);
        double mix=settling && !glidingToDock?1-Math.Pow(1-t,3):t*t*(3-2*t);
        Func<int,int,int> blend=(a,b)=>a+(int)Math.Round((b-a)*mix);
        var next=new Rectangle(blend(motionStart.X,motionEnd.X),blend(motionStart.Y,motionEnd.Y),blend(motionStart.Width,motionEnd.Width),motionEnd.Height);
        if(t>=1){FinishWindow(motionEnd);return;}
        PlaceShelf(next);
    }
    void ChangeWidth(string mode,bool instant)
    {
        if(mode!="classic" && mode!="half" && mode!="wide") return;
        var current=ScreenBounds();var area=Screen.FromRectangle(current).WorkingArea;
        sizeMode=mode;
        int w=ModeWidth(area),x=Math.Max(area.Left,Math.Min(anchorX-w/2,area.Right-w));
        AnimateWindow(new Rectangle(x,current.Y,w,current.Height),instant?0:300,false);
        Post(new {type="size",mode=sizeMode});
    }
    void TogglePin(){
        pinned=!pinned;SetDisplayMode();SavePosition();
    }
    void SetDisplayMode()
    {
        // Bottom must stay above the taskbar. The pin keeps the lyrics drawer
        // open when focus leaves and is restored on the regular shelf.
        Desktop.SetPinned(Handle,bottomActive || pinned);
        if(lyrics!=null)lyrics.SetMode(pinned,this);
        Post(new {type="pin",pinned});
    }
    void Fail(Exception ex)
    {
        File.WriteAllText(Path.Combine(profile,"error.txt"),ex.ToString());
        if(!verify) MessageBox.Show(Edition.Error(ex,"Self Coverflow could not start. Check WebView2 and try again."),Text,MessageBoxButtons.OK,MessageBoxIcon.Error);
        Environment.ExitCode=1; Close();
    }
    async Task Initialize()
    {
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(profile,verify?"VerifyWebView":"WebView"),new CoreWebView2EnvironmentOptions { Language=Edition.Locale });
        await view.EnsureCoreWebView2Async(env);
        view.DefaultBackgroundColor=Color.Transparent;
        var core=view.CoreWebView2;
        if(verify)core.IsMuted=true;
        core.Settings.AreDefaultContextMenusEnabled=false;
        core.Settings.AreDevToolsEnabled=false;
        core.Settings.IsZoomControlEnabled=false;
        core.Settings.AreBrowserAcceleratorKeysEnabled=false;
        core.SetVirtualHostNameToFolderMapping("shelf.local",Path.Combine(baseDir,"app"),CoreWebView2HostResourceAccessKind.DenyCors);
#if LOCAL_FILES
        Directory.CreateDirectory(FileCovers);
        core.SetVirtualHostNameToFolderMapping("art.local",FileCovers,CoreWebView2HostResourceAccessKind.DenyCors);
#else
        core.AddWebResourceRequestedFilter("https://art.local/*",CoreWebView2WebResourceContext.Image);
        core.WebResourceRequested+=ServeCover;
#endif
        core.NavigationStarting+=(s,e)=> { if(e.Uri!="https://shelf.local/index.html") e.Cancel=true; };
        core.NewWindowRequested+=(s,e)=>e.Handled=true;
        core.WebMessageReceived+=async (s,e)=>{ if(e.Source!="https://shelf.local/index.html") return;
            try { await Command(e.TryGetWebMessageAsString()); } catch(Exception ex) { Notice(Edition.Error(ex,"Could not complete this action. Please try again.")); } };
        core.NavigationCompleted+=async (s,e)=>{
            try {
                if(!e.IsSuccess) throw new IOException(Edition.Text("无法载入唱片架界面：","Could not load Self Coverflow. ")+e.WebErrorStatus);
                ready=true;
                LayoutSurface();
                AnnounceDock();
                SetDisplayMode();
                Post(new {type="size",mode=sizeMode});
#if LOCAL_FILES
                Post(new{type="fileLibrary",tracks=new object[0]});
                await StartFileLibrary();
#else
                if(!verify)Playback.Changed=QueueMediaUpdate;
                Post(new {type="source",source,onlineSearch=!verify,checkAppleProgress=!verify});
                var inventory=RefreshRunningPlayers();
                await Reload(true);
                await PollMedia();
                await inventory;
                if(verify) {
                    if(Environment.GetCommandLineArgs().Contains("--qq-check")){
                        try{
                            int lines=await VerifyQQPlayback();
                            File.WriteAllText(Path.Combine(profile,"qq-check.json"),json.Serialize(new{played=true,lines}));
                            Environment.ExitCode=lines>0?0:2;
                        }catch(Exception ex){
                            File.WriteAllText(Path.Combine(profile,"qq-check.json"),json.Serialize(new{error=ex.GetType().Name,reason=ex is InvalidOperationException || ex is InvalidDataException?ex.Message:null,trace=ex.StackTrace}));
                            Environment.ExitCode=2;
                        }
                        Close();
                    }else if(Environment.GetCommandLineArgs().Contains("--site-check")){
                        Environment.ExitCode=await VerifySites()?0:2;
                        Close();
                    }else if(Environment.GetCommandLineArgs().Contains("--bottom-check")){
                        Environment.ExitCode=await VerifyBottom()?0:2;
                        Close();
                    }else if(Environment.GetCommandLineArgs().Contains("--drag-frames")){
                        Environment.ExitCode=await VerifyDragFrames()?0:2;
                        Close();
                    }else if(Environment.GetCommandLineArgs().Contains("--monitor-drag")){
                        Environment.ExitCode=await VerifyMonitorDrag()?0:2;
                        Close();
                    }else if(Environment.GetCommandLineArgs().Contains("--width-frames")){
                        Environment.ExitCode=await VerifyWidthFrames()?0:2;
                        Close();
                    }else if(Environment.GetCommandLineArgs().Contains("--compact-only")){
                        await Task.Delay(350);
                        Environment.ExitCode=await VerifyCompact(Screen.FromRectangle(ScreenBounds()).WorkingArea)?0:2;
                        Close();
                    }else await VerifyUI();
                    return;
                }
                if(Environment.GetCommandLineArgs().Contains("--bottom"))
                    await core.ExecuteScriptAsync("$('toBottom').click()");
                timer.Tick+=async delegate { if(!dragging) { await Task.WhenAll(RefreshRunningPlayers(),Reload(false),PollMedia()); } }; timer.Start();
#endif
            } catch(Exception ex){ Fail(ex); }
        };
        core.Navigate("https://shelf.local/index.html");
    }
    void Post(object data) { if(ready && !IsDisposed && !Disposing) view.CoreWebView2.PostWebMessageAsJson(json.Serialize(data)); }
    void Notice(string message) { Post(new {type="notice",message}); }
    void BeginWindowDrag(Point cursor)
    {
        if(miniMode || (windowTimer.Enabled && !settling))return;
        dragFrameId++;
        movingSurface=true;
        RoundCorners();
        windowTimer.Stop();dragging=true;dragCursor=cursor;dragOrigin=landing=ScreenBounds().Location;
        dragArea=Screen.FromRectangle(ScreenBounds()).WorkingArea;
    }
    async void RestoreDragClipAfterTimeout(int id){
        await Task.Delay(350);
        RestoreDragClip(id);
    }
    void FinishDragSurface(){
        Post(new {type="dragPresented",id=dragFrameId});
        RestoreDragClipAfterTimeout(dragFrameId);
    }
    void RestoreDragClip(int id){
        if(IsDisposed || Disposing || !movingSurface || dragging || !miniSlideStart.IsEmpty || id!=dragFrameId)return;
        movingSurface=false;
        RoundCorners();
    }
    void MoveDragCursor(Point cursor)
    {
        MoveWithSnap(new Point(dragOrigin.X+cursor.X-dragCursor.X,dragOrigin.Y+cursor.Y-dragCursor.Y),
            dragArea.Contains(cursor)?dragArea:Screen.FromPoint(cursor).WorkingArea);
    }
    void MoveWithSnap(Point raw,Rectangle area)
    {
        int gx,gy,w=dragging?visibleFrame.Width:ModeWidth(area);
        int x=Desktop.Attract(raw.X,area.Left,area.Right,w,snapDistance,out gx);
        int y=Desktop.Attract(raw.Y,area.Top,area.Bottom,Height,snapDistance,out gy);
        if(dragging){
            dragArea=area;
            int targetWidth=ModeWidth(area);
            double grip=Math.Max(0,Math.Min(1,(dragCursor.X-dragOrigin.X)/(double)w));
            gx+=(int)Math.Round((w-targetWidth)*grip);
            gx=Math.Max(area.Left,Math.Min(area.Right-targetWidth,gx));
            if(sizeMode=="wide")x=raw.X;
        }else if(sizeMode=="wide")x=gx=area.Left;
        landing=new Point(gx,Math.Max(area.Top,Math.Min(area.Bottom-Height,gy)));
        if(sizeMode!="wide")anchorX=gx+ModeWidth(area)/2;
        PlaceShelf(new Rectangle(x,y,w,Height));
    }
    async Task Reload(bool force)
    {
        if(reading || source!="apple") return;
        reading=true;
        int revision=sourceRevision;
        try {
            long db=File.GetLastWriteTimeUtc(Library.Database).Ticks, art=Directory.GetLastWriteTimeUtc(Library.Covers).Ticks;
            if(!force && db==dbStamp && art==artStamp) return;
            var next=await Task.Run(()=>{
                var collection=Library.Read();
                var serializer=new JavaScriptSerializer {MaxJsonLength=json.MaxJsonLength};
                return new {
                    items=collection,
                    covers=new HashSet<string>(collection.Where(a=>a.cover!=null).Select(a=>a.cover),StringComparer.Ordinal),
                    payload=serializer.Serialize(new {type="library",albums=collection.Select(a=>new {
                        a.id,a.title,a.artist,a.cover,a.favorite,a.count,storeId=a.storeAlbum.ToString(),
#if !LOCAL_FILES
                        linkKey=MusicCatalog.ApplePair(a.title,a.artist),
#endif
                        tracks=a.tracks.Select(t=>new {title=t.Title,artist=t.Artist}).ToArray()
                    }).ToArray()})
                };
            });
            if(revision!=sourceRevision)return;
            if(IsDisposed || Disposing)return;
            albums=next.items;coverNames=next.covers;dbStamp=db;artStamp=art;
            ++librarySnapshot;
            view.CoreWebView2.PostWebMessageAsJson(next.payload);
            if(!force)await PollMedia();
        } catch(Exception ex) {
            if(revision==sourceRevision && (force || albums.Count>0)) Post(new {type="libraryError",message=File.Exists(Library.Database)?Edition.Error(ex,"Could not read your library. Open Apple Music and refresh the shelf."):Edition.Text("请先在本机 Apple Music 中打开并同步资料库。","Open Apple Music on this PC and sync your library.")});
        } finally {
            reading=false;
            if(revision!=sourceRevision && source=="apple" && !IsDisposed && !Disposing)
                BeginInvoke((Action)(async delegate {await Reload(true);await PollMedia();}));
        }
    }
    async Task<bool> WaitForTrack(Album album,int index,Func<bool> cancelled)
    {
        for(int i=0;i<35 && !cancelled();i++){
            await Task.Delay(100);
            var state=await Playback.State(albums,false);
            if(state.albumId==album.id && state.playing && album.TrackIndex(state.title,state.artist)==index)return true;
        }
        return false;
    }
    async Task<bool> StepAlbum(Album album,bool unique,MediaState state,int target,Func<bool> cancelled)
    {
        int current=album.TrackIndex(state.title,state.artist);
        if(await Task.Run(()=>MusicClient.AlbumMenuAvailable() && !cancelled() &&
            MusicClient.PlayTrack(album,unique,album.tracks[target],cancelled))){
            return await WaitForTrack(album,target,cancelled);
        }
        if(cancelled())return false;
        // Transport buttons operate on the playback queue. Establish an album queue
        // before using them when playback came from outside the shelf or must wrap.
        if(albumQueueId!=album.id || Math.Abs(current-target)!=1){
            if(!await Task.Run(()=>MusicClient.Play(album,unique,cancelled)) ||
                !await WaitForTrack(album,0,cancelled))return false;
            current=0;
        }
        if(current!=target && state.paused && !cancelled() && !await Playback.Resume())return false;
        while(current!=target && !cancelled()){
            bool forward=target>current;
            double before=forward?-1:await Playback.TrackPosition();
            if(!await Task.Run(()=>MusicClient.StepPlayer(forward,cancelled)))return false;
            if(!forward && before>=2){
                // Music interprets Back as rewind once the song is under way.
                // Press again only after observing that rewind on the same track.
                for(int i=0;i<10 && !cancelled();i++){
                    await Task.Delay(90);
                    var seen=await Playback.State(albums,false);
                    if(seen.albumId!=album.id || album.TrackIndex(seen.title,seen.artist)!=current)break;
                    double position=await Playback.TrackPosition();
                    if(position>=0 && position<=1){
                        await Task.Delay(180);
                        seen=await Playback.State(albums,false);
                        if(seen.albumId!=album.id || album.TrackIndex(seen.title,seen.artist)!=current)break;
                        if(!await Task.Run(()=>MusicClient.StepPlayer(false,cancelled)))return false;
                        break;
                    }
                }
            }
            current+=forward?1:-1;
            if(!await WaitForTrack(album,current,cancelled))return false;
        }
        return !cancelled();
    }
    async Task<bool> AlbumTransport(string cmd,int token)
    {
        Func<bool> cancelled=()=>Volatile.Read(ref request)!=token || IsDisposed;
        var state=await Playback.State(albums,false);
        var album=albums.FirstOrDefault(a=>a.id==state.albumId);
        if(album==null || cancelled())return false;
        bool unique=albums.Count(a=>String.Equals(a.title,album.title,StringComparison.OrdinalIgnoreCase))==1;
        if(cmd=="repeatOne" || cmd=="repeatOff")
            return await Task.Run(()=>MusicClient.SetRepeat(cmd=="repeatOne"?"one":"off",cancelled));
        bool repeat=cmd=="repeatAlbum";
        var target=album.RelativeTrack(state.title,state.artist,repeat?0:cmd=="nextTrack"?1:-1);
        if(target==null)return false;
        if(!repeat){
            bool ok=await StepAlbum(album,unique,state,album.tracks.IndexOf(target),cancelled);
            if(!cancelled())albumQueueId=ok?album.id:null;
            return ok;
        }
        // Repeat All loops the native queue. Establish the album queue at the
        // current track using the same background path as the navigation buttons.
        if(albumQueueId!=album.id){
            double position=await Playback.TrackPosition();
            if(cancelled() || !await StepAlbum(album,unique,state,album.tracks.IndexOf(target),cancelled) || cancelled())return false;
            if(state.paused && !await Playback.PauseForSwitch(cancelled))return false;
            if(position>=0 && !cancelled())await Task.Run(()=>MusicClient.Scrubber(position));
            if(cancelled())return false;
            albumQueueId=album.id;
        }
        return await Task.Run(()=>MusicClient.SetRepeat("album",cancelled));
    }

    static string SourceTitle(string value){
#if !LOCAL_FILES
        if(IsDirect(value))return "Self Coverflow · "+SiteName(value);
#endif
        return value=="apple"?"Self Coverflow · Apple Music":"Self Coverflow";
    }
    void SelectSource(string value)
    {
        if(source==value)return;
        request++;sourceRevision++;source=value;
        repeatGeneration++;repeatMode=null;nextRepeatRead=DateTime.MinValue;
#if !LOCAL_FILES
        CancelNetEase();CancelOnline();StopSite();Text=SourceTitle(value);
#endif
        if(!verify && value.Length>0)File.WriteAllText(Path.Combine(profile,"source.txt"),value);
        if(lyrics!=null)lyrics.Close();
        EndEmbeddedLyrics();
        coverNames.Clear();
        albums=new List<Album>();albumQueueId=null;dbStamp=artStamp=-1;lastMedia=null;
        Post(new {type="source",source,onlineSearch=!verify,checkAppleProgress=!verify});
    }

    async Task Command(string cmd)
    {
        if(cmd.StartsWith("bottom:",StringComparison.Ordinal)){await BottomCommand(cmd);return;}
        if(cmd=="lyrics" || cmd=="lyrics:instant"){
            if(source.Length==0 || bottomActive || miniMode)return;
            if(lyrics==null){
                lyrics=NewLyricsPane(cmd=="lyrics:instant");
                if(source=="apple")lyrics.SetSong(songTitle);
                lyrics.Start(pinned,this);
            }else lyrics.ShowRequested();
            return;
        }
        const string framePrefix="lyricsFrame:";
        if(cmd.StartsWith(framePrefix,StringComparison.Ordinal)){
            if(lyrics==null || !lyrics.Visible || source=="apple")return;
            var sheet=json.Deserialize<LyricsFrame>(cmd.Substring(framePrefix.Length));
            if(sheet==null || sheet.source!=source)return;
#if LOCAL_FILES
            await ShowFileLyrics(sheet.title,sheet.fileId);
#else
            lyrics.SetExternal(sheet.title,sheet.lines,sheet.first,IsDirect(source)?sheet.key:"");
#endif
            return;
        }
        if(cmd=="foldShelf" || cmd=="foldShelf:instant"){
            if(miniMode || bottomActive || dragging || windowTimer.Enabled)return;
            bool instant=cmd.EndsWith(":instant",StringComparison.Ordinal);
            if(sizeMode!="classic")ChangeWidth("classic",instant);
            while(revealingWidth && !Disposing && !IsDisposed)await Task.Delay(16);
            if(IsDisposed || Disposing || bottomActive || dragging || sizeMode!="classic")return;
            DockMini(instant);
            while(!IsDisposed && !Disposing && windowTimer.Enabled)await Task.Delay(16);
            if(!IsDisposed && !Disposing && !dragging && !bottomActive && sizeMode=="classic" &&
                ScreenBounds().Bottom==Screen.FromRectangle(ScreenBounds()).WorkingArea.Bottom)
                Post(new {type="foldShelf"});
            return;
        }
        if(bottomActive && (cmd.StartsWith("size:") || cmd.StartsWith("drag") || cmd.StartsWith("shape:")))return;
        if(cmd.StartsWith("dragPresented:",StringComparison.Ordinal)){
            int id;
            if(int.TryParse(cmd.Substring(14),out id))RestoreDragClip(id);
            return;
        }
#if LOCAL_FILES
        if(await FileCommand(cmd))return;
        var action=cmd.Split(':')[0];
        if(!new[]{"widthFrame","miniMode","miniFolded","miniDrag","shape","size","pin","close","dragStart","drag","dragEnd","browse"}.Contains(action))return;
#endif
        if(cmd.StartsWith("widthFrame:",StringComparison.Ordinal)){
            var sample=cmd.Split(':');int id,left,right;
            if(!revealingWidth || sample.Length!=5 || !int.TryParse(sample[1],out id) || id!=widthSequence ||
                !int.TryParse(sample[2],out left) || !int.TryParse(sample[3],out right) || right<=left ||
                left < -ClientSize.Width || right > 2L*ClientSize.Width)return;
            if(sample[4]=="done"){FinishWindow(motionEnd);return;}
            PlaceShelf(new Rectangle(SurfaceLeft+left,motionStart.Y,right-left,motionStart.Height));return;
        }
        if(cmd.StartsWith("miniMode:",StringComparison.Ordinal)){
            miniMode=cmd=="miniMode:on";miniSlideStart=Rectangle.Empty;
            if(cmd=="miniMode:restore" && embeddedLyrics!=null){
                var pane=embeddedLyrics;embeddedLyrics=null;lyrics=pane;
                pane.Start(pinned,this);FollowLyricsFold(silhouette);
            }else if(!miniMode)EndEmbeddedLyrics();
            return;
        }
        if(cmd=="miniFolded"){
            if(miniMode)DockMini(false);
            if(miniMode && lyrics!=null && lyrics.Visible){
                Post(new {type="carryLyrics"});
                if(source!="apple")lyrics.Close();
            }
            return;
        }
        if(cmd.StartsWith("miniDrag:",StringComparison.Ordinal)){
            if(!miniMode)return;
            var arg=cmd.Substring(9);
            if(arg=="start"){
                if(glidingToDock){windowTimer.Stop();glidingToDock=false;}
                miniSlideStart=ScreenBounds();
                dragArea=Screen.FromRectangle(miniSlideStart).WorkingArea;
                dragFrameId++;movingSurface=true;RoundCorners();
            }else if(arg=="end"){
                miniSlideStart=Rectangle.Empty;
                DockMini(false,true);
                if(!windowTimer.Enabled){
                    if(movingSurface)FinishDragSurface();
                    SavePosition();
                }
            }
            else{
                int delta;if(miniSlideStart.IsEmpty || !int.TryParse(arg,out delta))return;
                var start=miniSlideStart;
                int raw=start.X+(int)Math.Round((double)delta*start.Width/10000);
                var center=new Point(raw+start.Width/2,start.Top+start.Height/2);
                if(!dragArea.Contains(center))dragArea=Screen.FromPoint(center).WorkingArea;
                var area=dragArea;
                int x=PanelLeft(area,raw,start.Width);
                PlaceShelf(new Rectangle(x,area.Bottom-start.Height,start.Width,start.Height));anchorX=x+start.Width/2;
            }
            return;
        }
        if(cmd.StartsWith("shape:",StringComparison.Ordinal)){
            var value=cmd.Substring(6);if(value.Length>240 || value==silhouette)return;
            if(silhouette.Length==0 && lyrics!=null && lyrics.Visible)Post(lyrics.FoldPreview());
            int oldInset=panelInset;
            silhouette=value;
            panelInset=ReadPanelInset(value,visibleFrame.Width);
            if(panelInset!=oldInset){
                var area=Screen.FromRectangle(visibleFrame).WorkingArea;
                // Recover the original Mini center even if Classic needs to
                // shift inward. Use the actual fold progress in both directions.
                if(panelInset<oldInset && (oldInset>=foldInset || foldWork!=area ||
                   visibleFrame.X!=FoldX(oldInset))){
                    foldWork=area;
                    foldAnchor=visibleFrame;
                    foldAnchor.X=Math.Max(area.Left,Math.Min(area.Right-visibleFrame.Width,visibleFrame.X));
                    foldOffset=visibleFrame.X-foldAnchor.X;
                    foldInset=oldInset;
                }else if(panelInset>oldInset && oldInset==0 && (foldAnchor!=visibleFrame || foldWork!=area)){
                    foldWork=area;foldAnchor=visibleFrame;foldOffset=0;foldInset=0;
                }
                int x=PanelLeft(area,FoldX(panelInset),visibleFrame.Width);
                if(x!=visibleFrame.X){
                    PlaceShelf(new Rectangle(x,visibleFrame.Y,visibleFrame.Width,visibleFrame.Height));
                    anchorX=x+visibleFrame.Width/2;
                }
            }
            RoundCorners();FollowLyricsFold(value);return;
        }
        if(cmd=="miniLyrics:off"){if(!bottomActive || !keepEmbedded)EndEmbeddedLyrics();return;}
        if(cmd=="miniLyrics:on"){
            if(verify && bottomActive){
                Post(new {type="miniLyrics",lines=new[]{"A quiet street","Light on the windows","The city wakes up","We take the long way home"},first=1,key=""});
                return;
            }
            if(source!="apple" || (embeddedLyrics!=null && !keepEmbedded))return;
            if(embeddedLyrics!=null){
                embeddedLyrics.StartEmbedded((rows,first,key)=>Post(new {type="miniLyrics",lines=rows,first,key}),++lyricSession);
                return;
            }
            embeddedLyrics=lyrics ?? NewLyricsPane(true);lyrics=null;
            embeddedLyrics.SetSong(songTitle);
            embeddedLyrics.StartEmbedded((rows,first,key)=>Post(new {type="miniLyrics",lines=rows,first,key}),++lyricSession);
            return;
        }
        if(cmd.StartsWith("miniSeek:",StringComparison.Ordinal)){
            var address=cmd.Split(':');int line;
            if(embeddedLyrics!=null && address.Length==3 && int.TryParse(address[2],out line))
                await embeddedLyrics.SeekEmbedded(address[1],line);
            return;
        }
#if !LOCAL_FILES
        if(cmd=="apple:reviewApproval"){await ReviewAppleApproval();return;}
        if(cmd=="apple:checkApproval"){await FindExistingAppleApproval();return;}
        if(cmd.StartsWith("albumSave:",StringComparison.Ordinal)){await SaveAlbum(cmd);return;}
        if(cmd.StartsWith("lookup:",StringComparison.Ordinal)){await LookupCommand(cmd);return;}
        if(cmd.StartsWith("site:",StringComparison.Ordinal)){await SiteCommand(cmd);return;}
        if(cmd.StartsWith("qqweb:",StringComparison.Ordinal) || cmd.StartsWith("kgweb:",StringComparison.Ordinal)){
            await OnlineCommand(cmd);return;
        }
        if(cmd.StartsWith("netease:",StringComparison.Ordinal)){
            if(source=="netease")await NetEaseCommand(cmd);
            return;
        }
#endif
        if(cmd.StartsWith("source:",StringComparison.Ordinal)){
            var value=cmd.Substring(7);
            if(!installedPlayers.Contains(value) || value==source)return;
            SelectSource(value);
            await Reload(true);await PollMedia();
            return;
        }
        if(source!="apple"){
            if(cmd.StartsWith("open:"))return;
            bool resume=cmd.StartsWith("resume:",StringComparison.Ordinal);
            if(cmd=="previousTrack" || cmd=="nextTrack" || cmd=="toggle" || resume || cmd=="repeatOne" || cmd=="repeatAlbum" || cmd=="repeatOff"){
                int revision=sourceRevision;
                bool ok=false;
                try{ok=await Playback.ControlLocal(source,resume?"resume":cmd=="toggle"?"pause":cmd);}
                catch(Exception ex){Debug.WriteLine(ex);}
                if(revision==sourceRevision){
                    await PollMedia(true);
                    if(revision==sourceRevision){
                        string message=ok?null:Edition.Text("播放器未接受操作。","The player did not accept the command.");
                        Post(new {type="albumCommandDone",message});
                        int localSerial;
                        if(resume && !ok && int.TryParse(cmd.Substring(7),out localSerial))Post(new {type="playFailed",serial=localSerial,message});
                    }
                }
                return;
            }
        }
        if(cmd=="previousTrack" || cmd=="nextTrack" || cmd=="repeatOne" || cmd=="repeatAlbum" || cmd=="repeatOff"){
            if(verify){Post(new {type="albumCommandDone"});return;}
            int albumToken=++request,albumRevision=sourceRevision;
            string message=null;
            await transportCommands.WaitAsync();
            try{
                if(albumToken==request && !await AlbumTransport(cmd,albumToken))
                    message=Edition.Text("Apple Music 未确认本次专辑播放操作。","Apple Music could not confirm the album playback change.");
            }catch(Exception ex){Debug.WriteLine(ex);message=Edition.Text("Apple Music 播放控制暂不可用。","Apple Music playback controls are unavailable.");}
            finally{transportCommands.Release();}
            if(!IsDisposed && albumRevision==sourceRevision){
                if(albumToken==request && cmd.StartsWith("repeat",StringComparison.Ordinal)){
                    repeatGeneration++;nextRepeatRead=DateTime.MinValue;
                    if(message==null)repeatMode=cmd=="repeatOne"?"one":cmd=="repeatAlbum"?"album":"off";
                }
                while(polling && !IsDisposed && albumRevision==sourceRevision)await Task.Delay(30);
                if(!IsDisposed && albumRevision==sourceRevision){
                    await PollMedia(true);
                    // A source switch resets transportBusy on its own. A superseding
                    // play in this source still needs the lock released, silently.
                    if(albumRevision==sourceRevision)
                        Post(new {type="albumCommandDone",message=albumToken==request?message:null});
                }
            }
            return;
        }
        if(cmd=="syncPlayback"){await PollMedia(true);return;}
        if(verify && (cmd=="toggle" || cmd.StartsWith("resume:",StringComparison.Ordinal))){verifiedToggles++;return;}
        if(verify && cmd.StartsWith("open:",StringComparison.Ordinal)){verifiedOpens++;return;}
        if(cmd.StartsWith("browse:",StringComparison.Ordinal)) {
            long sequence;
            if(long.TryParse(cmd.Substring(7),out sequence)) {
                browseSequence=sequence; browseTimer.Stop(); browseTimer.Start();
            }
            return;
        }
        if(cmd=="close"){Close();return;}
        if(cmd.StartsWith("size:",StringComparison.Ordinal)){
            var args=cmd.Split(':');ChangeWidth(args[1],args.Length>2 && args[2]=="instant");return;
        }
        if(cmd=="reload"){await Reload(true);await PollMedia();return;}
        if(cmd=="pin"){TogglePin();return;}
        if(cmd=="dragStart"){
            // WebView input verification has its own pointer, separate from the user's mouse.
            BeginWindowDrag(verify?new Point(visibleFrame.X+visibleFrame.Width/2,visibleFrame.Y+16):Cursor.Position);return;
        }
        if(cmd.StartsWith("dragEnd",StringComparison.Ordinal)){
            if(dragging){
                if(!verify)MoveDragCursor(Cursor.Position);
                dragging=false;
                if(sizeMode=="wide" && Screen.FromPoint(dragCursor).WorkingArea!=dragArea)anchorX=dragArea.Left+dragArea.Width/2;
                AnimateWindow(new Rectangle(landing,new Size(ModeWidth(dragArea),visibleFrame.Height)),cmd=="dragEnd:instant"?0:167,true);
            }
            return;
        }
        if(cmd=="drag" && dragging){
            MoveDragCursor(verify?dragCursor:Cursor.Position);return;
        }
        bool toggle=cmd=="toggle";
        var fields=cmd.Split(new[]{':'},3);
        int serial=0;
        if(!toggle && (fields.Length<2 || (fields[0]!="open" && fields[0]!="resume") || !int.TryParse(fields[1],out serial)))return;
        int token=++request;
        bool played=false;
        Func<bool> cancelled=()=>Volatile.Read(ref request)!=token;
#if !LOCAL_FILES
        Album watchAlbum=null;
        int watchTrack=-1;
        bool newQueue=false;
        var startClock=Stopwatch.StartNew();
#endif
        string failure=Edition.Text("无法在 Apple Music 中开始播放。","Apple Music could not start playback.");
        await transportCommands.WaitAsync();
        try{
            if(token!=request)return;
            if(toggle)played=await Playback.Toggle();
            else if(fields[0]=="resume")played=await Playback.Resume();
            else if(fields.Length==3){
                var target=fields[2].Split(':');
                var a=albums.FirstOrDefault(item=>item.id==target[0]);
                int index=-1;
                if(a!=null && (target.Length==1 || (target.Length==2 && int.TryParse(target[1],out index) && index>=0 && index<a.tracks.Count))){
                    var state=await Playback.State(albums,false);
                    if(token!=request)return;
#if !LOCAL_FILES
                    if(source=="apple"){
                        watchAlbum=a;
                        watchTrack=index;
                        newQueue=!AppleStart.Matches(a,index,state);
                        cancelled=()=>Volatile.Read(ref request)!=token || startClock.ElapsedMilliseconds>=42000;
                        if(cancelled()){Post(new {type="playFailed",serial,message=failure});return;}
                    }
#endif
                    if(state.albumId==a.id && (index<0 || a.TrackIndex(state.title,state.artist)==index))played=state.playing || await Playback.Resume();
                    else if(!await Playback.PauseForSwitch(cancelled)){
                        failure=Edition.Text("Apple Music 尚未暂停当前曲目，请重试。","Apple Music has not paused the current track. Try again.");
                    }else if(token==request){
                        bool unique=albums.Count(item=>String.Equals(item.title,a.title,StringComparison.OrdinalIgnoreCase))==1;
                        if(cancelled()){Post(new {type="playFailed",serial,message=failure});return;}
                        // The same progress watcher verifies albums and individual
                        // tracks after releasing the native transport semaphore.
                        if(index<0)played=await Task.Run(()=>MusicClient.Play(a,unique,cancelled));
                        else played=await Task.Run(()=>MusicClient.PlayTrack(a,unique,a.tracks[index],cancelled));
                    }
                }
            }
        }catch(Exception ex){Debug.WriteLine(ex);}
        finally{transportCommands.Release();}
        if(token!=request || IsDisposed)return;
        if(!played){
            if(toggle)Notice(Edition.Text("Apple Music 当前没有可控制的播放会话。","Play a song in Apple Music to connect playback controls."));
            else Post(new {type="playFailed",serial,message=failure});
        }
        await PollMedia(true);
#if !LOCAL_FILES
        if(played && watchAlbum!=null && token==request)
            await ConfirmAppleStart(watchAlbum,watchTrack,newQueue,serial,token,startClock);
#endif
    }
    async Task<bool> VerifySearch()
    {
        var core=view.CoreWebView2;
        int opens=verifiedOpens,toggles=verifiedToggles;
        string ready=await core.ExecuteScriptAsync(@"(()=>{
            if(mode!=='favorites')toggleFilter();
            $('searchToggle').click();
            query.value='__not_a_real_album_92f23__';query.dispatchEvent(new Event('input'));
            if($('searchEmpty').hidden || document.activeElement!==query)return false;
            const album=all.find(a=>!a.favorite && a.id!==playingCard?.id && searchable(a.title)) || all.find(a=>searchable(a.title));
            if(!album)return false;
            query.value=album.title;query.dispatchEvent(new Event('input'));
            window.testSearchId=results[0]?.album.id;
            return !!testSearchId && !$('searchPanel').hidden && results.every(r=>r.singer?.name || r.album.title);
        })()");
        if(ready!="true")return false;
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyDown\",\"key\":\"Enter\",\"code\":\"Enter\",\"windowsVirtualKeyCode\":13}");
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchKeyEvent","{\"type\":\"keyUp\",\"key\":\"Enter\",\"code\":\"Enter\",\"windowsVirtualKeyCode\":13}");
        // Wait past the ordinary idle return and exercise a real metadata refresh.
        await Task.Delay(3700);
        await core.ExecuteScriptAsync("updateList(true,true)");
        bool landed=await core.ExecuteScriptAsync("searchSelection===testSearchId && !motion?.following && !lookup.classList.contains('open') && visible[wrap(Math.round(cursor),visible.length)].id===testSearchId && !document.getElementById('scrub')")=="true";
        bool albumOnly=landed && verifiedOpens==opens && verifiedToggles==toggles;
        bool song=await core.ExecuteScriptAsync(@"(()=>{
            const item=all.find(a=>a.tracks?.length>1 && searchable(a.tracks[1].title));
            if(!item)return !all.some(a=>a.tracks?.length>1);
            showSearch();query.value=item.tracks[1].title;renderResults();
            if(getComputedStyle(sizeHandle).visibility!=='hidden' || document.activeElement!==query)return false;
            const idx=results.findIndex(r=>r.trackIndex>=0 && searchable(r.album.tracks[r.trackIndex].title)===searchable(query.value));
            if(idx<0)return false;
            const hit=results[idx],prior=driveSoundEnabled;driveSoundEnabled=false;
            chooseResult(idx);
            const ok=pendingPlay?.track===hit.album.tracks[hit.trackIndex] && searchSelection===hit.album.id;
            endPending();driveSoundEnabled=prior;searchSelection=null;return ok;
        })()")=="true";
        await Task.Delay(450);
        return albumOnly && song && Height==(int)Math.Round(306*scale);
    }
    async Task<bool> VerifyDrag(int[] point,int distance,bool cancel=false)
    {
        var core=view.CoreWebView2;
        bool isolated=false;
        foreach(var action in new[]{"mousePressed","mouseMoved","mouseReleased"}){
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new {
                type=action,x=point[0],y=point[1]+(action=="mousePressed"?0:distance),
                button="left",buttons=action=="mouseReleased"?0:1,clickCount=1
            }));
            if(action=="mouseMoved"){
                isolated=await core.ExecuteScriptAsync("document.querySelectorAll('.cover.pulling').length===1 && pulledCard?.dataset.id===testPullId && !covers.style.transform")=="true";
                if(cancel)await core.ExecuteScriptAsync("stage.dispatchEvent(new PointerEvent('pointercancel',{pointerId}))");
            }
        }
        return isolated;
    }
    async Task PullControl(string id,int deltaY,int deltaX=0,Func<Task> onMove=null,Func<Task> onPress=null,int? releaseY=null,bool fixedScreenX=false){
        var core=view.CoreWebView2;
        // Let the WebView commit the last resize/focus change before hit testing.
        await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",json.Serialize(new {
            expression="new Promise(done=>{requestAnimationFrame(()=>requestAnimationFrame(()=>done(true)));setTimeout(()=>done(false),250)})",
            awaitPromise=true
        }));
        var point=json.Deserialize<int[]>(await core.ExecuteScriptAsync("(()=>{const r=$('"+id+"').getBoundingClientRect();return [Math.round(r.x+r.width*"+(id=="miniRail"?".38":".5")+"),Math.round(r.y+r.height*"+(id=="grip"?".78":".45")+")]})()"));
        int surfaceStart=SurfaceLeft;
        foreach(string action in new[]{"mousePressed","mouseMoved","mouseReleased"}){
            // CDP takes client coordinates. Keep the release at the physical
            // pointer position when the WebView has moved underneath it.
            int shift=fixedScreenX && action=="mouseReleased"?(int)Math.Round((SurfaceLeft-surfaceStart)/scale):0;
            await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new {
                type=action,x=point[0]+(action=="mousePressed"?0:deltaX)-shift,y=point[1]+(action=="mousePressed"?0:action=="mouseReleased"?(releaseY??deltaY):deltaY),
                button="left",buttons=action=="mouseReleased"?0:1,clickCount=1}));
            if(action=="mousePressed" && onPress!=null)await onPress();
            if(action=="mousePressed")await Task.Delay(32);
            if(action=="mouseMoved" && (fixedScreenX || onMove!=null)){
                await Task.Delay(80);
                if(onMove!=null)await onMove();
            }
        }
        await Task.Delay(400);
        for(int i=0;i<15 && await core.ExecuteScriptAsync("window.compactShelf.transitioning")=="true";i++)
            await Task.Delay(40);
    }
    async Task<bool> VerifyCompact(Rectangle area){
        var core=view.CoreWebView2;
        // The preceding checks open a separate lyrics window. Give the shelf
        // focus again before delivering real mouse input through WebView2.
        Activate();view.Focus();
        await PullControl("sizeHandle",172);
        bool free=await core.ExecuteScriptAsync("!document.querySelector('main.mini') && document.body.dataset.mode==='classic'")=="true";
        PlaceShelf(new Rectangle(visibleFrame.Left,area.Bottom-Height,visibleFrame.Width,Height));await Task.Delay(100);
        // Start a live return-to-playing animation on the same event as the press.
        // Compare the actual cover against the shelf, including a media refresh while held.
        bool coverHeld=true;
        foreach(var target in new[]{"grip","sizeHandle"}){
            await core.ExecuteScriptAsync(@"document.addEventListener('pointerdown',()=>{
                stopRoll();cursor=index=0;draw();rollTo(1,true);
                const card=posed.find(item=>item.position===0).card;
                window.dragCoverX=()=>card.getBoundingClientRect().left-document.querySelector('main').getBoundingClientRect().left;
                window.dragStartX=dragCoverX();
            },{capture:true,once:true})");
            await PullControl(target,0,0,async delegate{
                if(target=="grip"){
                    var pos=ScreenBounds();
                    int delta=pos.Right+90<=area.Right?75:-75;
                    MoveWithSnap(new Point(pos.Left+delta,pos.Top),area);
                }
                await Task.Delay(100);
                coverHeld &= await core.ExecuteScriptAsync("Math.abs(dragCoverX()-dragStartX)<0.1")=="true";
            },async delegate{await core.ExecuteScriptAsync("updateList(true)");});
            // A click on the sizing handle cycles the width.
            ChangeWidth("classic",true);await Task.Delay(80);
        }
        await core.ExecuteScriptAsync(@"stopRoll();cursor=index=0;draw();
            const previewRecord=visible.find(a=>a.cover && a.title.startsWith('Imagine')) || visible.find(a=>a.cover);
            if(previewRecord){
                media={title:previewRecord.title.split(' (')[0],artist:previewRecord.artist,albumId:previewRecord.id,available:true,paused:true,canStep:true};
                index=cursor=visible.indexOf(previewRecord);status();draw();
            }");
        double edgeAt60=0,edgeAt90=0;bool counterforce=true;
        var dockedPosition=ScreenBounds();
        foreach(var left in new[]{area.Left,area.Left+(area.Width-dockedPosition.Width)/2,area.Right-dockedPosition.Width}){
            PlaceShelf(new Rectangle(left,dockedPosition.Y,dockedPosition.Width,dockedPosition.Height));
            await Task.Delay(90);
            foreach(var distance in new[]{60,90}){
                await PullControl("sizeHandle",distance,0,async delegate{
                    var edge=json.Deserialize<double>(await core.ExecuteScriptAsync("parseFloat($('foldSurface').style.top) || 0"));
                    if(distance==60)edgeAt60=edge;else edgeAt90=edge;
                });
            }
            counterforce &= edgeAt60>=8 && edgeAt60<=18 && edgeAt90>=22 && edgeAt90<=36 && !miniMode;
        }
        PlaceShelf(dockedPosition);await Task.Delay(90);
        await PullControl("sizeHandle",150,0,null,null,65);
        bool reversed=!miniMode && await core.ExecuteScriptAsync("!document.querySelector('main.folding')")=="true";
        await PullControl("sizeHandle",172);
        bool folded=await core.ExecuteScriptAsync("!!document.querySelector('main.mini') && !$('miniSleeve').hidden && $('miniLyrics').hidden && Math.abs(innerHeight-$('miniRail').getBoundingClientRect().bottom)<2 && getComputedStyle(sizeHandle).outlineStyle==='none'")=="true";
        if(!folded){
            File.WriteAllText(Path.Combine(profile,"compact-check.json"),await core.ExecuteScriptAsync("({free:"+ (free?"true":"false")+",mode:document.body.dataset.mode,state:document.querySelector('main').className,bottom:$('miniRail').getBoundingClientRect().bottom,height:innerHeight,outline:getComputedStyle(sizeHandle).outlineStyle,title:sizeHandle.title,hidden:$('miniLyrics').hidden})"));
            return false;
        }
        using(var fs=File.Create(Path.Combine(profile,"mini-fan.png")))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,fs);
        bool clipped=Region!=null && !Region.IsVisible(3,3);
        var start=ScreenBounds();
        int dx=start.X>area.Left+start.Width/4?-75:75;
        await PullControl("miniSleeve",-25,dx);
        var moved=ScreenBounds();
        bool horizontal=Math.Abs(moved.Left-start.Left)>10 && moved.Bottom==area.Bottom && miniMode &&
            await core.ExecuteScriptAsync("document.querySelector('main.mini')!==null && !$('miniSleeve').hidden && $('miniLyrics').hidden && ['miniRail','foldSurface','miniSleeve'].every(id=>getComputedStyle($(id)).borderRadius==='2px') && !!$('miniCaption').textContent")=="true";
        await core.ExecuteScriptAsync("window.beforeReveal=$('miniSleeve').getBoundingClientRect().top");
        bool pressed=false;
        await PullControl("miniSleeve",28,0,async delegate{
            pressed=await core.ExecuteScriptAsync("$('miniSleeve').getBoundingClientRect().top>beforeReveal+9 && Math.abs($('miniRail').getBoundingClientRect().bottom-innerHeight)<2")=="true";
        });
        bool rebounded=await core.ExecuteScriptAsync("Math.abs($('miniSleeve').getBoundingClientRect().top-beforeReveal)<1 && $('miniLyrics').hidden")=="true";
        bool locked=await core.ExecuteScriptAsync("(()=>{const prev=index;step(1);stage.dispatchEvent(new WheelEvent('wheel',{deltaY:120,cancelable:true}));return window.compactShelf.locksAlbums && prev===index && !wheelActive})()")=="true";
        await PullControl("miniRail",24);
        bool opened=await core.ExecuteScriptAsync(@"(()=>{
            const r=$('miniRail').getBoundingClientRect(),l=$('miniLyrics').getBoundingClientRect();
            const inside=id=>{const e=$(id),b=e.getBoundingClientRect();return e.contains(document.elementFromPoint(b.x+b.width/2,b.y+b.height/2));};
            return !$('miniLyrics').hidden && l.height>60 && Math.abs(l.width-r.width)<1 && Math.abs(l.bottom-r.top-2)<=1 && Math.abs(r.bottom-innerHeight)<2
                && getComputedStyle($('miniLyrics')).borderRadius==='2px' && $('pin').getBoundingClientRect().bottom<r.top
                && $('miniSleeve').getBoundingClientRect().top>r.top && inside('menu') && inside('pin') && inside('transport');
        })()")=="true";
        using(var fs=File.Create(Path.Combine(profile,"mini-drawer.png")))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,fs);
        await PullControl("miniRail",-88);
        await PullControl("sizeHandle",-100);
        bool restored=await core.ExecuteScriptAsync("!document.querySelector('main.folding') && $('miniLyrics').hidden && document.body.dataset.mode==='classic'")=="true";
        bool clean=embeddedLyrics==null && silhouette.Length==0;
        await Command("lyrics:instant");var original=lyrics;Activate();view.Focus();
        var lyricStart=Desktop.Bounds(original.Handle);
        Func<Task> markCover=async delegate{await core.ExecuteScriptAsync("window.classicCover=posed.find(item=>item.position===Math.round(cursor))?.card.getBoundingClientRect()");};
        bool resisted=false,lyricsFollowed=false,heldBeforeContact=false;
        string contactState=null;
        await PullControl("sizeHandle",22,0,async delegate{
            resisted=await core.ExecuteScriptAsync("parseFloat($('foldSurface').style.top)>0 && parseFloat($('foldSurface').style.top)<5")=="true";
            heldBeforeContact=await core.ExecuteScriptAsync(@"(()=>{
                const panel=$('foldSurface').getBoundingClientRect(),sleeve=$('miniSleeve').getBoundingClientRect();
                return classicCover && panel.top<classicCover.top && Math.abs(sleeve.top-classicCover.top)<1 &&
                    Math.abs(sleeve.width-classicCover.width)<1 && getComputedStyle($('miniSleeve')).opacity==='0' &&
                    getComputedStyle(document.querySelector('.gallery')).opacity==='1';
            })()")=="true";
            if(!heldBeforeContact)contactState=await core.ExecuteScriptAsync("({classic:classicCover?.toJSON(),sleeve:$('miniSleeve').getBoundingClientRect().toJSON(),rim:$('foldSurface').getBoundingClientRect().top,sleeveOpacity:getComputedStyle($('miniSleeve')).opacity,deckOpacity:getComputedStyle(document.querySelector('.gallery')).opacity})");
            lyricsFollowed=original.Visible && Desktop.Bounds(original.Handle).Bottom>lyricStart.Bottom;
        },markCover);
        bool cancelRestored=original.Visible && original.Region==null && Desktop.Bounds(original.Handle)==lyricStart;
        bool movedAfterContact=false,lyricsBehind=false;
        await core.ExecuteScriptAsync(@"(()=>{
            const drawer=$('miniLyrics'), rim=$('foldSurface');
            window.doubleLyrics=false;
            window.foldCheck=new MutationObserver(()=>{
                if(drawer.inert && !drawer.hidden && getComputedStyle(drawer).visibility==='visible'
                    && parseFloat(rim.style.top)+.5<$('miniRail').offsetTop)window.doubleLyrics=true;
            });
            foldCheck.observe(rim,{attributes:true,attributeFilter:['style']});
        })()");
        await PullControl("sizeHandle",175,0,async delegate{
            movedAfterContact=await core.ExecuteScriptAsync("classicCover && $('foldSurface').getBoundingClientRect().top>classicCover.top && Math.abs($('miniSleeve').getBoundingClientRect().top-classicCover.top)>1 && [...document.querySelectorAll('.miniWing')].every(el=>el.style.opacity==='0')")=="true";
            var shelf=ScreenBounds();var pane=Desktop.Bounds(original.Handle);
            var n=silhouette.Split(';')[1].Split(',').Select(int.Parse).ToArray();
            var cover=new Rectangle(shelf.X+n[0]*shelf.Width/10000,shelf.Y+n[1]*shelf.Height/10000,n[2]*shelf.Width/10000,n[3]*shelf.Height/10000);
            cover.Inflate(-8,-8);var overlap=Rectangle.Intersect(cover,pane);
            if(overlap.Width>0 && overlap.Height>0 && original.Region!=null){
                overlap.Offset(-pane.Left,-pane.Top);lyricsBehind=!original.Region.IsVisible(overlap);
            }
        },markCover);
        bool carried=false;
        for(int attempt=0;attempt<25 && !carried;attempt++){
            carried=embeddedLyrics==original && !original.Visible && await core.ExecuteScriptAsync("!$('miniLyrics').hidden && !$('miniLyrics').inert && $('miniSleeve').offsetWidth===66")=="true";
            if(!carried)await Task.Delay(60);
        }
        string carryState=carried?null:json.Serialize(new {miniMode,embedded=embeddedLyrics==original,paneVisible=original.Visible,web=await core.ExecuteScriptAsync("({mini:document.querySelector('main').className,hidden:$('miniLyrics').hidden,y:$('foldSurface').style.top})")});
        carried=await core.ExecuteScriptAsync("foldCheck.disconnect(); !window.doubleLyrics")=="true" && carried;
        await PullControl("sizeHandle",-110);
        bool returned=lyrics==original && original!=null && original.Visible;
        if(lyrics!=null)lyrics.Close();
        File.WriteAllText(Path.Combine(profile,"compact-check.json"),json.Serialize(new {free,folded,clipped,horizontal,pressed,rebounded,locked,opened,restored,clean,resisted,coverHeld,counterforce,reversed,edgeAt60,edgeAt90,heldBeforeContact,contactState,movedAfterContact,lyricsBehind,lyricsFollowed,cancelRestored,carried,carryState,returned}));
        return free && folded && clipped && horizontal && pressed && rebounded && locked && opened && restored && clean && resisted && coverHeld && counterforce && reversed && heldBeforeContact && movedAfterContact && lyricsBehind && lyricsFollowed && cancelRestored && carried && returned;
    }
    async Task VerifyUI()
    {
        await Task.Delay(800);
        var core=view.CoreWebView2;
        string result=await core.ExecuteScriptAsync("window.shelfCheck()");
        await core.ExecuteScriptAsync("if(!playingCard)playingCard=visible[0];stopRoll();cursor=index=visible.findIndex(a=>a.id===playingCard.id);draw();step(4)");
        await Task.Delay(1450);
        await core.ExecuteScriptAsync("step(1)");
        await Task.Delay(1450);
        bool held=await core.ExecuteScriptAsync("visible[index].id!==playingCard.id")=="true";
        await Task.Delay(1300);
        bool rolling=await core.ExecuteScriptAsync("reducedMotion.matches || (!!motion?.following && Math.abs(cursor-Math.round(cursor))>.0001)")=="true";
        await Task.Delay(1400);
        bool returned=await core.ExecuteScriptAsync("!motion && visible[index].id===playingCard.id")=="true";
        string followed=await core.ExecuteScriptAsync("playingCard?.title || null");
        await core.ExecuteScriptAsync("step(6)");
        await Task.Delay(500);
        await core.ExecuteScriptAsync("browsingActive=false;follow()");
        await Task.Delay(180);
        bool interrupted=await core.ExecuteScriptAsync("browsing();!motion?.following")=="true";
        await core.ExecuteScriptAsync("browsingActive=false;follow()");
        await core.ExecuteScriptAsync("const avail=media.available;media.available=false;$('transport').click();media.available=true;$('transport').click();media.available=avail");
        await core.ExecuteScriptAsync("document.getElementById('pin').click()");
        await Task.Delay(180);
        bool onTop=Desktop.IsTopmost(Handle);
        await core.ExecuteScriptAsync("document.getElementById('pin').click()");
        await Task.Delay(180);
        bool unpinned=!Desktop.IsTopmost(Handle);
        var origin=ScreenBounds().Location;var area=Screen.FromPoint(origin).WorkingArea;
        int fixedHeight=Height,classicWidth=visibleFrame.Width,surfaceWidth=view.Width;
        int beforeWidth=resizeEvents;
        await core.ExecuteScriptAsync("document.querySelector('[data-size=wide]').click()");
        await Task.Delay(110);
        bool widening=ScreenBounds().Width>classicWidth && ScreenBounds().Width<area.Width && Height==fixedHeight;
        bool stableSurface=view.Width==surfaceWidth && view.Left<=0 && view.Right>=ClientSize.Width;
        await Task.Delay(450);
        int wideResizeEvents=resizeEvents-beforeWidth;
        bool wide=visibleFrame.Width==area.Width && ScreenBounds().Location.X==area.X && Height==fixedHeight;
        await core.ExecuteScriptAsync("document.querySelector('[data-size=half]').click()");
        await Task.Delay(490);
        bool half=visibleFrame.Width==area.Width/2 && Height==fixedHeight;
        await core.ExecuteScriptAsync("document.querySelector('[data-size=classic]').click()");
        await Task.Delay(490);
        bool classic=visibleFrame.Width==classicWidth && Height==fixedHeight;
        int beforeInterrupt=resizeEvents;
        ChangeWidth("wide",false);
        await Task.Delay(90);
        var firstFrame=ScreenBounds();ChangeWidth("half",false);
        bool retarget=firstFrame==ScreenBounds();
        await Task.Delay(65);
        var secondFrame=ScreenBounds();ChangeWidth("classic",false);
        retarget=retarget && secondFrame==ScreenBounds();
        await Task.Delay(450);
        int interruptedResizeEvents=resizeEvents-beforeInterrupt;
        retarget=retarget && !revealingWidth && visibleFrame.Width==classicWidth && Height==fixedHeight && interruptedResizeEvents<=2;
        File.WriteAllText(Path.Combine(profile,"width-check.json"),json.Serialize(new {wideResizeEvents,interruptedResizeEvents,retarget}));
        var center=new Point(area.Left+(area.Width-visibleFrame.Width)/2,area.Top+(area.Height-Height)/2);
        MoveWithSnap(new Point(center.X+3,center.Y-3),area);
        AnimateWindow(new Rectangle(landing,visibleFrame.Size),0,true);
        bool centered=ScreenBounds().Location==center;
        MoveWithSnap(new Point(center.X,area.Bottom-Height+5),area);
        AnimateWindow(new Rectangle(landing,visibleFrame.Size),0,true);
        bool atEdge=ScreenBounds().Location==new Point(center.X,area.Bottom-Height);
        MoveWithSnap(new Point(center.X,area.Bottom-Height-snapDistance*2),area);
        bool released=ScreenBounds().Location.Y==area.Bottom-Height-snapDistance*2;
        MoveWithSnap(new Point(center.X,area.Top+snapDistance),area);
        int pulledY=ScreenBounds().Location.Y;
        bool softTop=pulledY>area.Top && pulledY<area.Top+snapDistance && landing.Y==area.Top;
        AnimateWindow(new Rectangle(landing,visibleFrame.Size),167,true);
        await Task.Delay(240);
        bool top=ScreenBounds().Location.Y==area.Top;
        PlaceShelf(new Rectangle(origin,visibleFrame.Size));
        bool transport=verifiedToggles==2 && verifiedOpens==0;
        bool reduced=await core.ExecuteScriptAsync("reducedMotion.matches")=="true";
        string clicks=await core.ExecuteScriptAsync("(()=>{const c=posed.find(p=>all.some(a=>a.id===p.card.dataset.id))?.card;if(!c)return false;c.click();c.dispatchEvent(new MouseEvent('dblclick',{bubbles:true}));return true})()");
        await Task.Delay(120);
        bool doubleClick=clicks=="true" && verifiedOpens==1;
        var point=json.Deserialize<int[]>(await core.ExecuteScriptAsync(@"(()=>{
            endPending();finishWheel();stopRoll();cursor=index=Math.floor(visible.length/2);draw();
            const r=stage.getBoundingClientRect(),y=Math.round(r.y+r.height*.48);
            for(let x=Math.round(r.x+r.width/2+5);x<r.right-3;x+=3){
                const card=document.elementFromPoint(x,y)?.closest('.cover');
                if(card && card.dataset.id!==visible[index].id && card.dataset.id!==playingCard?.id){
                    window.testPullId=card.dataset.id;return [x,y];
                }
            }
            return [];
        })()"));
        bool cancelledPull=await VerifyDrag(point,-58,true) && verifiedOpens==1;
        bool isolatedPull=await VerifyDrag(point,58);
        await Task.Delay(750);
        bool pullCentered=await core.ExecuteScriptAsync("visible[wrap(Math.round(cursor),visible.length)].id===testPullId && pendingPlay?.id===testPullId && $('status').classList.contains('pending')")=="true" && verifiedOpens==2;
        Post(new {type="playbackCheck",playing=true,id="unrelated-test-album"});
        await Task.Delay(60);
        bool waiting=await core.ExecuteScriptAsync("!!pendingPlay")=="true";
        string playId=json.Deserialize<string>(await core.ExecuteScriptAsync("testPullId"));
        Post(new {type="playbackCheck",playing=true,id=playId});
        await Task.Delay(60);
        bool confirmed=await core.ExecuteScriptAsync("!pendingPlay && !$('status').classList.contains('pending')")=="true";
        var centerPoint=json.Deserialize<int[]>(await core.ExecuteScriptAsync("(()=>{const r=nodes.get(testPullId).getBoundingClientRect();return [Math.round(r.x+r.width/2),Math.round(r.y+r.height/2)]})()"));
        int beforeOpens=verifiedOpens,beforeToggles=verifiedToggles;
        var beforeMode=sizeMode;
        await core.ExecuteScriptAsync("window.beforePullId=visible[wrap(Math.round(cursor),visible.length)].id");
        const string unchanged="!pendingPlay && visible[wrap(Math.round(cursor),visible.length)].id===beforePullId";
        bool upCenter=await VerifyDrag(centerPoint,-58);
        await Task.Delay(120);
        upCenter=upCenter && lyrics!=null && lyrics.Visible && !miniMode && sizeMode==beforeMode &&
            verifiedOpens==beforeOpens && verifiedToggles==beforeToggles && await core.ExecuteScriptAsync(unchanged)=="true";
        await core.ExecuteScriptAsync("window.testPullId=document.elementFromPoint("+point[0]+","+point[1]+").closest('.cover').dataset.id");
        bool upSide=await VerifyDrag(point,-58);
        await Task.Delay(750);
        upSide=upSide && !miniMode && sizeMode==beforeMode && verifiedOpens==beforeOpens && verifiedToggles==beforeToggles &&
            await core.ExecuteScriptAsync(unchanged+" && testPullId!==beforePullId")=="true";
        bool paneOpened=lyrics!=null && lyrics.Visible;
        if(paneOpened)lyrics.PinButton.PerformClick();
        bool sharedPin=paneOpened && lyrics.IsPinned && Desktop.IsTopmost(Handle);
        await Command("pin");
        bool sharedUnpin=paneOpened && !lyrics.IsPinned && lyrics.Coupled;
        if(lyrics!=null)lyrics.Close();
        bool search=await VerifySearch();
        bool compactShelf=await VerifyCompact(area);
        var checks=new {compactShelf,stableSurface,cancelledPull,upCenter,upSide,search,isolatedPull,pullCentered,waiting,confirmed,doubleClick,paneOpened,sharedPin,sharedUnpin,gallery=json.DeserializeObject(result),monitor=verificationScreen.DeviceName,visiblePositions,positionsOutsideMonitor,held,rolling,returned,interrupted,followed=json.DeserializeObject(followed),onTop,unpinned,centered,atEdge,released,softTop,top,widening,wide,half,classic,transport};
        File.WriteAllText(Path.Combine(profile,"ui-check.json"),json.Serialize(checks));
        using(var fs=File.Create(Path.Combine(profile,"preview.png"))) await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,fs);
        if(!isolatedPull || !pullCentered || !waiting || !confirmed || !doubleClick || !paneOpened || !sharedPin || !sharedUnpin || positionsOutsideMonitor!=0 || visiblePositions==0 || !result.Contains("\"passed\":true") || !unpinned || !held || !rolling || !returned || !interrupted || !onTop || !centered || !atEdge || !released || !softTop || !top || !(widening||reduced) || !wide || !half || !classic || !transport) Environment.ExitCode=2;
        if(!retarget || wideResizeEvents>2 || !compactShelf || !search || !stableSurface || !cancelledPull || !upCenter || !upSide)Environment.ExitCode=2;
        Close();
    }
}

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args)
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo(Edition.Locale);
#if !LOCAL_FILES
        if(args.Contains("--watch-music")) { AppLaunch.WatchMusic(); return; }
#endif
        bool verify=args.Contains("--verify-ui");
        // Explorer can retain the installed shortcut's artwork after unpinning.
        // Give an unpinned player its own runtime identity before creating any HWND.
#if !LOCAL_FILES
        if(!TaskbarBadge.HasShortcut())
            SetCurrentProcessExplicitAppUserModelID("SelfCoverflow.Player."+Edition.Locale+(verify?".Check":""));
#endif
        SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using(var m=new Mutex(true,verify?"Local\\CoverShelfUiCheck"+Edition.Suffix:AppLaunch.WidgetMutex,out first)){
            if(!first)return;
#if !LOCAL_FILES
            if(!verify && Shelf.SavedSource()=="apple" && !args.Contains("--from-music")) try { AppLaunch.OpenMusic(); }
            catch(Exception ex) { Debug.WriteLine(ex); }
#endif
            Application.Run(new Shelf(verify));
        }
    }
}

