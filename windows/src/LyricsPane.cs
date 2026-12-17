using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class LyricsPane : Form
{
    readonly Func<Rectangle> shelfBounds;
    readonly Timer poll=new Timer {Interval=90}, slide=new Timer {Interval=15};
    readonly float scale;
    readonly Font heading,verse,small;
    readonly StringFormat format=new StringFormat {Trimming=StringTrimming.Word};
    string[] lines=new string[0];
    float[] offsets=new float[]{0};
    int measuredWidth=-1, first=-1;
    float scroll,target;
    MusicClient.LyricTracker tracker=new MusicClient.LyricTracker();
    MusicClient.Lyrics snapshot,pressedSheet;
    int pressed=-1,seekVersion,seekTarget=-1;
    Point pressPoint;
    DateTime seekUntil;
    bool manualScroll;
    string song="",edge="bottom";
    double alignment=.5;
    Point dragPointer,dragOrigin,free;
    bool moving,fetching,openToggle=true,attached=true,reduce;
    Action<string[],int,string> publish;
    int session,sheetVersion;
    bool external;
    string externalKey="";
    Action<string,int> externalSeek;
    string SheetKey {get{return external?externalKey:session+"-"+sheetVersion;}}
    // The player owns the clock and the seek targets. Never start Apple Music
    // polling in this mode, including when restoring the window from Bottom.
    internal void UseExternal(Action<string,int> seek){
        external=true;externalSeek=seek;
        poll.Stop();poll.Interval=3000; // One-shot follow delay after manual scrolling.
    }
    internal void SetExternal(string title,string[] rows,int first,string key){
        if(!external || IsDisposed)return;
        title=title??"";if(string.IsNullOrWhiteSpace(key))key="";
        bool changed=song!=title || externalKey!=key;
        // Position-only messages must refer to the sheet already on screen.
        if(changed && rows==null)return;
        bool reset=rows!=null && !lines.SequenceEqual(rows);
        if(reset){
            lines=rows.Select(row=>row??"").ToArray();
            measuredWidth=-1;
        }
        if(first<0 || first>=lines.Length)first=-1;
        if(!changed && !reset && this.first==first)return;
        if(changed || reset){
            song=title;externalKey=key;
            pressed=-1;poll.Stop();manualScroll=false;scroll=target=0;
        }
        this.first=first;
        if(publish!=null){publish(lines,first,SheetKey);return;}
        if(!Visible)return;
        FollowExternal(changed || reset);
    }
    void FollowExternal(bool immediate){
        if(!manualScroll && (first>=0 || externalKey.Length>0)){
            MeasureLines();
            if(immediate)scroll=target=first>=0?offsets[first]:0;
            else ScrollTo(first);
        }
        Invalidate();
    }
    void SeekExternal(string key,int index){
        if(IsDisposed || externalSeek==null || externalKey.Length==0 || key!=externalKey || index<0 || index>=lines.Length)return;
        poll.Stop();manualScroll=false;
        if(index==first && Visible)FollowExternal(false);
        externalSeek(key,index);
    }
    internal void StartEmbedded(Action<string[],int,string> deliver,int id){
        slide.Stop();if(Visible)Hide();foldOrigin=null;Region=null;
        publish=deliver;session=id;publish(lines,first,SheetKey);
        if(external){poll.Stop();manualScroll=false;return;}
        poll.Start();var pending=UpdateText();
    }
    internal void StopEmbedded(){
        poll.Stop();slide.Stop();poll.Dispose();slide.Dispose();Dispose();
        if(!fetching && access.opened.Count>0)Task.Run((Action)CloseSource);
    }
    internal async Task SeekEmbedded(string key,int index){
        if(external){SeekExternal(key,index);return;}
        if(key==SheetKey && snapshot!=null && index>=0 && index<lines.Length)await Seek(index,snapshot);
    }
    readonly MusicClient.LyricsAccess access=new MusicClient.LyricsAccess();
    double reveal;
    DateTime revealStart,manualUntil;
    protected override bool ShowWithoutActivation {get{return true;}}
    internal bool Coupled {get{return attached;}}
    internal object FoldPreview(){
        return new {type="foldPreview",lines,first,key=SheetKey};
    }
    internal bool IsPinned {get{return Desktop.IsTopmost(Handle);}}
    internal readonly Button PinButton=new Button();
    internal readonly Button BottomButton=new Button();
    readonly ToolTip pinTip=new ToolTip();
    bool pinSelected;
    void PaintPin(object sender,PaintEventArgs e){
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var state=g.Save();
        g.TranslateTransform(PinButton.Width/2f,PinButton.Height/2f);
        if(pinSelected)using(var bg=new SolidBrush(Color.FromArgb(234,241,255)))
            g.FillEllipse(bg,-PinButton.Width/2f,-PinButton.Height/2f,PinButton.Width-1,PinButton.Height-1);
        g.RotateTransform(35);
        g.ScaleTransform(scale*.75f,scale*.75f);
        var ink=pinSelected?Color.FromArgb(36,92,181):Color.FromArgb(119,119,126);
        using(var pen=new Pen(ink,1.65f)){
            pen.LineJoin=System.Drawing.Drawing2D.LineJoin.Round;
            pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
            var outline=new[]{new PointF(-4,-8.5f),new PointF(4,-8.5f),new PointF(2.7f,-5.5f),new PointF(2.7f,-1.4f),
                new PointF(5.5f,1.9f),new PointF(5.5f,3.1f),new PointF(-5.5f,3.1f),new PointF(-5.5f,1.9f),
                new PointF(-2.7f,-1.4f),new PointF(-2.7f,-5.5f)};
            if(pinSelected)using(var brush=new SolidBrush(ink))g.FillPolygon(brush,outline);
            g.DrawPolygon(pen,outline);g.DrawLine(pen,0,3,0,9);
        }
        g.Restore(state);
    }
    internal LyricsPane(Func<Rectangle> shelf,double dpiScale,bool reduced)
    {
        shelfBounds=shelf;scale=(float)dpiScale;reduce=reduced;
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;
        AutoScaleMode=AutoScaleMode.None;BackColor=Color.White;DoubleBuffered=true;
        Text=Edition.Text("歌词","Lyrics")+" · "+"Self Coverflow";
        heading=new Font("Segoe UI",11,FontStyle.Bold);verse=new Font("Segoe UI",13,FontStyle.Bold);small=new Font("Segoe UI",9);
        var area=Screen.FromRectangle(shelf()).WorkingArea;
        if(area.Bottom-shelf().Bottom<Math.Min(Px(210),shelf().Top-area.Top))edge="top";
        SetBoundsFromShelf();
        PinButton.FlatStyle=FlatStyle.Flat;PinButton.FlatAppearance.BorderSize=0;
        PinButton.BackColor=Color.White;PinButton.Cursor=Cursors.Hand;
        PinButton.FlatAppearance.MouseOverBackColor=Color.FromArgb(242,242,245);
        PinButton.SetBounds(Width-Px(65),Px(6),Px(28),Px(28));
        PinButton.Anchor=AnchorStyles.Right|AnchorStyles.Top;
        PinButton.Paint+=PaintPin;Controls.Add(PinButton);
#if !LOCAL_FILES
        BottomButton.FlatStyle=FlatStyle.Flat;BottomButton.FlatAppearance.BorderSize=0;
        BottomButton.BackColor=Color.White;BottomButton.Cursor=Cursors.Hand;
        BottomButton.FlatAppearance.MouseOverBackColor=Color.White;
        BottomButton.FlatAppearance.MouseDownBackColor=Color.White;
        BottomButton.SetBounds(Width-Px(94),Px(7),Px(26),Px(26));
        BottomButton.Anchor=AnchorStyles.Right|AnchorStyles.Top;
        BottomButton.AccessibleName=Edition.Text("缩至任务栏","Minimize to Bottom");
        pinTip.SetToolTip(BottomButton,BottomButton.AccessibleName);
        BottomButton.Paint+=delegate(object sender,PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            bool hover=BottomButton.ClientRectangle.Contains(BottomButton.PointToClient(Cursor.Position));
            float w=BottomButton.Width-1,d=Px(6),mid=w/2;
            using(var path=new System.Drawing.Drawing2D.GraphicsPath())
            using(var bg=new SolidBrush(hover?Color.FromArgb(233,233,238):Color.FromArgb(241,241,243)))
            using(var pen=new Pen(Color.FromArgb(72,72,78),Px(2))){
                path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);
                path.AddArc(w-d,w-d,d,d,0,90);path.AddArc(0,w-d,d,d,90,90);
                path.CloseFigure();g.FillPath(bg,path);
                g.DrawLine(pen,mid-Px(6),mid,mid+Px(6),mid);
            }
        };
        Controls.Add(BottomButton);
#endif
        poll.Tick+=async delegate{
            if(external){poll.Stop();manualScroll=false;FollowExternal(false);}
            else await UpdateText();
        };
        slide.Tick+=delegate{
            reveal=reduce?1:1-Math.Pow(1-Math.Min(1,(DateTime.UtcNow-revealStart).TotalMilliseconds/230),3);
            if(attached)SetBoundsFromShelf();
            scroll+=(target-scroll)*.52f;
            if(Math.Abs(target-scroll)<.65f){scroll=target;if(reveal>=1)slide.Stop();}
            Invalidate();
        };
        FormClosed+=delegate{
            poll.Dispose();slide.Dispose();
            if(!fetching && access.opened.Count>0)Task.Run((Action)CloseSource);
        };
    }
    int Px(int value){return (int)Math.Round(value*scale);}
    internal void Start(bool pinned,Form shelfOwner){
        bool restoring=publish!=null;
        publish=null;if(!external)measuredWidth=-1;PositionFoldHeader(0);
        revealStart=DateTime.UtcNow.AddMilliseconds(restoring?-230:0);reveal=reduce||restoring?1:.02;SetBoundsFromShelf();
        Show();SetMode(pinned,shelfOwner);ShowRequested();slide.Start();
        if(external){FollowExternal(true);return;}
        poll.Start();var pending=UpdateText();
    }
    internal void ShowRequested(){
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        if(!Visible)Show();
        if(!attached && !Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(Desktop.Bounds(Handle))))attached=true;
        SetBoundsFromShelf();
        Desktop.Raise(Handle);
        openToggle=true;
    }
    internal void SetSong(string title){if(!external && song!=title){song=title;seekVersion++;sheetVersion++;seekTarget=-1;snapshot=pressedSheet=null;tracker=new MusicClient.LyricTracker();lines=new string[0];first=-1;target=scroll=0;measuredWidth=-1;if(publish!=null)publish(lines,first,SheetKey);else Invalidate();}}
    internal void SetMode(bool pinned,Form shelfOwner){
        Owner=shelfOwner;
        Desktop.SetPinned(Handle,pinned);
        pinSelected=pinned;
        PinButton.AccessibleName=pinned?Edition.Text("取消置顶","Unpin window"):Edition.Text("置顶","Pin on top");
        pinTip.SetToolTip(PinButton,PinButton.AccessibleName);PinButton.Invalidate();
        if(attached)SetBoundsFromShelf();
    }
    Rectangle At(string side,Rectangle shelf)
    {
        var area=Screen.FromRectangle(shelf).WorkingArea;
        int w=Math.Min(Px(360),area.Width),h=Math.Min(Px(248),area.Height);
        int x=shelf.Left+(int)Math.Round((shelf.Width-w)*alignment),y=shelf.Top+(int)Math.Round((shelf.Height-h)*alignment);
        int gap=Px(3);
        if(side=="top")y=shelf.Top-h-gap;
        if(side=="bottom")y=shelf.Bottom+gap;
        if(side=="left")x=shelf.Left-w-gap;
        if(side=="right")x=shelf.Right+gap;
        return new Rectangle(x,y,w,h);
    }
    Rectangle? foldOrigin;
    int headerLift;
    void PositionFoldHeader(double t){
        headerLift=(int)Math.Round(Px(40)*t);
        PinButton.Location=new Point(Width-Px(65)+(int)Math.Round(Px(28)*t),Px(6)+(int)Math.Round(Px(2)*t));
        if(BottomButton.Parent!=null)BottomButton.Top=Px(7)-headerLift;
    }
    internal void FollowFold(Rectangle shelf,int top,int panelWidth,Region shelfOutline){
        if(top<=0){
            Region=null;
            if(foldOrigin.HasValue){
                Desktop.Place(Handle,foldOrigin.Value);foldOrigin=null;SetBoundsFromShelf();
                PositionFoldHeader(0);Invalidate();
            }
            return;
        }
        if(!Visible)return;
        if(!foldOrigin.HasValue)foldOrigin=Desktop.Bounds(Handle);
        var origin=foldOrigin.Value;
        // Match the actual Mini rail and its 8 px top inset at the handoff.
        double t=Math.Min(1,(double)top/Math.Max(1,shelf.Height-Px(101)));
        t=t*t*(3-2*t);
        int width=(int)Math.Round(origin.Width+(Math.Min(Px(344),shelf.Width-Px(14))-origin.Width)*t);
        int height=(int)Math.Round(origin.Height+(shelf.Height-Px(109)-origin.Height)*t);
        int x=(int)Math.Round(origin.X+(shelf.X+(shelf.Width-width)/2-origin.X)*t);
        int bottom=origin.Bottom+top+(int)Math.Round((shelf.Top-origin.Bottom)*t);
        var next=new Rectangle(x,bottom-height,width,height);
        if(shelfOutline!=null){
            // This owned window normally sits above the shelf. Only draw the part
            // that would be visible behind its current silhouette during a fold.
            var exposed=new Region(new Rectangle(Point.Empty,next.Size));
            using(var front=shelfOutline.Clone()){
                front.Translate(shelf.Left-next.Left,shelf.Top-next.Top);
                exposed.Exclude(front);
            }
            Region=exposed;
        }
        Desktop.Place(Handle,next);
        PositionFoldHeader(t);Invalidate();
    }
    internal void SetBoundsFromShelf(){
        if(!attached || moving || foldOrigin.HasValue)return;
        var shelf=shelfBounds();var area=Screen.FromRectangle(shelf).WorkingArea;
        var rect=At(edge,shelf);
        if(!area.Contains(rect)){
            foreach(var candidate in new[]{"bottom","top","right","left"}){
                var fit=At(candidate,shelf);
                if(area.Contains(fit)){edge=candidate;rect=fit;break;}
            }
        }
        rect.X=Math.Max(area.Left,Math.Min(rect.X,area.Right-rect.Width));
        rect.Y=Math.Max(area.Top,Math.Min(rect.Y,area.Bottom-rect.Height));
        int h=Math.Max(1,(int)(rect.Height*reveal));
        if(edge=="top")rect.Y+=rect.Height-h;
        rect.Height=h;
        if(IsHandleCreated)Desktop.Place(Handle,rect);else Bounds=rect;
    }
    void CloseSource(){if(external)return;try{access.Close();}catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}}
    async Task UpdateText(){
        if(external || fetching || IsDisposed)return;
        fetching=true;var source=tracker;int revision=seekVersion;string before=song;bool firstRead=openToggle;openToggle=false;
        try{
            var data=await Task.Run(()=>MusicClient.ReadLyrics(source,firstRead,access));
            if(IsDisposed || before!=song || revision!=seekVersion)return;
            snapshot=data;
            bool newLines=!lines.SequenceEqual(data.Lines);
            if(newLines){lines=data.Lines;measuredWidth=-1;}
            if(seekTarget>=0){
                if(data.First==seekTarget || DateTime.UtcNow>=seekUntil)seekTarget=-1;
                else return;
            }
            if(publish!=null){
                if(newLines || first!=data.First || firstRead){
                    if(newLines)sheetVersion++;
                    first=data.First;publish(lines,first,SheetKey);
                }
                return;
            }
            bool resumeFollow=manualScroll && DateTime.UtcNow>=manualUntil;
            if(resumeFollow)manualScroll=false;
            if(newLines || first!=data.First || measuredWidth<0 || resumeFollow){
                MeasureLines();first=data.First;
                if(!manualScroll)ScrollTo(first);
                Invalidate();
            }
        }catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
        finally{fetching=false;if(IsDisposed && access.opened.Count>0)System.Threading.ThreadPool.QueueUserWorkItem(delegate{CloseSource();});}
    }
    void MeasureLines(){
        if(measuredWidth==Width)return;
        float anchor=first>=0 && first<offsets.Length?offsets[first]:0;
        using(var g=CreateGraphics()){
            offsets=new float[lines.Length+1];
            for(int i=0;i<lines.Length;i++)offsets[i+1]=offsets[i]+g.MeasureString(lines[i],verse,Math.Max(10,Width-Px(40)),format).Height+Px(9);
        }
        measuredWidth=Width;
        if(foldOrigin.HasValue && first>=0 && first<lines.Length){
            float delta=offsets[first]-anchor;
            scroll+=delta;target+=delta;
        }
    }
    void ScrollTo(int i){
        target=i>=0 && i<lines.Length?offsets[i]:0;
        if(reduce)scroll=target;else slide.Start();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);var g=e.Graphics;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if(heading==null)return;
        string title=Edition.Text("歌词","Lyrics");
        g.DrawString(title,heading,Brushes.Black,Px(17),Px(8)-headerLift);
        float sx=Px(19)+g.MeasureString(title,heading).Width;
        int end=BottomButton.Parent==null?PinButton.Left:BottomButton.Left;
        TextRenderer.DrawText(g,song,small,new Rectangle((int)sx,Px(8)-headerLift,Math.Max(2,end-(int)sx-Px(6)),Px(23)),Color.DimGray,TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        g.DrawString("×",heading,Brushes.DimGray,Width-Px(29),Px(8)-headerLift);
        g.DrawRectangle(Pens.Gainsboro,0,0,Math.Max(0,Width-1),Math.Max(0,Height-1));
        int clip=Px(40)-(int)Math.Round(.6*headerLift);
        g.SetClip(new Rectangle(1,clip,Math.Max(1,Width-2),Math.Max(1,Height-clip-1)));
        if(lines.Length==0){g.DrawString(Edition.Text("当前歌曲暂无可用歌词","No lyrics available for this song"),small,Brushes.Gray,Px(18),clip+Px(10));return;}
        MeasureLines();
        for(int i=0;i<lines.Length;i++){
            float y=clip+Px(2)+(offsets[i]-scroll)*(1f-.055f*headerLift/Px(40));
            if(y>Height)break;
            if(y+offsets[i+1]-offsets[i]<clip)continue;
            g.DrawString(lines[i],verse,i==first?Brushes.Black:Brushes.DimGray,new RectangleF(Px(18),y,Math.Max(1,Width-Px(40)),offsets[i+1]-offsets[i]),format);
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);manualScroll=true;manualUntil=DateTime.UtcNow.AddSeconds(3);
        if(external){MeasureLines();poll.Stop();poll.Start();}
        target=Math.Max(0,Math.Min(offsets[offsets.Length-1]-Px(40),target-e.Delta*scale*.7f));slide.Start();
    }
    int HitLine(Point point){
        if(point.Y<Px(40))return -1;
        if(external ? externalKey.Length==0 || externalSeek==null : snapshot==null || snapshot.Buttons==null)return -1;
        MeasureLines();
        float offset=point.Y-Px(42)+scroll;
        int hit=Array.BinarySearch(offsets,offset);
        if(hit<0)hit=~hit-1;
        return hit>=0 && hit<lines.Length?hit:-1;
    }
    async Task Seek(int index,MusicClient.Lyrics sheet){
        int revision=++seekVersion;manualScroll=false;seekTarget=first=index;
        seekUntil=DateTime.UtcNow.AddMilliseconds(1500);
        if(publish!=null)publish(lines,index,SheetKey);else{ScrollTo(index);Invalidate();}
        bool ok=false;
        try{ok=await Task.Run(()=>MusicClient.SeekLine(sheet,index));}
        catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
        if(IsDisposed || revision!=seekVersion)return;
        if(!ok){seekTarget=-1;first=-1;}
        await UpdateText();
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
        if(e.Y>Px(36)){pressed=HitLine(e.Location);pressedSheet=snapshot;pressPoint=e.Location;return;}
        if(e.X>=Width-Px(36)){Close();return;}
        moving=true;reveal=1;dragPointer=Cursor.Position;dragOrigin=Desktop.Bounds(Handle).Location;Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);if(!moving){Cursor=HitLine(e.Location)>=0?Cursors.Hand:Cursors.Default;return;}
        var c=Cursor.Position;free=new Point(dragOrigin.X+c.X-dragPointer.X,dragOrigin.Y+c.Y-dragPointer.Y);
        var shelf=shelfBounds();var area=Screen.FromRectangle(shelf).WorkingArea;
        var rect=new Rectangle(free,Size);double best=Px(52);attached=false;
        foreach(var side in new[]{"top","bottom","left","right"}){
            var aim=At(side,shelf);bool horizontal=side=="top" || side=="bottom";
            int span=horizontal?shelf.Width-aim.Width:shelf.Height-aim.Height;
            double ratio=span<=0?.5:Math.Max(0,Math.Min(1,(horizontal?free.X-shelf.X:free.Y-shelf.Y)/(double)span));
            if(horizontal)aim.X=shelf.X+(int)Math.Round(span*ratio);
            else aim.Y=shelf.Y+(int)Math.Round(span*ratio);
            if(!area.Contains(aim))continue;
            double distance=Math.Sqrt(Math.Pow(aim.X-free.X,2)+Math.Pow(aim.Y-free.Y,2));
            if(distance<best){edge=side;alignment=ratio;best=distance;attached=true;}
        }
        if(attached){var aim=At(edge,shelf);double pull=.85*Math.Pow(1-best/Px(52),2);rect.Offset((int)((aim.X-rect.X)*pull),(int)((aim.Y-rect.Y)*pull));}
        Desktop.Place(Handle,rect);
    }
    protected override async void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        int line=pressed;var sheet=pressedSheet;pressed=-1;pressedSheet=null;
        if(e.Button==MouseButtons.Left && line>=0 && Math.Abs(e.X-pressPoint.X)<Px(6) && Math.Abs(e.Y-pressPoint.Y)<Px(6)){
            if(external){if(line==HitLine(e.Location))SeekExternal(externalKey,line);return;}
            if(sheet!=null){await Seek(line,sheet);return;}
        }
        moving=false;Capture=false;if(attached)SetBoundsFromShelf();
    }
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture && moving){moving=false;SetBoundsFromShelf();}}
    protected override void Dispose(bool disposing){if(disposing){pinTip.Dispose();if(heading!=null)heading.Dispose();if(verse!=null)verse.Dispose();if(small!=null)small.Dispose();if(format!=null)format.Dispose();}base.Dispose(disposing);}
}
