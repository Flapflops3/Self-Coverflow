#if !LOCAL_FILES
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Text.RegularExpressions;
using System.IO;
using Microsoft.Web.WebView2.Core;

internal sealed partial class Shelf {
    bool changingAlbum;
    readonly System.Collections.Generic.HashSet<string> pendingAppleAlbums=new System.Collections.Generic.HashSet<string>();
    async Task<bool> FreshLibrary(Func<bool> stale){
        for(int wait=0;reading && !stale() && wait<80;wait++)await Task.Delay(50);
        if(stale() || reading)return false;
        long before=librarySnapshot;
        await Reload(true);
        return !stale() && librarySnapshot!=before;
    }
    static bool AllowedSaveOperation(string provider,string operation){
        // Older clients used "remove" to unstar an album without a dialog.
        // Such a message must never be upgraded to a library removal.
        return operation=="add" || operation==(provider=="apple"?"removeConfirmed":"remove");
    }
    async Task SaveAlbum(string message){
        string[] fields=message.Split(':');
        int serial;
        if(fields.Length!=5 || !int.TryParse(fields[2],out serial) || fields[1]!=source ||
           !AllowedSaveOperation(fields[1],fields[3]))return;
        string provider=source,id=fields[4];
        bool desired=fields[3]=="add";
        int revision=sourceRevision,generation=libraryGeneration;
        long listener=listenerId;
        Func<bool> stale=()=>IsDisposed || Disposing || revision!=sourceRevision || provider!=source || generation!=libraryGeneration ||
            (provider=="netease" && listener!=listenerId);
        if(verify){Post(new {type="albumSaved",serial,provider,error="unsupported"});return;}
        if(provider!="apple" && changingAlbum){Post(new {type="albumSaved",serial,provider,error="busy"});return;}
        string pendingKey=null;
        bool? saved=null;
        string error="unsupported";
        if(provider!="apple")changingAlbum=true;
        try{
            if(provider=="apple"){
                if(approvalSerial>=0){error="approvalBlocked";await ReviewAppleApproval();return;}
                var elapsed=System.Diagnostics.Stopwatch.StartNew();
                var target=albums.FirstOrDefault(a=>a.id==id);
                if(target==null && (!desired || !storeAlbums.TryGetValue(id,out target))){
                    error="libraryChanged";return;
                }
                string key=target.storeAlbum!=0?"store:"+target.storeAlbum:"local:"+target.id;
                if(pendingAppleAlbums.Count>=4 || !pendingAppleAlbums.Add(key)){error="busy";return;}
                pendingKey=key;
                error="libraryUnconfirmed";
                if(!await transportCommands.WaitAsync(11000)){error="busy";return;}
                Album album;
                MusicClient.LibraryAction action;
                try{
                    if(!await FreshLibrary(stale))return;
                    Album local;
                    if(!MusicCatalog.TryResolveAppleMembership(albums,target,out local)){error="ambiguous";return;}
                    if((local!=null)==desired){saved=desired;return;}
                    // A removal was confirmed for one exact library record. Do not
                    // retarget it if the account, metadata or library ID changed.
                    if(!desired && (local.id!=id || local.storeAlbum!=target.storeAlbum ||
                        MusicCatalog.ApplePair(local.title,local.artist)!=MusicCatalog.ApplePair(target.title,target.artist))){
                        error="libraryChanged";return;
                    }
                    album=local??target;
                    if(!desired && album.storeAlbum==0 && album.firstSong==0 && String.IsNullOrWhiteSpace(album.cloudId)){
                        error="localOnly";return;
                    }
                    var pair=MusicCatalog.ApplePair(album.title,album.artist);
                    var matches=storeAlbums.Values.Where(a=>MusicCatalog.ApplePair(a.title,a.artist)==pair).Take(2).ToArray();
                    if(matches.Length>1 || (matches.Length==1 && album.storeAlbum>0 && matches[0].storeAlbum>0 &&
                        matches[0].storeAlbum!=album.storeAlbum)){error="ambiguous";return;}
                    error="appleAction";
                    var deadline=DateTime.UtcNow.AddSeconds(16);
                    if(stale())return;
                    action=await Task.Run(()=>MusicClient.ChangeLibraryAlbum(album,true,desired,local!=null,()=>stale()||DateTime.UtcNow>deadline));
                }finally{transportCommands.Release();}
                if(stale() || action==MusicClient.LibraryAction.Failed)return;
                // A dialog that predates this request may belong to a different
                // album. Surface it, but never retry the deletion automatically.
                bool blocked=action==MusicClient.LibraryAction.PendingDialog;
                bool prompted=blocked || action==MusicClient.LibraryAction.NeedsConfirmation;
                if(prompted){
                    var hwnd=await Task.Run(()=>MusicClient.ApprovalWindow());
                    if(stale())return;
                    await WaitForAppleApproval(blocked?0:serial,hwnd,true,stale);
                    if(stale())return;
                    if(blocked){error="approvalBlocked";await FreshLibrary(stale);return;}
                    elapsed.Restart();
                }
                error="libraryUnconfirmed";
                // Only a successful, post-command database read can acknowledge
                // a change. Never infer removal from a read failure or a star.
                bool submitted=action==MusicClient.LibraryAction.RemovalSubmitted;
                long observed=librarySnapshot, refreshAt=(prompted || submitted)?0:elapsed.ElapsedMilliseconds+2300;
                // A delayed WinUI popup can appear after Invoke returned.
                int lateChecks=desired || prompted?0:3;
                while(!stale()){
                    if(lateChecks>0){
                        lateChecks--;
                        var hwnd=await Task.Run(()=>MusicClient.ApprovalWindow());
                        if(stale())return;
                        if(hwnd!=IntPtr.Zero){
                            await WaitForAppleApproval(serial,hwnd,true,stale);
                            if(stale())return;
                            lateChecks=0;prompted=true;elapsed.Restart();refreshAt=0;
                        }
                    }
                    bool last=elapsed.ElapsedMilliseconds>=(prompted?20000:41000);
                    if(last || elapsed.ElapsedMilliseconds>=refreshAt){
                        await FreshLibrary(stale);
                        refreshAt=elapsed.ElapsedMilliseconds+4800;
                    }else await Reload(false);
                    if(stale())return;
                    if(observed!=librarySnapshot){
                        observed=librarySnapshot;
                        Album latest;
                        if(!MusicCatalog.TryResolveAppleMembership(albums,album,out latest)){error="ambiguous";return;}
                        if((latest!=null)==desired){
                            saved=desired;
                            if(!desired && albumQueueId==album.id)albumQueueId=null;
                            return;
                        }
                    }
                    if(last)return;
                    await Task.Delay(550);
                }
            }else if(IsDirect(provider)){
                bool qq=provider=="qqweb",ne=provider=="netease";
                if(!Regex.IsMatch(id,qq?@"\Aqq-[a-zA-Z0-9]{5,32}\z":ne?@"\Ane-[1-9][0-9]{0,17}\z":@"\Akg-[1-9][0-9]{0,17}\z"))return;
                string key=id.Substring(3);
                if(ne){
                    if(listener<=0){error="login";return;}
                    error="unconfirmed";
                    saved=await SetNetAlbum(long.Parse(key,System.Globalization.CultureInfo.InvariantCulture),desired,listener,stale);
                    if(saved.HasValue && !stale())++listRequest;
                    return;
                }
                string url=SiteHome(provider)+(qq?"n/ryqq_v2/albumDetail/"+key:"album/"+key+".html");
                var deadline=DateTime.UtcNow.AddSeconds(19);
                using(var page=await MusicPage(provider,url,generation)){
                    if(stale())return;
                    var core=page.CoreWebView2;
                    if(!await FavoriteAccount(core,provider)){error="login";return;}
                    var before=await ReadAlbumAction(core,provider,key,stale);
                    if(stale() || (before!="yes" && before!="no"))return;
                    if((before=="yes")==desired){saved=desired;return;}
                    if(!await FavoriteAccount(core,provider)){error="login";return;}
                    if(stale() || DateTime.UtcNow>=deadline)return;
                    var change=await AlbumAction(core,provider,key,desired?"add":"remove");
                    if(change!="clicked")return;
                    error="unconfirmed";
                    await Task.Delay(1350);
                    if(stale())return;
                }
                // Reload the official album in the same profile to verify persistence.
                using(var check=await MusicPage(provider,url,generation)){
                    if(stale())return;
                    var core=check.CoreWebView2;
                    if(!await FavoriteAccount(core,provider))return;
                    var after=await ReadAlbumAction(core,provider,key,stale);
                    if(after==(desired?"yes":"no"))saved=desired;
                }
            }
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);error=provider=="apple"?"libraryUnconfirmed":"unconfirmed";}
        finally{
            if(pendingKey!=null)pendingAppleAlbums.Remove(pendingKey);
            if(provider!="apple")changingAlbum=false;
            if(!stale()){
                Post(new {type="albumSaved",serial,provider,saved,error});
            }
            else if(!IsDisposed && !Disposing && provider==source && revision==sourceRevision)
                Post(new {type="albumSaved",serial,provider,error="login"});
        }
    }
    async Task<bool> FavoriteAccount(CoreWebView2 core,string provider){
        return AllowedSite(provider,core.Source,false) && await ProfileState(core)=="member";
    }
    async Task<string> ReadAlbumAction(CoreWebView2 core,string provider,string key,Func<bool> stale){
        for(int n=0;n<7 && !stale();n++){
            var state=await AlbumAction(core,provider,key,"read");
            if(state=="yes"||state=="no")return state;
            await Task.Delay(250);
        }
        return "";
    }
    async Task<string> AlbumAction(CoreWebView2 c,string provider,string key,string action){
        if(!AllowedSite(provider,c.Source,false))return "";
        string code=@"((id,action)=>{
          let el;
          if(location.hostname==='y.qq.com'){
            if(!['/n/ryqq/albumDetail/'+id,'/n/ryqq_v2/albumDetail/'+id].includes(location.pathname.replace(/\/$/,'')))return '';
            const options=[...document.querySelectorAll('.data__actions a.mod_btn,.data__actions button.mod_btn')].filter(a=>
                a.offsetWidth && !a.closest('.songlist__item') && /^(收藏|已收藏|取消收藏)(\s*[(（].*?[)）])?$/.test(a.innerText.trim()));
            if(options.length!==1)return '';
            el=options[0];
          }else if(['www.kugou.com','kugou.com'].includes(location.hostname)){
            if(!/^\/album\/(?:info\/[a-z0-9]+|[0-9]+\.html)\/?$/i.test(location.pathname))return '';
            const options=[...document.querySelectorAll('a,button,[role=button]')].filter(a=>{
              if(!a.offsetWidth||a.closest('tr,li,.songlist__item,.song_item,[data-hash]'))return false;
              const box=a.closest('[data-album-id],[data-albumid]');
              return box && (box.dataset.albumId||box.dataset.albumid)===id &&
                /^(收藏专辑|已收藏专辑|取消收藏专辑)$/.test(a.innerText.trim());
            });
            if(options.length!==1)return '';
            el=options[0];
          }
          if(!el || !el.offsetWidth || el.matches('[aria-disabled=true],.disabled,.u-btni-dis'))return '';
          const label=el.innerText.trim().replace(/\s*[(（].*?[)）]$/,'').trim().replace(/专辑$/,'');
          let current=['已收藏','取消收藏'].includes(label)?'yes':label==='收藏'?'no':'';
          if(!current || action==='read')return current;
          if(current!==(action==='add'?'no':'yes'))return '';
          el.click();return 'clicked';
        })("+json.Serialize(key)+","+json.Serialize(action)+")";
        return json.Deserialize<string>(await c.ExecuteScriptAsync(code));
    }
}
#endif
