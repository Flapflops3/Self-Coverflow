using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

internal sealed partial class Shelf {
    async Task<bool> VerifyPreviewFilter(){
        var work=new Rectangle(-1920,0,1920,1032);
        var slot=new Rectangle(-850,1032,48,48);
        var screenWork=new Rectangle(0,0,2560,1528);
        var iconSlot=new Rectangle(1553,1535,57,57);
        var button=new Rectangle(1911,1528,66,72);
        var pill=new Rectangle(1761,1442,366,72);
        var opening=new Rectangle(1697,1352,324,154);
        var strip=new Rectangle(1867,1506,103,22);
        var movedButton=new Rectangle(1860,1528,66,72);
        if(!OpeningIsland(strip,movedButton,screenWork,pill,390,14) ||
           OpeningIsland(strip,new Rectangle(1794,1528,66,72),screenWork,pill,390,14) ||
           OpeningIsland(strip,movedButton,screenWork,pill,390,300))return false;
        if(!OpeningIsland(opening,button,screenWork,pill,390,16) ||
           OpeningIsland(opening,button,screenWork,pill,120,16) ||
           OpeningIsland(opening,button,screenWork,pill,390,250) ||
           OpeningIsland(new Rectangle(1617,1352,324,154),button,screenWork,pill,390,16))return false;
        if(!AnchoredIsland(new Rectangle(1419,1352,324,154),iconSlot,screenWork) ||
            !AnchoredIsland(new Rectangle(1555,1506,52,22),iconSlot,screenWork) ||
            AnchoredIsland(new Rectangle(0,0,2560,1600),iconSlot,screenWork) ||
            AnchoredIsland(new Rectangle(1485,1352,324,154),iconSlot,screenWork) ||
            !AnchoredIsland(new Rectangle(-985,818,320,205),slot,work))return false;
        if(!PreviewAnchor(new Rectangle(-985,818,320,205),slot,work) ||
           PreviewAnchor(new Rectangle(-1370,818,320,205),slot,work) ||
           PreviewAnchor(new Rectangle(-985,100,320,205),slot,work) ||
           PreviewAnchor(work,slot,work))return false;
        using(var sample=new Form {ShowInTaskbar=false,ShowIcon=false,StartPosition=FormStartPosition.Manual,
                 Bounds=new Rectangle(-30000,-30000,250,100),FormBorderStyle=FormBorderStyle.None}){
            var label=new Label {Text=Text,Dock=DockStyle.Fill};
            sample.Controls.Add(label);
            var window=sample.Handle;
            ShowWindowAsync(window,4);
            await Task.Delay(120);
            string title=Text;
            bool own=await Task.Run(()=>IsShelfPreview(window,title));
            label.Text="Another player";
            bool foreign=await Task.Run(()=>IsShelfPreview(window,title));
            if(!own || foreign)return false;
            label.Text=title;
            sample.Controls.Add(new TextBox());
            return !await Task.Run(()=>IsShelfPreview(window,title));
        }
    }
    async Task<bool> VerifyBottom(){
        var core=view.CoreWebView2;
        bool previewFilter=await VerifyPreviewFilter();
        int layouts=0;
        foreach(double ratio in new[]{1.0,1.25,1.5,1.75,2.0,2.5})
        foreach(int origin in new[]{-2560,0,1920}){
            var area=new Rectangle(origin,-180,1920,1030);
            int size=(int)Math.Round(ratio*44);
            foreach(int left in new[]{area.Left,area.Left+700,area.Right-size}){
                var button=new Rectangle(left,area.Bottom,size,size);
                var icon=TaskbarSlot.Place(button,ratio);
                if(icon.IsEmpty || !button.Contains(icon))return false;
                layouts++;
            }
            if(!TaskbarSlot.Place(Rectangle.Empty,ratio).IsEmpty)return false;
            layouts++;
        }
        await Task.Delay(500);
        await core.ExecuteScriptAsync(@"driveSoundEnabled=false;mode='all';updateList(false);finishWheel();stopRoll();
            $('nativeTaskbar').setAttribute('aria-checked','false');
            const demoAlbum=all.find(a=>a.cover && a.title.startsWith('Imagine')) || all.find(a=>a.cover);
            if(demoAlbum){
                media={title:demoAlbum.title.split(' (')[0],artist:demoAlbum.artist,albumId:demoAlbum.id,available:true,paused:true,canStep:true};
                index=cursor=visible.indexOf(demoAlbum);status();draw();
            }");
        await Task.Delay(180);
        var before=ScreenBounds();bool pin=Desktop.IsTopmost(Handle);
        bool levelChecked=false,pillChecked=false;
        await core.ExecuteScriptAsync("$('toBottom').click()");
        for(int i=0;i<46 && !bottomSettled;i++)await Task.Delay(80);
        bool active=bottomSettled && bottomActive,attached=bottomAttached,hit=false,opened=false,cancelled=false;
        var slot=bottomSlot;
        if(active){
            await Task.Delay(190);
            await core.ExecuteScriptAsync(@"media.playing=true;media.paused=false;
                media.title='A long track title with several featured musicians (Live at the theater)';
                widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type:'media',state:media}}));
                $('bottomCover').dispatchEvent(new PointerEvent('pointerenter'))");
            await Task.Delay(265);
            await core.ExecuteScriptAsync(@"for(const peak of [64,270,510,190,780,390,240,96,320]){
                  widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type:'bottomLevel',peak}}));
                }");
            levelChecked=meterSession!=null && await core.ExecuteScriptAsync(@"(()=>{
                const c=$('coverLevel'),r=c.getBoundingClientRect(),tile=$('bottomCover').getBoundingClientRect();
                return !c.hidden && c.width===120 && c.height===44 && Math.abs(r.left+r.right-tile.left-tile.right)<1 &&
                    r.top>tile.top+tile.height*.6 && r.bottom<=tile.bottom &&
                    c.getContext('2d').getImageData(0,0,120,44).data.some((v,i)=>i%4===3 && v>140);
            })()")=="true";
            int inset=(int)Math.Round(4*scale);
            pillChecked=pillVisible && Region!=null &&
                !Region.IsVisible(bottomPill.Left-Left+inset,bottomPill.Top-Top+inset) &&
                Region.IsVisible(bottomPill.Right-Left-inset,bottomPill.Top-Top+bottomPill.Height/2) &&
                await core.ExecuteScriptAsync(@"(()=>{
                    const style=getComputedStyle($('levelPill'));
                    const p=$('levelPill'),r=p.getBoundingClientRect(),t=p.querySelector('span').getBoundingClientRect();
                    return style.backgroundColor==='rgb(255, 255, 255)' && parseFloat(style.borderRadius)>=r.height/2 &&
                        Math.abs(t.left+t.right-r.left-r.right)<1 && p.querySelector('canvas').getBoundingClientRect().left>=t.right &&
                        p.querySelector('.pillArt').getBoundingClientRect().right<=t.left;
                })()")=="true";
            using(var fs=File.Create(Path.Combine(profile,"bottom-meter.png")))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,fs);
            await core.ExecuteScriptAsync(@"$('bottomCover').dispatchEvent(new PointerEvent('pointerleave'));media.playing=false;media.paused=true;
                widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type:'media',state:media}}));");
            await Task.Delay(100);
            levelChecked &= meterSession==null && await core.ExecuteScriptAsync("$('coverLevel').hidden")=="true";
            hit=Region!=null && Region.IsVisible(slot.Left-Left+slot.Width/2,slot.Top-Top+slot.Height/2) &&
                !Region.IsVisible(slot.Left-Left-4,slot.Top-Top+slot.Height/2);
            await core.ExecuteScriptAsync("const testTile=$('bottomCover');const testRect=testTile.getBoundingClientRect();window.pressCover=()=>[testRect.x+testRect.width/2,testRect.y+testRect.height/2]");
            var point=json.Deserialize<double[]>(await core.ExecuteScriptAsync("pressCover()"));
            for(int cycle=0;cycle<2;cycle++){
                foreach(string action in new[]{"mousePressed","mouseMoved","mouseReleased"}){
                    await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new {
                        type=action,x=point[0],y=point[1]-(action=="mousePressed"?0:86),
                        button="left",buttons=action=="mouseReleased"?0:1,clickCount=1}));
                    if(cycle==0 && action=="mouseMoved")await core.ExecuteScriptAsync("window.dispatchEvent(new Event('blur'))");
                }
                await Task.Delay(450);
                if(cycle==0)cancelled=await core.ExecuteScriptAsync("$('bottomPanel').hidden")== "true";
            }
            opened=await core.ExecuteScriptAsync(@"(()=>{
                const p=$('bottomPanel'),r=p.getBoundingClientRect(),header=p.querySelector('header');
                const title=header.querySelector('strong'),bar=p.querySelector('.bar').getBoundingClientRect();
                return !p.hidden && $('bottomLines').children.length>0 && $('bottomCover').getAttribute('aria-expanded')==='true'
                    && title && title.offsetWidth>title.parentElement.clientWidth && (reducedMotion.matches || title.getAnimations().length>0)
                    && header.getBoundingClientRect().width<=r.width && $('bottomRestore').getBoundingClientRect().right<=r.right
                    && Math.abs(bar.left+bar.right-r.left-r.right)<1;
            })()")=="true";
            await core.ExecuteScriptAsync("$('bottomPin').click()");
            await Task.Delay(160);
            opened &= pinned && await core.ExecuteScriptAsync(@"['pin','bottomPin'].every(id=>$(id).getAttribute('aria-pressed')==='true')")=="true";
            await core.ExecuteScriptAsync("window.dispatchEvent(new Event('blur'))");
            await Task.Delay(310);
            opened &= await core.ExecuteScriptAsync("!$('bottomPanel').hidden")=="true";
            await core.ExecuteScriptAsync("$('bottomPin').click()");
            await Task.Delay(140);
            opened &= !pinned && Desktop.IsTopmost(Handle) && await core.ExecuteScriptAsync("$('bottomPin').getAttribute('aria-pressed')==='false'")=="true";
            using(var fs=File.Create(Path.Combine(profile,"bottom-open.png")))await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,fs);
            await core.ExecuteScriptAsync("$('bottomRestore').click()");
            await Task.Delay(560);
        }
        bool restored=!bottomActive && ScreenBounds()==before && Top==before.Top && Desktop.IsTopmost(Handle)==pin &&
            await core.ExecuteScriptAsync("!window.bottomShelf.active && !document.querySelector('main').inert && !albumHolds.size")=="true";
        string failure=active?null:await core.ExecuteScriptAsync("({button:!!$('bottomMode'),transition:window.compactShelf?.transitioning,state:$('status').textContent})");
        foreach(var mode in new[]{"half","wide"}){
            ChangeWidth(mode,true);
            await Task.Delay(170);
            var origin=ScreenBounds();
            await core.ExecuteScriptAsync("$('toBottom').click()");
            for(int i=0;i<46 && !bottomSettled;i++)await Task.Delay(80);
            restored &= bottomSettled;
            await core.ExecuteScriptAsync("$('bottomCover').dispatchEvent(new PointerEvent('pointerup',{button:2}))");
            await Task.Delay(550);
            restored &= !bottomActive && sizeMode==mode && ScreenBounds()==origin &&
                await core.ExecuteScriptAsync("document.body.dataset.mode==='"+mode+"' && !window.bottomShelf.active")=="true";
        }
        ChangeWidth("classic",true);
        await Task.Delay(120);
        await core.ExecuteScriptAsync("$('miniModeButton').click()");
        await Task.Delay(890);
        bool direct=miniMode && await core.ExecuteScriptAsync("!!document.querySelector('main.mini')")== "true";
        bool roundTrip=false,edges=true;
        var edgeOffsets=new int[2];
        var snapOffsets=new int[2];
        if(direct){
            var area=Screen.FromRectangle(ScreenBounds()).WorkingArea;
            Activate();view.Focus();
            for(int n=0;n<40 && await core.ExecuteScriptAsync("window.compactShelf.transitioning")=="true";n++)await Task.Delay(40);
            await Task.Delay(150);
            foreach(bool right in new[]{false,true}){
                int center=ScreenBounds().Left+ScreenBounds().Width/2;
                int dx=(right?area.Right-40:area.Left+40)-center;
                await PullControl("miniSleeve",0,(int)Math.Round(dx/scale),fixedScreenX:true);
                int[] rail=json.Deserialize<int[]>(await core.ExecuteScriptAsync(@"(()=>{
                    const r=$('miniRail').getBoundingClientRect();
                    return [Math.round(r.left*devicePixelRatio),Math.round(r.right*devicePixelRatio)];
                })()"));
                int delta=right?SurfaceLeft+rail[1]-area.Right:SurfaceLeft+rail[0]-area.Left;
                edgeOffsets[right?1:0]=delta;
                edges &= Math.Abs(delta)<=1 && ScreenBounds().Bottom==area.Bottom;
                var aligned=ScreenBounds();
                await PullControl("miniSleeve",0,right?-9:9,fixedScreenX:true);
                snapOffsets[right?1:0]=ScreenBounds().Left-aligned.Left;
                edges &= aligned==ScreenBounds() && !windowTimer.Enabled;
                await PullControl("sizeHandle",0);
                var classic=ScreenBounds();
                edges &= !miniMode && panelInset==0 && classic.Bottom==area.Bottom &&
                    (right?classic.Right==area.Right:classic.Left==area.Left);
                await core.ExecuteScriptAsync("$('miniModeButton').click()");
                await Task.Delay(560);
                edges &= miniMode && ScreenBounds()==aligned;
            }
            var miniOrigin=ScreenBounds();
            // Press the visible minus while the lyrics drawer is still opening.
            await core.ExecuteScriptAsync(@"window.miniPressTrace=[];
                for(const name of ['pointerdown','pointerup','click'])document.addEventListener(name,e=>{
                    miniPressTrace.push([name,e.target.id,window.compactShelf.transitioning]);
                },{capture:true,once:true});
                window.compactShelf.openLyrics()");
            await PullControl("toBottom",0,onPress:()=>Task.Delay(155));
            for(int i=0;i<48 && !bottomSettled;i++)await Task.Delay(80);
            bool fromMini=bottomSettled;
            await core.ExecuteScriptAsync("$('bottomCover').dispatchEvent(new MouseEvent('contextmenu'))");
            for(int i=0;i<40 && bottomActive;i++)await Task.Delay(40);
            await Task.Delay(160);
            roundTrip=fromMini && !bottomActive && miniMode && ScreenBounds()==miniOrigin && Region!=null && !Region.IsVisible(0,0);
            File.WriteAllText(Path.Combine(profile,"mini-input.json"),json.Serialize(new {
                fromMini,bottomActive,miniMode,roundTrip,start=miniOrigin.ToString(),end=ScreenBounds().ToString(),
                events=json.DeserializeObject(await core.ExecuteScriptAsync("window.miniPressTrace"))
            }));
        }
        int gestureRequests=verifiedToggles+verifiedOpens;
        bool native=false,passThrough=false,pull=false,art=false,activation=false;
        await core.ExecuteScriptAsync("$('nativeTaskbar').setAttribute('aria-checked','true')");
        await PullControl("toBottom",0,onPress:()=>Task.Delay(180));
        for(int i=0;i<48 && !bottomSettled;i++)await Task.Delay(80);
        await Task.Delay(350);
        native=bottomSettled && NativeBottom;
        if(native){
            passThrough=Region!=null && !Region.IsVisible(bottomSlot.Left-Left+bottomSlot.Width/2,bottomSlot.Top-Top+bottomSlot.Height/2);
            art=artIcon!=null || await core.ExecuteScriptAsync("!demoAlbum")=="true";
            var buttonCenter=new Point(bottomSlot.Left+bottomSlot.Width/2,bottomSlot.Top+bottomSlot.Height/2);
            passThrough &= artIcon==null || (badge.Handle!=IntPtr.Zero && bottomSlot.Contains(Desktop.Bounds(badge.Handle))
                && WindowFromPoint(buttonCenter)!=badge.Handle && OverTaskbar(buttonCenter));
            // Exercise the host dwell and release logic without moving the user's mouse.
            hoverCheck.Stop();
            SamplePointer(buttonCenter,MouseButtons.None);
            SamplePointer(buttonCenter,MouseButtons.Left);
            SamplePointer(new Point(buttonCenter.X-50,buttonCenter.Y),MouseButtons.Left);
            await Task.Delay(110);
            passThrough &= sorting && (artIcon==null || badge.Handle!=IntPtr.Zero) && Math.Abs(dragCenter-buttonCenter.X)<=1;
            pinnedShortcut=false;PlaceBadge();
            passThrough &= badge.Handle==IntPtr.Zero && OverTaskbar(buttonCenter) && (artIcon==null || Icon==artIcon);
            await core.ExecuteScriptAsync(@"media.playing=true;media.paused=false;
                widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type:'media',state:media}}));");
            // A pointer resting against the screen edge is on the native
            // taskbar button but outside the smaller artwork rectangle.
            var edge=new Point(buttonCenter.X,taskbarButtonBounds.Bottom-1);
            passThrough &= taskbarButtonBounds.Contains(edge) && !bottomSlot.Contains(edge);
            SamplePointer(edge,MouseButtons.None);
            await Task.Delay(190);
            SamplePointer(edge,MouseButtons.None);
            await Task.Delay(430);
            var pillCenter=new Point(bottomPill.Left+bottomPill.Width/2,bottomPill.Top+bottomPill.Height/2);
            passThrough &= pillVisible && GetAncestor(WindowFromPoint(pillCenter),2)==Handle;
            await core.ExecuteScriptAsync(@"for(const peak of [120,730,350,180,660,430])
                widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type:'bottomLevel',peak,gain:820}}));");
            await Task.Delay(180);
            passThrough &= meterSession!=null && pillVisible &&
                await core.ExecuteScriptAsync("!$('levelPill').hidden && !$('levelPill').hasAttribute('title') && !$('coverLevel').hidden")=="true";
            await core.ExecuteScriptAsync(@"media.playing=false;media.paused=true;
                widgetEvents.dispatchEvent(new MessageEvent('message',{data:{type:'media',state:media}}));");
            SamplePointer(pillCenter,MouseButtons.None);
            var pos=json.Deserialize<double[]>(await core.ExecuteScriptAsync("(()=>{let r=$('levelPill').getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2]})()"));
            if(pillVisible){
                foreach(string action in new[]{"mousePressed","mouseMoved","mouseReleased"}){
                    await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",json.Serialize(new {
                        type=action,x=pos[0],y=pos[1]-(action=="mousePressed"?0:86),
                        button="left",buttons=action=="mouseReleased"?0:1,clickCount=1}));
                }
                await Task.Delay(360);
                pull=await core.ExecuteScriptAsync("!$('bottomPanel').hidden")=="true";
            }
            Post(new {type="bottomActivate",toggle=true});
            await Task.Delay(340);
            activation=await core.ExecuteScriptAsync("$('bottomPanel').hidden")=="true";
            Post(new {type="bottomActivate",toggle=false});
            await Task.Delay(340);
            activation &= await core.ExecuteScriptAsync("!$('bottomPanel').hidden")=="true";
        }
        await core.ExecuteScriptAsync("$('bottomRestore').click()");
        await Task.Delay(520);
        restored &= !bottomActive && miniMode && artIcon==null && !addedMinimize && badge.Handle==IntPtr.Zero;
        await PullControl("sizeHandle",0);
        restored &= !miniMode && Screen.FromRectangle(ScreenBounds()).WorkingArea.Contains(ScreenBounds());
        bool quiet=verifiedToggles==0 && verifiedOpens==0;
        File.WriteAllText(Path.Combine(profile,"bottom-check.json"),json.Serialize(new {previewFilter,layouts,active,attached,slot=slot.ToString(),hit,cancelled,opened,restored,quiet,direct,edges,edgeOffsets,snapOffsets,roundTrip,failure,levelChecked,pillChecked,native,passThrough,pull,art,activation,gestureRequests,verifiedToggles,verifiedOpens}));
        return previewFilter && active && hit && cancelled && opened && restored && quiet && direct && edges && roundTrip && levelChecked && pillChecked &&
            (native ? passThrough && pull && art && activation : !attached);
    }
}
