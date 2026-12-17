using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NativeUI;
using Element=NativeUI.IUIAutomationElement;
using Property=NativeUI.UIA_PropertyIds;
using PatternId=NativeUI.UIA_PatternIds;

internal static partial class MusicClient
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr previous,string cls,string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out int pid);
    [ThreadStatic] static IUIAutomation2 client;
    static IUIAutomation2 Client {
        get{
            if(client==null){client=(IUIAutomation2)new CUIAutomation8();client.AutoSetFocus=0;}
            return client;
        }
    }
    const TreeScope Descendants=TreeScope.TreeScope_Descendants;
    static Element MainWindow()
    {
        IntPtr window=IntPtr.Zero;
        while((window=FindWindowEx(IntPtr.Zero,window,"WinUIDesktopWin32WindowClass","Apple Music"))!=IntPtr.Zero){
            int pid;GetWindowThreadProcessId(window,out pid);
            using(var process=Process.GetProcessById(pid))
                if(process.ProcessName=="AppleMusic")return Client.ElementFromHandle(window);
        }
        return null;
    }
    static Element Find(Element root,int property,object value)
    {
        return root==null?null:root.FindFirst(Descendants,Client.CreatePropertyCondition(property,value));
    }
    static Element Id(Element root,string id){return Find(root,Property.UIA_AutomationIdPropertyId,id);}
    static T Pattern<T>(Element element,int key) where T:class
    {
        return element==null?null:element.GetCurrentPattern(key) as T;
    }
    static bool Invoke(Element element)
    {
        var action=Pattern<IUIAutomationInvokePattern>(element,PatternId.UIA_InvokePatternId);
        if(action==null || element.CurrentIsEnabled==0)return false;
        action.Invoke();return true;
    }
    static bool Matches(string label,Album album,bool uniqueTitle)
    {
        if(String.IsNullOrEmpty(label))return false;
        if(string.Equals(label,album.title+" "+album.artist,StringComparison.OrdinalIgnoreCase))return true;
        return uniqueTitle && label.StartsWith(album.title+" ",StringComparison.OrdinalIgnoreCase);
    }
    static readonly Dictionary<string,double> albumPages=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
    static Element AlbumButton(Element root,Album album,bool uniqueTitle){
        var header=Id(root,"ContainerDetailHeaderLockupRegularContent") ?? Id(root,"SingleItemSectionContent");
        if(header==null || Find(header,Property.UIA_NamePropertyId,album.title)==null)return null;
        if(!uniqueTitle && Find(header,Property.UIA_NamePropertyId,album.artist)==null)return null;
        return Id(header,"PlayButtonElement") ?? Id(root,"PlayButtonElement");
    }
    static Element OpenAlbum(Element root,Album album,bool uniqueTitle,Func<bool> cancelled)
    {
        if(root==null || cancelled())return null;
        var current=AlbumButton(root,album,uniqueTitle);
        if(current!=null && !cancelled())return current;
        return OpenFromLibrary(root,album,uniqueTitle,cancelled);
    }
    static Element OpenFromLibrary(Element root,Album album,bool uniqueTitle,Func<bool> cancelled,
        Func<Element,string,bool> removalMatch=null,Func<Element> removalHeader=null)
    {
        var nav=Id(root,"Sidebar_Library_Albums");
        if(nav==null){
            var header=Pattern<IUIAutomationExpandCollapsePattern>(Id(root,"Sidebar_Header_Library"),PatternId.UIA_ExpandCollapsePatternId);
            if(header!=null && header.CurrentExpandCollapseState==ExpandCollapseState.ExpandCollapseState_Collapsed)header.Expand();
            nav=Id(root,"Sidebar_Library_Albums");
        }
        var select=Pattern<IUIAutomationSelectionItemPattern>(nav,PatternId.UIA_SelectionItemPatternId);
        if(select==null || cancelled())return null;
        // Apple Music keeps Albums selected while showing a library album's detail page.
        // Selecting it again leaves that page open. Back restores the album grid.
        if(select.CurrentIsSelected!=0 && (Id(root,"ContainerDetailHeaderLockupRegularContent")!=null ||
            (removalMatch!=null && Id(root,"SingleItemSectionContent")!=null))){
            if(!Invoke(Id(root,"NavigationViewBackButton")))return null;
        }else select.Select();
        Element grid=null;
        var cards=Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"GridViewItem");
        var libraryGrid=Client.CreateAndCondition(Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"GridView"),
            Client.CreatePropertyCondition(Property.UIA_AutomationIdPropertyId,""));
        for(int i=0;i<24 && !cancelled() && grid==null;i++){
            grid=root.FindFirst(Descendants,libraryGrid);
            // A store page may still be unloading after Albums was selected.
            if(removalMatch!=null && grid!=null && (select.CurrentIsSelected==0 ||
               grid.FindFirst(TreeScope.TreeScope_Children,cards)==null))grid=null;
            if(grid==null)Thread.Sleep(75);
        }
        if(grid==null || cancelled())return null;
        var scroll=Pattern<IUIAutomationScrollPattern>(grid,PatternId.UIA_ScrollPatternId);
        double page=scroll==null?100:Math.Max(.5,Math.Min(100,scroll.CurrentVerticalViewSize));
        var cache=Client.CreateCacheRequest();cache.AddProperty(Property.UIA_NamePropertyId);
        double remembered;
        bool tryRemembered=albumPages.TryGetValue(album.title+" "+album.artist,out remembered);
        for(double pageAt=-1;!cancelled();){
            if(pageAt>=0 && scroll!=null && scroll.CurrentVerticallyScrollable!=0){
                scroll.SetScrollPercent(-1,pageAt);Thread.Sleep(65);
            }
            var items=grid.FindAllBuildCache(TreeScope.TreeScope_Children,cards,cache);
            double actual=scroll==null?0:Math.Max(0,scroll.CurrentVerticalScrollPercent);
            for(int n=0;n<items.Length;n++){
                var item=items.GetElement(n);
                string label=item.CachedName;
                if(!string.IsNullOrEmpty(label))albumPages[label]=actual;
                if(removalMatch!=null){
                    if(!removalMatch(item,label))continue;
                }else{
                    if(!Matches(label,album,uniqueTitle))continue;
                    var title=Id(item,"TitleTextBlock");
                    if(title==null || !string.Equals(title.CurrentName,album.title,StringComparison.OrdinalIgnoreCase))continue;
                }
                if(cancelled() || !Invoke(item))return null;
                for(int i=0;i<28 && !cancelled();i++){
                    var result=removalHeader!=null?removalHeader():AlbumButton(root,album,uniqueTitle);
                    if(result!=null && !cancelled())return result;
                    Thread.Sleep(90);
                }
                return null;
            }
            if(scroll==null || scroll.CurrentVerticallyScrollable==0)break;
            if(pageAt<0 && tryRemembered){pageAt=remembered;continue;}
            if(tryRemembered){tryRemembered=false;pageAt=0;continue;}
            if(pageAt>=100)break;
            pageAt=pageAt<0?0:Math.Min(100,pageAt+page);
        }
        return null;
    }

#if !LOCAL_FILES
    static Element FavoriteHeader(Element root,Album album)
    {
        var match=Client.CreateOrCondition(Client.CreatePropertyCondition(Property.UIA_AutomationIdPropertyId,"ContainerDetailHeaderLockupRegularContent"),
                                           Client.CreatePropertyCondition(Property.UIA_AutomationIdPropertyId,"SingleItemSectionContent"));
        return MatchedHeader(root.FindFirst(Descendants,match),album);
    }
    static Element MatchedHeader(Element header,Album album){
        if(header==null||String.IsNullOrWhiteSpace(album.artist)||String.IsNullOrWhiteSpace(album.title))return null;
        var rows=header.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"TextBlock"));
        // Some detail headers start with a category label. Only match an
        // adjacent title/artist pair near the start, never arbitrary descendants.
        var key=MusicCatalog.ApplePair(album.title,album.artist);
        string prior=null;
        for(int i=0;i<Math.Min(4,rows.Length);i++){
            var label=rows.GetElement(i).CurrentName;
            if(String.IsNullOrWhiteSpace(label))continue;
            if(prior!=null && MusicCatalog.ApplePair(prior,label)==key)return header;
            prior=label;
        }
        return null;
    }
    static bool RemovalTileMatches(Album album,string label,string title,string artist){
        if(String.IsNullOrWhiteSpace(title))return false;
        // Some older grids only expose the artist in the complete tile label.
        if(String.IsNullOrWhiteSpace(artist))
            return Matches(label,album,false) && String.Equals(title,album.title,StringComparison.OrdinalIgnoreCase);
        return MusicCatalog.ApplePair(title,artist)==MusicCatalog.ApplePair(album.title,album.artist);
    }
    static Element OpenRemovalHeader(Element root,Album album,Func<bool> cancelled){
        // Avoid a UIA round-trip per tile. The label is only a shortlist.
        // Both the tile and the opened header must independently match.
        var titleKey=MusicCatalog.ApplePair(album.title,"").TrimEnd('\n');
        return OpenFromLibrary(root,album,false,cancelled,(item,label)=>{
            if(!String.IsNullOrWhiteSpace(label) && !MusicCatalog.ApplePair(label,"").Contains(titleKey))return false;
            var title=Id(item,"TitleTextBlock");
            if(title==null)return false;
            var artist=Id(item,"SubtitleTextBlock");
            return RemovalTileMatches(album,label,title.CurrentName,artist==null?null:artist.CurrentName);
        },()=>FavoriteHeader(root,album));
    }
    internal enum LibraryAction { Failed, Requested, NeedsConfirmation, PendingDialog, RemovalSubmitted }
    // Exact action labels from AMP.Services.pri and AMP.UI.Views.pri (Apple
    // Music for Windows 1.1792). Never infer an action from a generic toggle.
    static readonly string[] addLabels={"Add to Library","添加到资料库","加入資料庫","加至資料庫"};
    static readonly string[] removeLabels={"Delete from Library","从资料库删除","從資料庫中刪除","從資料庫刪除"};
    static readonly string[] albumLabels={"Pin Album","Unpin Album","置顶专辑","取消置顶专辑","釘選專輯","取消釘選專輯"};
    static bool LibraryLabel(string name,bool add){
        return (add?addLabels:removeLabels).Contains((name??"").Trim(),StringComparer.OrdinalIgnoreCase);
    }
    static bool CanChangeLibrary(Album album,bool unique,bool add,bool local){
        if(!unique || album==null || string.IsNullOrWhiteSpace(album.title) || string.IsNullOrWhiteSpace(album.artist))return false;
        if(add)return !local;
        return local && (album.firstSong>0 || album.storeAlbum>0 || !string.IsNullOrWhiteSpace(album.cloudId));
    }
    static int LibraryMenuIndex(string[] labels,string title,bool add){
        int index=-1;
        bool pin=false,play=false;
        for(int i=0;i<labels.Length;i++){
            string name=(labels[i]??"").Trim();
            if(albumLabels.Contains(name,StringComparer.OrdinalIgnoreCase))pin=true;
            if(name=="Play “"+title+"”" || name=="播放“"+title+"”" || name=="播放「"+title+"」")play=true;
            if(LibraryLabel(name,!add))return -1;
            if(!LibraryLabel(name,add))continue;
            if(index!=-1)return -1;
            index=i;
        }
        // The same delete label occurs on tracks, playlists and videos.
        // Require an album-specific menu, even if the correct page is behind it.
        return pin && play?index:-1;
    }
    // Some builds expose the confirmation as a Popup containing an
    // AskUserExplanation text block. A search SuggestionsPopup is not a
    // confirmation. Existing prompts are never authorized by a new hold.
    static IUIAutomationCondition LibraryDialogCondition(){
        return Client.CreateOrCondition(
            Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"ContentDialog"),
            Client.CreatePropertyCondition(Property.UIA_AutomationIdPropertyId,"AskUserExplanation"));
    }
    static bool LibraryDialog(Element root){
        return root.CurrentIsEnabled==0 || root.FindFirst(Descendants,LibraryDialogCondition())!=null;
    }
    static LibraryAction RequestLibraryAction(Element root,Element item,Album album,bool add,Func<bool> cancelled){
        if(cancelled() || LibraryDialog(root))return LibraryAction.Failed;
        var header=FavoriteHeader(root,album);
        if(header==null)return LibraryAction.Failed;
        var headerId=add?null:header.GetRuntimeId();
        var invoke=Pattern<IUIAutomationInvokePattern>(item,PatternId.UIA_InvokePatternId);
        if(invoke==null || item.CurrentIsEnabled==0 || !LibraryLabel(item.CurrentName,add) ||
           LibraryDialog(root) || cancelled())return LibraryAction.Failed;
        var wait=Stopwatch.StartNew();
        invoke.Invoke();
        // Keep the transport lock through the native step. An add, a stale
        // operation, or a late popup can never inherit removal permission.
        do{
            Thread.Sleep(95);
            if(LibraryDialog(root)){
                if(add || cancelled() || wait.ElapsedMilliseconds>=2500)return LibraryAction.NeedsConfirmation;
                return FinishRemoval(root,headerId,album,wait,cancelled);
            }
        }while(!cancelled() && wait.ElapsedMilliseconds<(add?280:2500));
        return LibraryAction.Requested;
    }
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int command);
    internal static LibraryAction ChangeLibraryAlbum(Album album,bool unique,bool add,bool local,Func<bool> cancelled){
        if(!CanChangeLibrary(album,unique,add,local) || cancelled())return LibraryAction.Failed;
        var root=MainWindow();
        if(root==null)return LibraryAction.Failed;
        if(root.CurrentIsEnabled==0)return LibraryAction.PendingDialog;
        var state=new AppleControls(root);
        if(state["AskUserExplanation"]!=null || state["ContentDialog"]!=null)return LibraryAction.PendingDialog;
        if(state.Blocked || cancelled())return LibraryAction.Failed;
        // The minimized app may expose an empty library grid, and invoking
        // More on a minimized header does not produce a flyout. Restore first,
        // without activation, only after an explicit removal was approved.
        var hwnd=root.CurrentNativeWindowHandle;
        bool restored=false;
        var outcome=LibraryAction.Failed;
        try{
            if(!add && IsIconic(hwnd)){
                const int ShowNoActivate=4;
                if(!ShowWindowAsync(hwnd,ShowNoActivate))return LibraryAction.Failed;
                restored=true;
                for(int i=0;i<25 && IsIconic(hwnd) && !cancelled();i++)Thread.Sleep(45);
                if(IsIconic(hwnd) || cancelled())return LibraryAction.Failed;
                Thread.Sleep(180);
                root=MainWindow();
                if(root==null || root.CurrentNativeWindowHandle!=hwnd)return LibraryAction.Failed;
                state=new AppleControls(root);
                if(root.CurrentIsEnabled==0 || state["AskUserExplanation"]!=null || state["ContentDialog"]!=null)
                    return outcome=LibraryAction.PendingDialog;
                if(state.Blocked || cancelled())return LibraryAction.Failed;
            }
            outcome=ChangeOnAlbumPage(root,state,album,add,cancelled);
            if(outcome==LibraryAction.Failed && LibraryDialog(root))outcome=LibraryAction.PendingDialog;
            return outcome;
        }finally{
            // A native question can appear after Invoke returned. Leave the
            // client accessible after every request, including delayed prompts.
            const int ShowMinNoActive=7;
            if(restored && outcome==LibraryAction.Failed && root!=null && root.CurrentNativeWindowHandle==hwnd &&
               !IsIconic(hwnd) && !LibraryDialog(root) && GetForegroundWindow()!=hwnd)
                ShowWindowAsync(hwnd,ShowMinNoActive);
        }
    }
    static LibraryAction ChangeOnAlbumPage(Element root,AppleControls state,Album album,bool add,Func<bool> cancelled){
        var header=MatchedHeader(state.Header,album);
        bool openedAlbum=false;
        if(add && header==null){
            // Open a uniquely matched album, never a song or playlist result.
            if(SearchFromPage(album.title,cancelled,null,album,root,state)==null)return LibraryAction.Failed;
            openedAlbum=true;
            for(int n=0;n<22 && !cancelled() && header==null;n++){
                Thread.Sleep(130);
                header=FavoriteHeader(root,album);
            }
        }else if(header==null){
            header=OpenRemovalHeader(root,album,cancelled);
        }
        if(header==null || cancelled())return LibraryAction.Failed;
        if(LibraryDialog(root))return LibraryAction.PendingDialog;
        Element more=null,direct=null;
        int moreCount=0;
        var buttons=header.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"Button"));
        for(int i=0;i<buttons.Length;i++){
            var button=buttons.GetElement(i);
            string name=button.CurrentName;
            if(IsMoreLabel(name)){more=button;moreCount++;}
            if(add && LibraryLabel(name,true) && (openedAlbum || (button.CurrentAutomationId=="AddButton" &&
                MatchedHeader(Id(header,"AlbumDetailHeaderLockupContent"),album)!=null))){
                if(direct!=null)return LibraryAction.Failed;
                direct=button;
            }
        }
        if(cancelled() || Find(root,Property.UIA_ClassNamePropertyId,"MenuFlyout")!=null)return LibraryAction.Failed;
        if(direct!=null)return RequestLibraryAction(root,direct,album,true,cancelled);
        if(moreCount!=1 || FavoriteHeader(root,album)==null || cancelled() || !Invoke(more))return LibraryAction.Failed;
        return ChooseLibraryAction(root,album,add,cancelled);
    }
    static LibraryAction ChooseLibraryAction(Element root,Album album,bool add,Func<bool> cancelled){
        var elapsed=Stopwatch.StartNew();
        while(elapsed.ElapsedMilliseconds<2500 && !cancelled()){
            Thread.Sleep(85);
            var menus=root.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"MenuFlyout"));
            if(menus.Length==0)continue;
            if(menus.Length!=1)return LibraryAction.Failed;
            var items=menus.GetElement(0).FindAll(Descendants,Client.CreateOrCondition(
                Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"MenuFlyoutItem"),
                Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"ToggleMenuFlyoutItem")));
            var names=new string[items.Length];
            for(int n=0;n<names.Length;n++)names[n]=items.GetElement(n).CurrentName;
            int index=LibraryMenuIndex(names,album.title,add);
            if(index>=0){
                var action=items.GetElement(index);
                if(action.CurrentClassName!="MenuFlyoutItem")return LibraryAction.Failed;
                return RequestLibraryAction(root,action,album,add,cancelled);
            }
        }
        return LibraryAction.Failed;
    }
#endif
    internal static bool Play(Album album,bool uniqueTitle,Func<bool> cancelled)
    {
        var button=OpenAlbum(MainWindow(),album,uniqueTitle,cancelled);
        return !cancelled() && Invoke(button);
    }

    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    internal static bool AlbumMenuAvailable(){
        var root=MainWindow();
        return root!=null && !IsIconic((IntPtr)root.CurrentNativeWindowHandle);
    }
    internal static bool StepPlayer(bool forward,Func<bool> cancelled){
        string id=forward?"TransportControl_SkipForward":"TransportControl_SkipBack";
        foreach(var hwnd in PlayerWindows()){
            var button=Id(Client.ElementFromHandle(hwnd),id);
            if(cancelled())return false;
            if(Invoke(button))return true;
        }
        return false;
    }

    internal static bool PlayTrack(Album album,bool uniqueTitle,AlbumTrack track,Func<bool> cancelled)
    {
        var root=MainWindow();
        if(OpenAlbum(root,album,uniqueTitle,cancelled)==null || cancelled())return false;
        var header=Id(root,"ContainerDetailHeaderLockupRegularContent") ?? Id(root,"SingleItemSectionContent");
        var walker=Client.ControlViewWalker;
        var list=header;
        while(list!=null && list.CurrentClassName!="ListView")list=walker.GetParentElement(list);
        if(list==null)return false;
        var scroll=Pattern<IUIAutomationScrollPattern>(list,PatternId.UIA_ScrollPatternId);
        var cond=Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"ListViewItem");
        bool unique=album.tracks.Count(t=>String.Equals(t.Title,track.Title,StringComparison.OrdinalIgnoreCase))==1;
        double page=scroll==null?100:Math.Max(1,Math.Min(100,scroll.CurrentVerticalViewSize*.8));
        for(double at=-1;!cancelled();at=at<0?0:Math.Min(100,at+page)){
            if(at>=0){scroll.SetScrollPercent(-1,at);Thread.Sleep(100);}
            var rows=list.FindAll(Descendants,cond);
            for(int i=0;i<rows.Length;i++){
                var row=rows.GetElement(i);
                if(Find(row,Property.UIA_NamePropertyId,track.Title)==null)continue;
                if(!unique && (String.IsNullOrEmpty(track.Artist) || Find(row,Property.UIA_NamePropertyId,track.Artist)==null))continue;
                if(row.CurrentIsOffscreen!=0){
                    var scrollItem=Pattern<IUIAutomationScrollItemPattern>(row,PatternId.UIA_ScrollItemPatternId);
                    if(scrollItem!=null){scrollItem.ScrollIntoView();Thread.Sleep(120);}
                }
                var moreButtons=row.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"Button"));
                Element more=null;
                for(int n=0;n<moreButtons.Length;n++){
                    var button=moreButtons.GetElement(n);
                    if(IsMoreLabel(button.CurrentName)){more=button;break;}
                }
                if(cancelled() || !Invoke(more))return false;
                return InvokeTrackMenu(root,track.Title,cancelled);
            }
            if(scroll==null || scroll.CurrentVerticallyScrollable==0 || at>=100)break;
        }
        return false;
    }

    static bool IsMoreLabel(string label)
    {
        return new[]{"More","More Options","More Actions","更多","更多选项","更多選項"}
            .Contains((label??"").Trim(),StringComparer.OrdinalIgnoreCase);
    }

    static bool InvokeTrackMenu(Element root,string title,Func<bool> cancelled)
    {
        // Invoking a WinUI track row selects it. Its More menu has a separate
        // Play “title” action that starts this track in its album queue.
        for(int wait=0;wait<24 && !cancelled();wait++){
            var menu=Find(root,Property.UIA_ClassNamePropertyId,"MenuFlyout");
            if(menu!=null){
                var entries=menu.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"MenuFlyoutItem"));
                for(int n=0;n<entries.Length;n++){
                    var entry=entries.GetElement(n);
                    var label=(entry.CurrentName??"").Trim();
                    string prefix=label.StartsWith("Play ",StringComparison.OrdinalIgnoreCase)?"Play ":
                        label.StartsWith("播放",StringComparison.Ordinal)?"播放":null;
                    if(prefix==null)continue;
                    var name=label.Substring(prefix.Length).Trim().Trim('“','”','「','」','"');
                    if(String.Equals(name,title,StringComparison.OrdinalIgnoreCase))return !cancelled() && Invoke(entry);
                }
            }
            Thread.Sleep(75);
        }
        return false;
    }

    internal static string RepeatMode()
    {
        var button=Id(MainWindow(),"RepeatButton");
        if(button==null || button.CurrentIsEnabled==0)return null;
        return ParseRepeatMode(button.CurrentName);
    }

    internal static string ParseRepeatMode(string name)
    {
        var label=(name??"").Trim().ToLowerInvariant();
        if(label.Contains("不重复") || label.Contains("不重複") || label.Contains("关闭") ||
            label.Contains("off") || label.Contains("none") || label.Contains("no repeat"))return "off";
        if(label.Contains("单曲") || label.Contains("一首") || label.Contains("一項") || label.Contains("單曲") || label.Contains("重复播放一") || label.Contains("one") || label.Contains("1"))return "one";
        if(label.Contains("全部") || label.Contains("所有") || label.Contains("all"))return "album";
        return null;
    }

    internal static bool SetRepeat(string target,Func<bool> cancelled)
    {
        for(int n=0;n<3 && !cancelled();n++){
            string before=RepeatMode();
            if(before==target)return true;
            if(before==null || n==2 || !Invoke(Id(MainWindow(),"RepeatButton")))return false;
            for(int i=0;i<20 && !cancelled() && RepeatMode()==before;i++)Thread.Sleep(50);
        }
        return false;
    }

    internal static double Scrubber(double? setTo=null)
    {
        var slider=Pattern<IUIAutomationRangeValuePattern>(Id(MainWindow(),"LCDScrubber"),PatternId.UIA_RangeValuePatternId);
        if(slider==null)return -1;
        if(setTo.HasValue && slider.CurrentIsReadOnly==0)
            slider.SetValue(Math.Max(slider.CurrentMinimum,Math.Min(slider.CurrentMaximum,setTo.Value)));
        return slider.CurrentValue;
    }

    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);

    internal sealed class Lyrics {
        internal string[] Lines=new string[0];
        internal int First=-1;
        internal int[] Buttons,PanelId;
        internal IntPtr Window;
        internal Lyrics At(int index){var next=(Lyrics)MemberwiseClone();next.First=index;return next;}
    }

    // A WinUI scroll viewer reports its destination before its visual transition ends.
    // Map that destination to the observed row tops while the native view is at rest.
    internal sealed class LyricTracker
    {
        string[] lines;
        double[] tops;
        int width,height;
        double previous=-1,anchor;
        readonly Stopwatch sinceChange=Stopwatch.StartNew();
        readonly Stopwatch sinceRead=new Stopwatch();
        IUIAutomationScrollPattern viewport;
        Lyrics snapshot;
        double nativeView,nativeDpi;

        internal void Remember(Lyrics data,IUIAutomationScrollPattern scroll,double view,double dpi){
            snapshot=data;viewport=scroll;nativeView=view;nativeDpi=dpi;sinceRead.Restart();
        }
        internal Lyrics FastFrame(){
            if(snapshot==null || sinceRead.ElapsedMilliseconds>=900)return null;
            if(viewport==null || tops==null || snapshot.Lines.Length==0)
                return sinceRead.ElapsedMilliseconds<350?snapshot:null;
            double percent;
            try{percent=viewport.CurrentVerticalScrollPercent;}catch(COMException){viewport=null;return null;}
            if(percent<0 || nativeView<=0)return null;
            double dest=height*(100/nativeView-1)*percent/100+anchor;
            int match=-1;double best=Math.Max(6,nativeDpi/10);
            for(int i=0;i<tops.Length;i++){
                double error=Math.Abs(tops[i]-dest);
                if(error<=best){match=i;best=error;}
            }
            if(match<0)return null;
            if(Math.Abs(previous-percent)>.001){previous=percent;sinceChange.Restart();}
            return snapshot.First==match?snapshot:snapshot.At(match);
        }

        internal int Locate(string[] text,double[] visibleTops,int w,int h,double dpi,double percent,double view)
        {
            if(text.Length==0)return -1;
            if(lines==null || !text.SequenceEqual(lines) || width!=w || height!=h){
                lines=text;tops=Enumerable.Repeat(double.NaN,text.Length).ToArray();
                previous=-1;width=w;height=h;anchor=60*dpi/96.0;
            }
            double offset=view>0 && view<=100 && percent>=0 ? h*(100/view-1)*percent/100 : 0;
            bool initial=previous<0;
            if(initial || Math.Abs(percent-previous)>.001){previous=percent;sinceChange.Restart();}
            if(percent<=.001 && visibleTops[0]>0)anchor=visibleTops[0];
            bool steady=initial || sinceChange.ElapsedMilliseconds>=650;
            int visual=-1,projected=-1;double visualError=double.MaxValue,best=double.MaxValue;
            for(int i=0;i<text.Length;i++){
                double y=visibleTops[i];
                if(!double.IsNaN(y)){
                    if(steady)tops[i]=y+offset;
                    if(Math.Abs(y-anchor)<visualError){visualError=Math.Abs(y-anchor);visual=i;}
                }
                double error=Math.Abs(tops[i]-(offset+anchor));
                if(error<best){best=error;projected=i;}
            }
            return best<=Math.Max(6,dpi/10)?projected:visual;
        }
    }
    static IUIAutomationCondition LyricButtons(){
        return Client.CreatePropertyCondition(Property.UIA_ControlTypePropertyId,UIA_ControlTypeIds.UIA_ButtonControlTypeId);
    }
    // MiniPlayer is a separate top-level WinUI window with a localized title.
    // Stay inside the Apple Music process, including when a player is minimized.
    static IEnumerable<IntPtr> PlayerWindows()
    {
        var ids=new HashSet<int>();
        foreach(var app in Process.GetProcessesByName("AppleMusic"))using(app){ids.Add(app.Id);}
        IntPtr window=IntPtr.Zero;
        while((window=FindWindowEx(IntPtr.Zero,window,"WinUIDesktopWin32WindowClass",null))!=IntPtr.Zero){
            int pid;GetWindowThreadProcessId(window,out pid);
            if(ids.Contains(pid) && Desktop.IsWindowVisible(window))yield return window;
        }
    }
    static Element LyricsToggle(Element root)
    {
        var toggle=Id(root,"LyricsToggleButton");
        if(toggle!=null)return toggle;
        foreach(var label in new[]{"Lyrics","歌词","歌詞","Show Lyrics","Hide Lyrics"}){
            var condition=Client.CreateAndCondition(Client.CreatePropertyCondition(Property.UIA_NamePropertyId,label),
                Client.CreatePropertyCondition(Property.UIA_IsTogglePatternAvailablePropertyId,true));
            toggle=root.FindFirst(Descendants,condition);
            if(toggle!=null)return toggle;
        }
        return null;
    }
    internal sealed class LyricsAccess
    {
        internal IntPtr lastPlayer;
        internal readonly Dictionary<IntPtr,int[]> opened=new Dictionary<IntPtr,int[]>();
        internal void Close(){
            foreach(var hwnd in PlayerWindows()){
                int[] id;
                if(!opened.TryGetValue(hwnd,out id))continue;
                var button=LyricsToggle(Client.ElementFromHandle(hwnd));
                if(button==null || !button.GetRuntimeId().SequenceEqual(id))continue;
                var toggle=Pattern<IUIAutomationTogglePattern>(button,PatternId.UIA_TogglePatternId);
                if(toggle!=null && toggle.CurrentToggleState==ToggleState.ToggleState_On)toggle.Toggle();
            }
        }
    }
    internal static Lyrics ReadLyrics(LyricTracker tracker,bool open,LyricsAccess access)
    {
        var frame=open?null:tracker.FastFrame();if(frame!=null)return frame;
        IntPtr first=IntPtr.Zero;
        Element button=null;
        foreach(var hwnd in PlayerWindows()){
            try{
                var root=Client.ElementFromHandle(hwnd);
                var panel=Id(root,"TimeBasedLyrics");
                if(panel!=null){
                    var timed=ReadTimedLyrics(tracker,hwnd,panel);
                    if(timed.Lines.Length>0)return timed;
                }
                var plain=Id(root,"StaticLyricsTextBlock") ?? Id(root,"StaticLyrics");
                if(plain!=null){
                    var text=(plain.CurrentName??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                    if(text.Length>0){
                        var sheet=new Lyrics{Lines=text,Window=hwnd};
                        tracker.Remember(sheet,null,100,96);return sheet;
                    }
                }
                if(first==IntPtr.Zero){
                    var candidate=LyricsToggle(root);
                    if(candidate!=null && candidate.CurrentIsEnabled!=0){first=hwnd;button=candidate;}
                }
            }catch(COMException){/* A player can close while switching modes. */}
        }
        if(button!=null && (open || first!=access.lastPlayer)){
            var toggle=Pattern<IUIAutomationTogglePattern>(button,PatternId.UIA_TogglePatternId);
            if(toggle!=null && toggle.CurrentToggleState==ToggleState.ToggleState_Off){
                var id=button.GetRuntimeId();
                toggle.Toggle();access.opened[first]=id;
            }
        }
        access.lastPlayer=first;
        var empty=new Lyrics();tracker.Remember(empty,null,100,96);return empty;
    }
    static Lyrics ReadTimedLyrics(LyricTracker tracker,IntPtr window,Element panel)
    {
        var result=new Lyrics{Window=window};
        var rect=panel.CurrentBoundingRectangle;
        var scroll=Pattern<IUIAutomationScrollPattern>(panel,PatternId.UIA_ScrollPatternId);
        var cache=Client.CreateCacheRequest();cache.AddProperty(Property.UIA_NamePropertyId);cache.AddProperty(Property.UIA_BoundingRectanglePropertyId);
        var buttons=panel.FindAllBuildCache(Descendants,LyricButtons(),cache);
        var lines=new List<string>();var indices=new List<int>();var tops=new List<double>();
        for(int n=0;n<buttons.Length;n++){
            var b=buttons.GetElement(n);var name=(b.CachedName??"").Trim();if(name.Length==0)continue;
            lines.Add(name);indices.Add(n);
            var box=b.CachedBoundingRectangle;
            tops.Add(box.bottom-box.top>3 && box.top>rect.top && box.top<rect.bottom?box.top-rect.top:double.NaN);
        }
        result.Lines=lines.ToArray();result.Buttons=indices.ToArray();result.PanelId=panel.GetRuntimeId();
        double dpi=GetDpiForWindow(window),view=scroll==null?100:scroll.CurrentVerticalViewSize;
        result.First=tracker.Locate(result.Lines,tops.ToArray(),rect.right-rect.left,rect.bottom-rect.top,dpi,
            scroll==null?-1:scroll.CurrentVerticalScrollPercent,view);
        tracker.Remember(result,scroll,view,dpi);
        return result;
    }
    internal static bool SeekLine(Lyrics snapshot,int index)
    {
        if(snapshot==null || snapshot.Buttons==null || index<0 || index>=snapshot.Lines.Length)return false;
        if(!PlayerWindows().Contains(snapshot.Window))return false;
        var panel=Id(Client.ElementFromHandle(snapshot.Window),"TimeBasedLyrics");
        if(panel==null || !panel.GetRuntimeId().SequenceEqual(snapshot.PanelId))return false;
        var cache=Client.CreateCacheRequest();cache.AddProperty(Property.UIA_NamePropertyId);
        var rows=panel.FindAllBuildCache(Descendants,LyricButtons(),cache);
        // Use occurrence as well as text so repeated choruses keep distinct seek targets.
        if(snapshot.Buttons[snapshot.Buttons.Length-1]>=rows.Length)return false;
        for(int i=0;i<snapshot.Lines.Length;i++)
            if((rows.GetElement(snapshot.Buttons[i]).CachedName??"").Trim()!=snapshot.Lines[i])return false;
        return Invoke(rows.GetElement(snapshot.Buttons[index]));
    }
}
