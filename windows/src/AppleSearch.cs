#if !LOCAL_FILES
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

internal static partial class MusicClient {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    internal sealed class SearchHit {
        public string title,artist,snippet;
    }
    internal sealed class SearchPage {
        public string artist;
        public List<SearchHit> albums=new List<SearchHit>(),songs=new List<SearchHit>();
    }
    // Collect just the visible result labels in a single UIA round-trip. Keeping
    // each section separate avoids mistaking playlists and radio shows for albums.
    static SearchPage ReadPage(Element root,string term,Func<bool> stop){
        var cache=Client.CreateCacheRequest();
        cache.AddProperty(Property.UIA_ClassNamePropertyId);
        cache.AddProperty(Property.UIA_AutomationIdPropertyId);
        cache.AddProperty(Property.UIA_NamePropertyId);
        var items=root.FindAllBuildCache(Descendants,Client.CreateTrueCondition(),cache);
        var page=new SearchPage();
        bool apple=false;
        bool suggestions=false,albumSection=false,current=false;
        string title=null;
        var parts=new List<string>(3);
        for(int i=0;i<items.Length && !stop();i++){
            var item=items.GetElement(i);
            string id=item.CachedAutomationId,cls=item.CachedClassName,name=(item.CachedName??"").Trim();
            if(id=="SearchAppleMusic"){
                var scope=Pattern<IUIAutomationTogglePattern>(item,PatternId.UIA_TogglePatternId);
                apple=scope!=null && (int)scope.CurrentToggleState==1;
            }
            if(id=="SearchPageStatus")current=name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
            if(id=="SuggestionsList"){suggestions=true;parts.Clear();continue;}
            if(id=="MenuItemsHost"||id=="NavView"||id=="SearchAppleMusic"||cls=="ScrollViewer")suggestions=false;
            if(suggestions){
                if(cls=="ListViewItem")parts.Clear();
                if(cls!="TextBlock"||parts.Count>=3)continue;
                parts.Add(name);
                if(parts.Count==2 && parts[0].Length>0){
                    if(name=="艺人"||name=="藝人"||name=="Artist"){page.artist=parts[0];continue;}
                    var label=name.Split(new[]{'·'},2);
                    if(label.Length!=2 || label[1].Trim().Length==0)continue;
                    var hit=new SearchHit{title=parts[0],artist=label[1].Trim()};
                    switch(label[0].Trim()){
                        case "Song":case "歌曲":page.songs.Add(hit);break;
                        case "Album":case "专辑":case "專輯":page.albums.Add(hit);break;
                    }
                }else if(parts.Count==3 && page.songs.Count>0){
                    var song=page.songs.Last();
                    if(song.title==parts[0] && parts[1].EndsWith(song.artist,StringComparison.Ordinal)){
                        int pos=name.IndexOfAny(new[]{'：',':'});
                        song.snippet=name.Substring(pos+1).Trim(' ','“','”','"','「','」');
                    }
                }
            }
            if(id=="ShelfSectionContent"){
                albumSection=current && (name=="专辑"||name=="專輯"||name=="Albums");
                title=null;
            }
            if(!albumSection)continue;
            if(id=="SquareLockupContent")title=null;
            if(id=="TitleTextBlock")title=name;
            if(id=="SubtitleTextBlock"&&!String.IsNullOrEmpty(title)&&name.Length>0){
                if(!page.albums.Any(x=>x.title==title&&x.artist==name))
                    page.albums.Add(new SearchHit{title=title,artist=name});
                title=null;
            }
        }
        return apple?page:null;
    }

    // Passive suggestions are restricted to a minimized client. Only an explicit
    // album action can follow a single, unambiguous album result.
    internal static SearchPage SearchMinimized(string term,Func<bool> cancelled,Action<SearchPage> ready){
        return SearchClient(term,cancelled,ready,null);
    }
    static Element ExactAlbumResult(Element root,Album target){
        // WinUI sometimes suggests only the query while the Albums shelf has
        // the full result. Never use song, artist or playlist tiles here.
        var sections=root.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_AutomationIdPropertyId,"ShelfSectionContent"));
        var key=MusicCatalog.ApplePair(target.title,target.artist);
        Element found=null;
        for(int i=0;i<sections.Length;i++){
            var section=sections.GetElement(i);
            if(!new[]{"专辑","專輯","Albums"}.Contains(section.CurrentName))continue;
            var rows=section.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"GridViewItem"));
            for(int j=0;j<rows.Length;j++){
                var tile=rows.GetElement(j);
                var square=Id(tile,"SquareLockupContent");
                var title=Id(square,"TitleTextBlock");
                var artist=Id(square,"SubtitleTextBlock");
                if(title==null || artist==null || MusicCatalog.ApplePair(title.CurrentName,artist.CurrentName)!=key)continue;
                if(found!=null)return null;
                found=tile;
            }
        }
        if(found!=null)return found;
        // Top Results can be populated before the album shelf or suggestions.
        var top=Id(root,"StackedGridSectionContent");
        if(top!=null){
            found=LabelledAlbum(top,"GridViewItem",key);
            if(found!=null)return found;
        }
        return LabelledAlbum(Id(root,"SuggestionsList"),"ListViewItem",key);
    }
    static Element LabelledAlbum(Element list,string rowType,string key){
        if(list==null)return null;
        Element found=null;
        var items=list.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,rowType));
        for(int i=0;i<Math.Min(items.Length,20);i++){
            var row=items.GetElement(i);
            var parts=row.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"TextBlock"));
            if(parts.Length!=2)continue;
            var subtitle=(parts.GetElement(1).CurrentName??"").Split(new[]{'·'},2);
            if(subtitle.Length!=2||!new[]{"专辑","專輯","Album"}.Contains(subtitle[0].Trim()))continue;
            if(MusicCatalog.ApplePair(parts.GetElement(0).CurrentName,subtitle[1])!=key)continue;
            if(found!=null)return null;
            found=row;
        }
        return found;
    }
    // A missing FindFirst walks the entire WinUI tree. Batch the small set
    // of controls we need, and discard the snapshot after any navigation.
    sealed class AppleControls {
        readonly Dictionary<string,Element> controls=new Dictionary<string,Element>();
        public Element this[string key] {get{Element el;return controls.TryGetValue(key,out el)?el:null;}}
        public bool Blocked {get{return this["MenuFlyout"]!=null || this["ContentDialog"]!=null || this["AskUserExplanation"]!=null;}}
        public Element Header {get{return this["ContainerDetailHeaderLockupRegularContent"] ?? this["SingleItemSectionContent"];}}
        public AppleControls(Element root){
            var query=LibraryDialogCondition();
            foreach(var name in new[]{"MenuFlyout","AutoSuggestBox","GridView"})
                query=Client.CreateOrCondition(query,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,name));
            foreach(var id in new[]{"Search_Button","SearchPageStatus","SearchAppleMusic","SuggestionsList","SingleItemSectionContent",
                                     "ContainerDetailHeaderLockupRegularContent","Sidebar_Library_Albums"})
                query=Client.CreateOrCondition(query,Client.CreatePropertyCondition(Property.UIA_AutomationIdPropertyId,id));
            var cache=Client.CreateCacheRequest();
            cache.AddProperty(Property.UIA_ClassNamePropertyId);
            cache.AddProperty(Property.UIA_AutomationIdPropertyId);
            var items=root.FindAllBuildCache(Descendants,query,cache);
            for(int n=0;n<items.Length;n++){
                var item=items.GetElement(n);
                var id=item.CachedAutomationId;
                var cls=item.CachedClassName;
                if(!String.IsNullOrEmpty(id) && !controls.ContainsKey(id))controls.Add(id,item);
                if(!String.IsNullOrEmpty(cls) && (cls!="GridView" || String.IsNullOrEmpty(id)) && !controls.ContainsKey(cls))controls.Add(cls,item);
            }
        }
    }
    static SearchPage SearchClient(string term,Func<bool> cancelled,Action<SearchPage> ready,Album target){
        return SearchFromPage(term,cancelled,ready,target,null,null);
    }
    static SearchPage SearchFromPage(string term,Func<bool> cancelled,Action<SearchPage> ready,Album target,Element root,AppleControls state){
        if(String.IsNullOrWhiteSpace(term)||term.Any(Char.IsControl)||term.Length>192||cancelled())return null;
        try{
            if(root==null)root=MainWindow();
            if(root==null)return null;
            IntPtr hwnd=root.CurrentNativeWindowHandle;
            int pid=root.CurrentProcessId;
            Func<bool> background=delegate{
                int active;
                GetWindowThreadProcessId(GetForegroundWindow(),out active);
                return active!=pid && (target!=null || IsIconic(hwnd));
            };
            var time=Stopwatch.StartNew();
            Func<bool> stop=()=>cancelled()||!background()||time.ElapsedMilliseconds>(target==null?2450:10000);
            if(stop())return null;
            if(state==null)state=new AppleControls(root);
            if(state.Blocked || root.CurrentIsEnabled==0 || stop())return null;
            if(target==null && (state["SearchAppleMusic"]!=null||state["SearchPageStatus"]!=null))return null;
            Element open=state["Search_Button"];
            bool opened=false,wrote=false,navigated=false;
            string previous="";
            IUIAutomationValuePattern field=null;
            Element box=null;
            try{
                if(open!=null){
                    if(stop()||!Invoke(open))return null;
                    opened=true;
                }
                for(int i=0;i<9;i++){
                    if(i>0)Thread.Sleep(45);
                    if(opened){
                        state=new AppleControls(root);
                        if(state.Blocked || stop())return null;
                    }
                    var search=state["AutoSuggestBox"];
                    box=Id(search,"TextBox");
                    if(box!=null && new[]{"Search","搜索","搜尋"}.Contains(box.CurrentName))
                        field=Pattern<IUIAutomationValuePattern>(box,PatternId.UIA_ValuePatternId);
                    if(field!=null||stop()||!opened)break;
                }
                if(field==null||field.CurrentIsReadOnly!=0||stop())return null;
                previous=field.CurrentValue??"";
                if(previous.Length>0){
                    if(target==null)return null;
                    var status=state["SearchPageStatus"];
                    string label=status==null?"":status.CurrentName??"";
                    bool submitted=label.Contains("“"+previous+"”") || label.Contains("\""+previous+"\"") ||
                                   label.Contains("「"+previous+"」");
                    // WinUI keeps the last query on the library grid. Reusing
                    // the same value there will not fire TextChanged again.
                    bool idleGrid=IsIconic(hwnd) && status==null && state.Header==null &&
                        state["SearchAppleMusic"]==null && state["SuggestionsList"]==null &&
                        state["GridView"]!=null && state["Sidebar_Library_Albums"]!=null;
                    if(previous!=term && !submitted && !idleGrid &&
                        Find(state.Header,Property.UIA_NamePropertyId,previous)==null)return null;
                    if(previous==term && idleGrid){
                        if(stop() || box.CurrentHasKeyboardFocus!=0 || field.CurrentValue!=previous)return null;
                        field.SetValue("");
                        if(stop() || box.CurrentHasKeyboardFocus!=0 || field.CurrentValue!="")return null;
                        field.SetValue(term);
                    }
                }
                if(previous!=term){
                    if(stop() || field.CurrentValue!=previous || box.CurrentHasKeyboardFocus!=0)return null;
                    field.SetValue(term);wrote=true;
                }
                var entered=time.ElapsedMilliseconds;
                while(!stop()){
                    Thread.Sleep(85);
                    if(time.ElapsedMilliseconds-entered<485)continue;
                    if(stop()||field.CurrentValue!=term)return null;
                    // Suggestions can be visible before WinUI exposes the
                    // search-scope toggle. Only an explicit add may open the
                    // uniquely identified album tile in that state.
                    if(target!=null){
                        var result=ExactAlbumResult(root,target);
                        if(result==null)continue;
                        if(stop()||field.CurrentValue!=term||!Invoke(result))return null;
                        navigated=true;
                        return new SearchPage();
                    }
                    var page=ReadPage(root,term,stop);
                    if(stop())return null;
                    if(page!=null && (page.artist!=null || page.albums.Count+page.songs.Count>0)){
                        if(ready!=null)ready(page);
                        return page;
                    }
                }
                return null;
            }finally{
                // Close only the search we own. A foreground change or edit hands control back.
                if(!navigated && background() && field!=null && (wrote?field.CurrentValue==term:String.IsNullOrEmpty(field.CurrentValue))){
                    if(wrote){
                        field.SetValue(previous);
                        // WinUI debounces empty text. Back before that update causes
                        // the landing page to reopen on top of the original album.
                        Thread.Sleep(420);
                    }
                    if(wrote && previous.Length==0 && background() && Id(root,"SearchAppleMusic")!=null){
                        var back=Id(root,"NavigationViewBackButton");
                        if(background() && String.IsNullOrEmpty(field.CurrentValue))Invoke(back);
                    }else if(opened && background() && Id(root,"Search_Button")==null &&
                       Id(root,"SearchAppleMusic")==null && String.IsNullOrEmpty(field.CurrentValue)){
                        var close=Id(root,"Hamburger_Button");
                        if(close!=null && new[]{"关闭导航","關閉導覽","Close Navigation","Close navigation"}.Contains(close.CurrentName) && background())Invoke(close);
                    }
                }
            }
        }catch(COMException){return null;}
        catch(InvalidOperationException){return null;}
    }
}
#endif
