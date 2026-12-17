#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed partial class Shelf {
    // The provider profile owns the session. Requests run in that profile;
    // no session material is read from the browser or copied to shelf.local.
    WebView2 libraryView;
    readonly SemaphoreSlim libraryGate=new SemaphoreSlim(1,1);
    int libraryGeneration;
    long listenerId;
    readonly HashSet<long> myLists=new HashSet<long>();
    class AccountReply {
        public int code {get;set;}
        public Listener profile {get;set;}
        public SavedItem[] playlist {get;set;}
        public SavedItem[] data {get;set;}
        public bool more {get;set;}
    }
    class Listener {public long userId {get;set;}}
    class SavedItem : NetEase.Item {public int specialType {get;set;}}
    void CloseLibrary(){
        libraryGeneration++;
        ResetProviderArt();
        listenerId=0;myLists.Clear();webLists.Clear();likedTracks=new MusicCatalog.Track[0];
        if(libraryView!=null){libraryView.Dispose();libraryView=null;}
    }
    Task<T> CloudRequest<T>(string route,CancellationToken token) where T:class {
        return ProfileRequest<T>("netease",route,token);
    }
    async Task<T> ProfileRequest<T>(string provider,string route,CancellationToken token,long albumId=0) where T:class {
        if(albumId!=0 && (provider!="netease" || albumId<1 || (route!="album/sub" && route!="album/unsub")))
            throw new InvalidDataException();
        string root=provider=="qqweb"?"https://u.y.qq.com/cgi-bin/musicu.fcg?data=":"https://music.163.com/api/";
        int generation=libraryGeneration;
        await libraryGate.WaitAsync(token);
        try{
            if(source!=provider || generation!=libraryGeneration)throw new OperationCanceledException();
            if(libraryView==null){
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(profile,verify?"VerifySites":"MusicSites",provider));
                if(generation!=libraryGeneration)throw new OperationCanceledException();
                var page=new WebView2{Visible=false,Width=2,Height=2};
                Controls.Add(page);
                try{
                    await page.EnsureCoreWebView2Async(env);
                    if(generation!=libraryGeneration)throw new OperationCanceledException();
                    var browser=page.CoreWebView2;
                    browser.IsMuted=true;
                    browser.Settings.IsWebMessageEnabled=false;
                    browser.Settings.AreHostObjectsAllowed=false;
                    browser.Settings.IsScriptEnabled=false;
                    browser.Settings.IsPasswordAutosaveEnabled=false;
                    browser.Settings.AreDevToolsEnabled=false;
                    browser.NewWindowRequested+=(s,e)=>e.Handled=true;
                    browser.DownloadStarting+=(s,e)=>e.Cancel=true;
                    browser.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
                    browser.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith(root,StringComparison.Ordinal))e.Cancel=true;};
                    libraryView=page;
                }catch{page.Dispose();throw;}
            }
            var core=libraryView.CoreWebView2;
            var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            string url=root+route+(albumId==0?"&":"?")+"_="+DateTime.UtcNow.Ticks;
            EventHandler<CoreWebView2NavigationCompletedEventArgs> handler=(s,e)=>done.TrySetResult(e.IsSuccess && core.Source==url);
            core.NavigationCompleted+=handler;
            try{
                token.ThrowIfCancellationRequested();
                if(albumId==0)core.Navigate(url);
                else{
                    var body=new MemoryStream(System.Text.Encoding.ASCII.GetBytes("id="+albumId.ToString(CultureInfo.InvariantCulture)));
                    var request=core.Environment.CreateWebResourceRequest(url,"POST",body,"Content-Type: application/x-www-form-urlencoded");
                    core.NavigateWithWebResourceRequest(request);
                }
                if(await Task.WhenAny(done.Task,Task.Delay(11000,token))!=done.Task || !await done.Task)
                    throw new InvalidDataException();
                token.ThrowIfCancellationRequested();
                if(generation!=libraryGeneration)throw new OperationCanceledException();
                string raw=await core.ExecuteScriptAsync(@"JSON.stringify((()=>{const text=(document.querySelector('pre')||document.body)?.innerText;
                    if(!text)return null;
                    const r=JSON.parse(text);
                    if(location.pathname==='/api/nuser/account/get')return {code:r.code,profile:r.profile?{userId:r.profile.userId}:null};
                    if(location.pathname==='/api/user/playlist')return {code:r.code,more:r.more,playlist:r.playlist?.map(p=>({id:p.id,name:p.name,specialType:p.specialType}))};
                    if(location.pathname==='/api/album/sublist')return {code:r.code,more:r.more,data:r.data?.map(p=>({id:p.id,name:p.name}))};
                    if(location.pathname==='/api/album/sub'||location.pathname==='/api/album/unsub')return {code:r.code};
                    return r})())");
                if(generation!=libraryGeneration)throw new OperationCanceledException();
                token.ThrowIfCancellationRequested();
                return await Task.Run(()=>{
                    var serializer=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=32000000};
                    string body=serializer.Deserialize<string>(raw);
                    if(String.IsNullOrEmpty(body) || body=="null")throw new InvalidDataException();
                    // Nested musicu arrays must retain the same object[] shape
                    // as the guest HTTP transport, not ArrayList wrappers.
                    if(typeof(T)==typeof(Dictionary<string,object>))return serializer.DeserializeObject(body) as T;
                    return serializer.Deserialize<T>(body);
                },token);
            }finally{
                if(generation==libraryGeneration){core.NavigationCompleted-=handler;if(!done.Task.IsCompleted)core.Stop();}
            }
        }finally{libraryGate.Release();}
    }
    // The web album header's "fav" command opens a song playlist picker.
    // Read the album list itself both before and after one explicit account edit.
    async Task<List<SavedItem>> NetAlbums(Func<bool> stale,CancellationToken token){
        var items=new List<SavedItem>();
        var seen=new HashSet<long>();
        for(int offset=0;offset<5000;offset+=100){
            if(stale())throw new OperationCanceledException();
            var page=await CloudRequest<AccountReply>("album/sublist?limit=100&offset="+offset,token);
            if(stale())throw new OperationCanceledException();
            if(page==null || page.code!=200 || page.data==null)throw new InvalidDataException();
            int count=items.Count;
            foreach(var a in page.data)if(a!=null && a.id>0 && seen.Add(a.id))items.Add(a);
            if(!page.more)return items;
            if(items.Count==count)break;
        }
        throw new InvalidDataException();
    }
    async Task<bool?> SetNetAlbum(long id,bool desired,long listener,Func<bool> stale){
        using(var deadline=new CancellationTokenSource(35000)){
            var token=deadline.Token;
            var before=await NetAlbums(stale,token);
            var me=await CloudRequest<AccountReply>("nuser/account/get?client=web",token);
            if(stale() || me==null || me.code!=200 || me.profile==null || me.profile.userId!=listener || listener<=0)return null;
            if(before.Any(a=>a.id==id)==desired)return desired;
            var reply=await ProfileRequest<AccountReply>("netease",desired?"album/sub":"album/unsub",token,id);
            if(stale())return null;
            // Never repeat a write, even if the response is delayed.
            foreach(int delay in new[]{0,600,1400,2400}){
                if(delay>0)await Task.Delay(delay,token);
                var after=await NetAlbums(stale,token);
                if(after.Any(a=>a.id==id)==desired){
                    me=await CloudRequest<AccountReply>("nuser/account/get?client=web",token);
                    if(!stale() && me!=null && me.code==200 && me.profile!=null && me.profile.userId==listener)return desired;
                    return null;
                }
                if(reply==null || reply.code!=200)break;
            }
            return null;
        }
    }
    async Task RefreshCloudLists(bool watch){
        int attempt=++listRequest,generation=libraryGeneration;
        try{
            for(int n=0;n<(watch?65:1);n++){
                if(n>0)await Task.Delay(2200);
                if(generation!=libraryGeneration || attempt!=listRequest || source!="netease")return;
                var account=await CloudRequest<AccountReply>("nuser/account/get?client=web",CancellationToken.None);
                if(account==null || (account.code!=200 && account.code!=301))throw new InvalidDataException();
                if(generation!=libraryGeneration || attempt!=listRequest)return;
                long uid=account.profile==null?0:account.profile.userId;
                if(uid<=0 && watch && siteForm!=null && n<64)continue;
                bool accountChanged=listenerId!=uid;
                if(accountChanged){ResetProviderArt();listenerId=uid;myLists.Clear();}
                var lists=new List<SavedItem>();
                var ids=new HashSet<long>();
                if(uid>0){
                    for(int offset=0;offset<5000;offset+=100){
                        var data=await CloudRequest<AccountReply>("user/playlist?uid="+uid+"&limit=100&offset="+offset,CancellationToken.None);
                        if(generation!=libraryGeneration || attempt!=listRequest)return;
                        if(data==null || data.code!=200 || data.playlist==null)throw new InvalidDataException();
                        foreach(var list in data.playlist)if(list!=null && list.id>0 && ids.Add(list.id))lists.Add(list);
                        if(!data.more || data.playlist.Length==0)break;
                    }
                }
                myLists.Clear();myLists.UnionWith(ids);
                var rows=lists.Select(p=>new{id=p.id.ToString(CultureInfo.InvariantCulture),name=p.name,favorite=p.specialType==5,album=false}).ToList();
                Post(new{type="cloudLists",provider="netease",signedIn=uid>0,lists=rows,more=uid>0,accountChanged});
                if(uid>0){
                    // A slow or unavailable albums endpoint must not delay liked songs.
                    try{
                        var saved=await NetAlbums(()=>generation!=libraryGeneration || attempt!=listRequest,CancellationToken.None);
                        foreach(var a in saved)rows.Add(new{id=a.id.ToString(CultureInfo.InvariantCulture),name=a.name,favorite=false,album=true});
                    }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);return;}
                    if(generation==libraryGeneration && attempt==listRequest)
                        Post(new{type="cloudLists",provider="netease",signedIn=true,lists=rows});
                }
                return;
            }
        }catch(Exception){
            if(generation==libraryGeneration && attempt==listRequest)
                Post(new{type="cloudLists",provider="netease",error=true});
        }
    }
    int listRequest;
    async Task<string> AccountStream(long id,CancellationToken token){
        var reply=await CloudRequest<NetEase.Response>("song/enhance/player/url/v1?ids=%5B"+id+"%5D&level=standard&encodeType=mp3",token);
        if(reply==null || reply.code!=200)return null;
        var track=(reply.data??new NetEase.StreamInfo[0]).FirstOrDefault(s=>s.id==id && s.freeTrialInfo==null);
        return track==null?null:NetEase.MediaUrl(track.url);
    }
}
#endif
