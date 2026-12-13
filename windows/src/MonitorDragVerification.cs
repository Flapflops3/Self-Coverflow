using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed partial class Shelf
{
    async Task<bool> VerifyMonitorDrag(){
        var primary=Screen.PrimaryScreen.WorkingArea;
        var results=new Dictionary<string,bool>();
        foreach(var screen in Screen.AllScreens){
            if(screen.Primary)continue;
            foreach(bool reverse in new[]{false,true}){
                var from=reverse?screen.WorkingArea:primary;
                var to=reverse?primary:screen.WorkingArea;
                var direction=screen.DeviceName+(reverse?" to primary":" from primary");
                foreach(var mode in new[]{"classic","half","wide"}){
                    sizeMode=mode;
                    int w=ModeWidth(from);
                    var start=new Rectangle(from.Left+(from.Width-w)/2,from.Top+50,w,Height);
                    PlaceShelf(start);
                    var grab=new Point(start.Left+w/2,start.Top+15);
                    BeginWindowDrag(grab);
                    int dx=Math.Sign(to.Left-from.Left)*90;
                    if(dx!=0){
                        MoveDragCursor(new Point(grab.X+dx,grab.Y));
                        results[direction+" "+mode+" follows drag"]=ScreenBounds().Left==start.Left+dx;
                        results[direction+" "+mode+" fully drawn"]=Desktop.Bounds(Handle).Contains(ScreenBounds());
                    }
                    MoveDragCursor(new Point(to.Left+to.Width/2,to.Top+65));
                    await Command("dragEnd:instant");
                    results[direction+" "+mode+" landed"]=to.Contains(ScreenBounds()) &&
                        ScreenBounds().Width==ModeWidth(to) && Desktop.Bounds(Handle).Contains(ScreenBounds());
                }
                if(from.Left==to.Left)continue;
                sizeMode="classic";
                int width=ModeWidth(from);
                var initial=new Rectangle(from.Left+(from.Width-width)/2,from.Bottom-Height,width,Height);
                PlaceShelf(initial);
                await Command("miniMode:on");await Command("miniDrag:start");
                int delta=(to.Left+(to.Width-width)/2)-initial.Left;
                await Command("miniDrag:"+Math.Round(10000.0*delta/width));
                await Command("miniDrag:end");
                results[direction+" mini bottom"]=to.Contains(ScreenBounds()) && ScreenBounds().Bottom==to.Bottom && miniMode;
                await Command("miniMode:off");
            }
        }
        File.WriteAllText(Path.Combine(profile,"monitor-drag-check.json"),json.Serialize(results));
        return results.Count>0 && !results.ContainsValue(false);
    }
}
