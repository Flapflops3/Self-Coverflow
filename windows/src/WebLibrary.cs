#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed partial class Shelf {
    // Only read the provider's own profile view. Never use a home page feed
    // as a fallback for favorites, or transfer session data to shelf.local.
    class WebList {
        public string id {get;set;}
        public string name {get;set;}
        public bool favorite {get;set;}
        public bool album {get;set;}
    }
    class ProfileSnapshot {
        public WebList[] lists {get;set;}
        public MusicCatalog.Track[] songs {get;set;}
    }
    readonly Dictionary<string,WebList> webLists=new Dictionary<string,WebList>();
    MusicCatalog.Track[] likedTracks=new MusicCatalog.Track[0];
    const string LoginState=@"(()=>{
        const visible=s=>[...document.querySelectorAll(s)].some(e=>e.offsetWidth&&e.offsetHeight);
        if(location.hostname==='y.qq.com'){
            if(visible('.profile_unlogin__btn') || [...document.querySelectorAll('.top_login__link')].some(e=>e.offsetWidth && /^登\s*录$/.test(e.innerText.trim())))return 'guest';
            if(visible('.top_login__cover,.top_login__user,.mod_profile .profile__cover,.mod_top_login img[alt*=头像],.profile__name'))return 'member';
        }else if(location.hostname==='www.kugou.com'||location.hostname==='kugou.com'){
            if(visible('._login'))return 'guest';
            if(visible('._userinfoBox .cmhead1_sp1,._userinfoBox img[src]:not([src=""""])'))return 'member';
        }
        return 'unknown';
    })()";
    const string ReadMusicPage=@"(()=>{
        const qq=location.hostname==='y.qq.com',lists=[],songs=[];
        const doc=[document,...[...document.querySelectorAll('iframe')].map(f=>{try{return f.contentDocument}catch{return null}}).filter(Boolean)];
        for(const d of doc){
            const profile=qq?/^\/n\/ryqq(?:_v2)?\/profile(?:\/|$)/.test(location.pathname):!location.pathname.startsWith('/songlist/');
            const root=profile && !qq?d.querySelector('.user_music,.userMusic,.my_music,.myMusic,.user_songlist,.my_songlist,[data-page=myMusic]'):d.querySelector('.main')||d.body;
            if(!root)continue;
            for(const a of root.querySelectorAll('a[href]')){
                if(!a.offsetWidth || a.closest('[class*=recommend],.mod_footer,header,footer'))continue;
                const p=a.pathname,name=a.innerText.trim().slice(0,180);
                if(!name || a.hostname!==location.hostname)continue;
                let m=qq?p.match(/^\/n\/ryqq(?:_v2)?\/(playlist|albumDetail)\/([A-Za-z0-9]+)\/?$/):p.match(/^\/(songlist)\/(gcid_[a-z0-9]+)\/?$/i);
                if(!qq && profile && /^\/album\//.test(p) && !a.closest('tr,.song_item,.songlist__item')){
                    const el=a.closest('[data-album-id],[data-albumid]');
                    const key=el?.dataset.albumId||el?.dataset.albumid||p.match(/^\/album\/(\d+)\.html$/)?.[1];
                    if(/^[1-9]\d{0,17}$/.test(key||''))m=['','albumDetail',key];
                }
                if(profile && m && !a.closest('.songlist__item'))lists.push({id:m[2],name,album:m[1]==='albumDetail',favorite:/^(我喜欢的音乐|我喜欢|我的收藏|我的最爱)$/.test(name)});
                const song=qq?p.match(/\/songDetail\/([A-Za-z0-9]+)/):a.href.match(/[?&#]hash=([a-f0-9]{32})/i);
                const row=a.closest('.songlist__item,li,tr,.song_item');
                if(!song || !row)continue;
                const album=row.querySelector('a[href*=""/albumDetail/""],a[href*=""/album/""]');
                const mid=album?.pathname.split('/').filter(Boolean).pop()||'';
                const artist=row.querySelector('.songlist__artist,.singer,.artist')?.innerText.trim()||'';
                const t=(row.querySelector('.songlist__time,.time,.duration')?.innerText||'').match(/(\d+):(\d+)/);
                songs.push({id:song[1],title:name,artist,album:album?.innerText.trim()||'',albumId:mid,duration:t?Number(t[1])*60+Number(t[2]):0});
            }
        }
        return {lists:lists.slice(0,2000),songs:songs.slice(0,2000)};
    })()";
    static string ProfileAddress(string provider){
        return SiteHome(provider)+(provider=="qqweb"?"n/ryqq_v2/profile":"");
    }
    // My Music can show only ten rows even when QQ has returned the ID of
    // the complete liked playlist. Keep that ID in this refresh only.
    class QQProfileReply {
        public QQMusicProfile data {get;set;}
    }
    class QQMusicProfile {
        public QQMusicTile[] mymusic {get;set;}
    }
    class QQMusicTile {
        public string title {get;set;}
        public string id {get;set;}
    }
    static async Task ReadLikedListId(CoreWebView2WebResourceResponseReceivedEventArgs e,TaskCompletionSource<string> result){
        try{
            Uri link;
            if(result.Task.IsCompleted || !Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out link) ||
               link.Scheme!="https" || !link.IsDefaultPort || (link.Host!="c6.y.qq.com" && link.Host!="c.y.qq.com") ||
               link.AbsolutePath!="/rsc/fcgi-bin/fcg_get_profile_homepage.fcg" || e.Response.StatusCode!=200)return;
            using(var body=await e.Response.GetContentAsync()){
                if(body==null)return;
                using(var reader=new StreamReader(body)){
                    var jsonText=await reader.ReadToEndAsync();
                    if(jsonText.Length>1024*1024)return;
                    var info=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<QQProfileReply>(jsonText);
                    if(info==null || info.data==null || info.data.mymusic==null)return;
                    foreach(var tile in info.data.mymusic)
                        if(tile!=null && (tile.title??"").Contains("我喜欢") && Regex.IsMatch(tile.id??"","^[1-9][0-9]{4,18}$")){
                            result.TrySetResult(tile.id);return;
                        }
                }
            }
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
    }
    async Task<WebView2> MusicPage(string provider,string url,int generation,TaskCompletionSource<string> likedList=null){
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(profile,verify?"VerifySites":"MusicSites",provider));
        if(generation!=libraryGeneration || source!=provider)throw new OperationCanceledException();
        var page=new WebView2{Visible=false,Width=1100,Height=760};
        Controls.Add(page);
        try{
            await page.EnsureCoreWebView2Async(env);
            var c=page.CoreWebView2;
            c.IsMuted=true;c.Settings.IsWebMessageEnabled=false;c.Settings.AreHostObjectsAllowed=false;
            c.Settings.IsPasswordAutosaveEnabled=false;c.Settings.IsGeneralAutofillEnabled=false;
            c.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            c.DownloadStarting+=(s,e)=>e.Cancel=true;
            c.NewWindowRequested+=(s,e)=>e.Handled=true;
            c.NavigationStarting+=(s,e)=>e.Cancel=!AllowedSite(provider,e.Uri,false);
            if(provider=="qqweb" && likedList!=null && url==ProfileAddress(provider))
                c.WebResourceResponseReceived+=async(s,e)=>await ReadLikedListId(e,likedList);
            var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            c.NavigationCompleted+=(s,e)=>done.TrySetResult(e.IsSuccess);
            if(generation!=libraryGeneration)throw new OperationCanceledException();
            c.Navigate(url);
            if(await Task.WhenAny(done.Task,Task.Delay(12000))!=done.Task || !await done.Task)throw new IOException();
            await Task.Delay(950);
            if(generation!=libraryGeneration || source!=provider)throw new OperationCanceledException();
            return page;
        }catch{page.Dispose();throw;}
    }
    async Task<string> ProfileState(CoreWebView2 c){
        return json.Deserialize<string>(await c.ExecuteScriptAsync(LoginState));
    }
    async Task<ProfileSnapshot> ReadProfile(CoreWebView2 c){
        var page=json.Deserialize<ProfileSnapshot>(await c.ExecuteScriptAsync(ReadMusicPage));
        if(page==null || page.songs==null || page.lists==null)throw new InvalidDataException();
        return page;
    }
    static MusicCatalog.Track[] ProfileTracks(string provider,MusicCatalog.Track[] input){
        bool qq=provider=="qqweb";
        string prefix=qq?"qq-":"kg-";
        var output=new List<MusicCatalog.Track>();
        foreach(var t in input){
            if(t==null || !Regex.IsMatch(t.id??"",qq?"^[A-Za-z0-9]{5,32}$":"^[A-Fa-f0-9]{32}$") || String.IsNullOrWhiteSpace(t.title))continue;
            bool album=Regex.IsMatch(t.albumId??"",qq?"^[A-Za-z0-9]{5,32}$":"^[1-9][0-9]{0,18}$");
            output.Add(new MusicCatalog.Track{id=t.id,title=t.title,artist=t.artist??"",album=t.album??"",duration=t.duration,
                locked=true,albumId=prefix+(album?t.albumId:"single-"+t.id),
                art=qq && album?"https://y.gtimg.cn/music/photo_new/T002R300x300M000"+t.albumId+".jpg":null});
        }
        return output.GroupBy(t=>t.id).Select(g=>g.First()).ToArray();
    }
    async Task RefreshWebLists(string provider,bool watch,bool retry=true){
        int generation=libraryGeneration,attempt=++listRequest;
        Func<bool> current=()=>source==provider && generation==libraryGeneration && attempt==listRequest && !IsDisposed;
        try{
            if(watch){
                var login=siteView;
                for(int i=0;i<65 && login!=null && !login.IsDisposed && login==siteView;i++){
                    if(!current())return;
                    if(AllowedSite(provider,login.CoreWebView2.Source,false) && await ProfileState(login.CoreWebView2)=="member")break;
                    await Task.Delay(2000);
                }
            }
            if(!current())return;
            var likedList=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(var browser=await MusicPage(provider,ProfileAddress(provider),generation,likedList)){
                var c=browser.CoreWebView2;
                string state=await ProfileState(c);
                if(state!="member"){await Task.Delay(1250);state=await ProfileState(c);}
                if(!current())return;
                if(state=="guest"){
                    ResetProviderArt();webLists.Clear();likedTracks=new MusicCatalog.Track[0];
                    Post(new{type="cloudLists",provider,signedIn=false});return;
                }
                if(state!="member")throw new InvalidDataException();
                if(provider=="kgweb"){
                    // Some versions only offer account settings here. Do not
                    // open the edit page or read the public recommendations.
                    var linked=await c.ExecuteScriptAsync(@"(()=>{
                        const a=[...document.querySelectorAll('._userinfoBox a[href],nav a[href]')].find(a=>
                          a.origin===location.origin && /^(我的音乐|我的歌单|我的收藏)$/.test(a.textContent.trim()) &&
                          /^\/(user|my|music|newuc|yy)\/[a-zA-Z0-9_/-]+$/.test(a.pathname));
                        if(!a)return false;location.assign(a.href);return true;
                    })()");
                    if(linked=="true")await Task.Delay(2000);
                }
                if(!current())return;
                // QQ renders the signed-in header before it fills the liked-song
                // tab. Moving to another tab too early loses the first page.
                var snapshot=await ReadProfile(c);
                if(provider=="qqweb"){
                    for(int i=0;i<16 && snapshot.songs.Length==0;i++){
                        if(!current())return;
                        if(await c.ExecuteScriptAsync("!!document.querySelector('.mod_profile .mod_data_none,.js_box .mod_data_none')")=="true")break;
                        await Task.Delay(250);
                        snapshot=await ReadProfile(c);
                    }
                }
                var songs=ProfileTracks(provider,snapshot.songs);
                var lists=new List<WebList>(snapshot.lists);
                // Read only navigational tabs of My Music, never a follow or edit control.
                if(provider=="qqweb"){
                    foreach(string tab in new[]{"歌单","专辑","我创建的歌单","我创建","我收藏的歌单"}){
                        if(!current())return;
                        var changed=await c.ExecuteScriptAsync(@"(()=>{const a=[...document.querySelectorAll('.mod_tab a,.mod_tab__item,.profile_nav__item,.mod_tab__link')].find(e=>e.offsetWidth && e.innerText.trim().replace(/[\s\d()（）]+$/g,'')==="+json.Serialize(tab)+@");if(!a)return false;a.click();return true})()");
                        if(changed!="true")continue;
                        await Task.Delay(700);
                        lists.AddRange((await ReadProfile(c)).lists);
                    }
                }
                if(!current())return;
                if(provider=="qqweb" && likedList.Task.IsCompleted){
                    try{
                        var fromList=await MusicCatalog.Collection("playlist",await likedList.Task,CancellationToken.None);
                        if(!current())return;
                        if(fromList.Length>songs.Length && (songs.Length==0 ||
                            fromList.Select(t=>t.id).Intersect(songs.Select(t=>t.id)).Any()))songs=fromList;
                    }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
                }
                if(!current())return;
                if(provider=="qqweb" && retry && songs.Length==0 && lists.Count==0)
                    throw new InvalidDataException("No music data on first profile load");
                webLists.Clear();likedTracks=songs;
                if(songs.Length>0)webLists.Add("likes",new WebList{id="likes",name="",favorite=true});
                foreach(var row in lists){
                    if(row==null || String.IsNullOrWhiteSpace(row.name) || webLists.ContainsKey(row.id??""))continue;
                    if(!Regex.IsMatch(row.id??"",provider=="qqweb"?(row.album?"^[A-Za-z0-9]{5,32}$":"^[1-9][0-9]{0,18}$"):row.album?"^[1-9][0-9]{0,17}$":"^gcid_[a-zA-Z0-9]{1,64}$"))continue;
                    webLists.Add(row.id,row);
                }
                Post(new{type="cloudLists",provider,signedIn=true,lists=webLists.Values.ToArray(),unavailable=webLists.Count==0});
                return;
            }
        }catch(Exception ex){
            System.Diagnostics.Debug.WriteLine(ex.GetType().Name);
        }
        if(!current())return;
        if(provider=="qqweb" && retry){
            await Task.Delay(450);
            if(current())await RefreshWebLists(provider,false,false);
            return;
        }
        Post(new{type="cloudLists",provider,error=true});
    }
    async Task<MusicCatalog.Track[]> PersonalTracks(string provider,string id,CancellationToken token){
        WebList row;
        if(!webLists.TryGetValue(id,out row))throw new InvalidDataException();
        if(id=="likes")return likedTracks;
        if(provider=="qqweb"){
            try{
                var result=await MusicCatalog.Collection("playlist",id,token);
                if(result.Length>0)return result;
            }catch(Exception){token.ThrowIfCancellationRequested();}
        }
        var url=SiteHome(provider)+(provider=="qqweb"?"n/ryqq_v2/playlist/":"songlist/")+id+"/";
        using(var browser=await MusicPage(provider,url,libraryGeneration)){
            token.ThrowIfCancellationRequested();
            return ProfileTracks(provider,(await ReadProfile(browser.CoreWebView2)).songs);
        }
    }
}
#endif
