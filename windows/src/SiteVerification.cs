#if !LOCAL_FILES
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;

internal sealed partial class Shelf {
    // Isolated profile and double-muted audio. A rendered cover is not a
    // successful play: require a moving clock, pause, seek, and resume.
    async Task<int> VerifyQQPlayback(){
        var core=view.CoreWebView2;
        core.IsMuted=true;
        if(!core.IsMuted)throw new InvalidOperationException();
        await core.ExecuteScriptAsync(@"driveSoundEnabled=false;localStorage.setItem('qqweb.useSite','1')");
        if(source!="qqweb")SelectSource("qqweb");
        await Task.Delay(150);
        ++listRequest;
        string id="003gb4FO0Ztxuj";
        var results=await MusicCatalog.Search("qqweb","Come And Get Your Love",CancellationToken.None);
        var sample=results.First(t=>t.id==id);
        var resolved=await MusicCatalog.QQSource(sample,(body,token)=>ProfileRequest<Dictionary<string,object>>("qqweb",body,token),CancellationToken.None);
        if(resolved.urls.Length==0)throw new InvalidDataException("No playable sample");
        var member=await MusicCatalog.QQSource(new MusicCatalog.Track{id="003sU7co0K8jlX"},
            (body,token)=>ProfileRequest<Dictionary<string,object>>("qqweb",body,token),CancellationToken.None);
        if(!member.subscription && member.urls.Length==0)throw new InvalidDataException("Missing access feedback");
        await core.ExecuteScriptAsync(@"query.value='Come And Get Your Love';window.catalogPlayer.submit(true)");
        for(int i=0;i<80 && !hits.Any(t=>t.id==id);i++)await Task.Delay(100);
        var started=await core.ExecuteScriptAsync(@"(()=>{
            const a=all.find(g=>g.tracks.some(t=>t.id==='003gb4FO0Ztxuj'));
            if(!a||!window.catalogPlayer.site)return false;
            startPlay(a,a.tracks.findIndex(t=>t.id==='003gb4FO0Ztxuj'));return true;
        })()");
        if(started!="true")throw new InvalidOperationException("Sample was not selected");
        for(int i=0;i<110;i++){
            await Task.Delay(160);
            if(await core.ExecuteScriptAsync("media.playing && !pendingPlay && media.trackId==='003gb4FO0Ztxuj' && window.catalogPlayer.time>0.45")=="true")break;
        }
        if(await core.ExecuteScriptAsync("media.playing && window.catalogPlayer.time>0.45")!="true" || siteSong!=null)
            throw new InvalidOperationException("No moving audio clock "+await core.ExecuteScriptAsync("$('status').textContent.slice(0,70)"));
        await core.ExecuteScriptAsync("window.catalogPlayer.command('toggle')");
        await Task.Delay(300);
        if(await core.ExecuteScriptAsync("media.paused")!="true")throw new InvalidDataException("Pause failed");
        for(int i=0;i<40 && await core.ExecuteScriptAsync("window.catalogPlayer.lyrics.lines.length>2")!="true";i++)await Task.Delay(100);
        int lines=json.Deserialize<int>(await core.ExecuteScriptAsync("window.catalogPlayer.lyrics.lines.length"));
        if(lines<5)throw new InvalidDataException("No synchronized lyrics");
        await core.ExecuteScriptAsync("window.catalogPlayer.command('miniSeek:'+window.catalogPlayer.lyrics.key+':4')");
        await Task.Delay(450);
        double position=json.Deserialize<double>(await core.ExecuteScriptAsync("window.catalogPlayer.time"));
        if(position<2 || await core.ExecuteScriptAsync("window.catalogPlayer.lyrics.first>=4")!="true")
            throw new InvalidDataException("Lyric seek failed");
        await core.ExecuteScriptAsync("window.catalogPlayer.command('resume')");
        for(int n=0;n<40;n++){
            await Task.Delay(150);
            if(json.Deserialize<double>(await core.ExecuteScriptAsync("window.catalogPlayer.time"))>position+0.4)break;
        }
        if(json.Deserialize<double>(await core.ExecuteScriptAsync("window.catalogPlayer.time"))<=position+0.4)
            throw new InvalidDataException("Resume failed");
        // A restricted selection must stop the previous song and dismiss
        // the pending state without opening a website or substituting audio.
        if(member.subscription){
            var denied=new MusicCatalog.Track{id="003sU7co0K8jlX",albumId="qq-test",title="Restricted",artist="",duration=208,locked=true};
            imported=new[]{denied};
            await core.ExecuteScriptAsync(@"(()=>{
                const a={id:'qq-test',title:'Restricted',artist:'',tracks:[{id:'003sU7co0K8jlX',title:'Restricted',locked:true}]};
                all.push(a);startPlay(a,0);
            })()");
            for(int n=0;n<70 && await core.ExecuteScriptAsync("!!pendingPlay")=="true";n++)await Task.Delay(150);
            if(await core.ExecuteScriptAsync("!media.playing && !pendingPlay && $('status').textContent===ui.qqImport.subscription")!="true" || siteSong!=null)
                throw new InvalidDataException("Restricted track feedback failed");
        }else await core.ExecuteScriptAsync("window.catalogPlayer.command('toggle')");
        return lines;
    }
    async Task VerifyProviderChoice(string provider,string button){
        var core=view.CoreWebView2;
        string previous=source;
        var opened=await core.ExecuteScriptAsync(@"(()=>{
            if($('accountEntry') || $('signIn') || $('providerChoice').open)return false;
            $('playerButton').click();
            const item=playerMenu.querySelector('[data-player='+"+json.Serialize(provider)+@"+']');
            if(!item || !item.offsetWidth)return false;
            item.click();return $('providerChoice').open;
        })()");
        if(button==null){
            await Task.Delay(240);
            if(opened!="false" || source!=provider || siteForm!=null)throw new InvalidOperationException("Desktop source prompted for login");
            return;
        }
        await Task.Delay(230);
        if(opened!="true" || source!=previous || siteForm!=null)throw new InvalidOperationException("Unexpected change before choice");
        var centered=await core.ExecuteScriptAsync(@"(()=>{
            const r=$('providerChoice').getBoundingClientRect(),m=shelfSurface.getBoundingClientRect();
            return Math.abs(r.x+r.width/2-m.x-m.width/2)<2 && r.top>=m.top && r.bottom<=m.bottom &&
              ['providerLogin','providerGuest','providerCancel'].every(id=>{
                const b=$(id),box=b.getBoundingClientRect();
                return box.width && b.contains(document.elementFromPoint(box.x+box.width/2,box.y+box.height/2));
              });
        })()");
        if(centered!="true")throw new InvalidOperationException("Login choice misplaced");
        if(button=="providerCancel" && Environment.GetEnvironmentVariable("SHELF_PREVIEW_LOGIN")=="1"){
            using(var fs=File.Create(Path.Combine(profile,"login-choice.png")))
                await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png,fs);
        }
        await PullControl(button,0);
        bool login=button=="providerLogin",cancel=button=="providerCancel";
        if(source!=(cancel?previous:provider) || await core.ExecuteScriptAsync("$('providerChoice').open")!="false"
           || (!cancel && await core.ExecuteScriptAsync("window.catalogPlayer.site")!=(login?"true":"false"))
           || (!login && siteForm!=null))throw new InvalidOperationException("Failed choice: "+button);
    }

    // Public pages only. Muted, separate test profiles, no account data.
    async Task<bool> VerifySites(){
        var reports=new List<object>();
        bool pass=true,qqPlayed=false;
        foreach(string provider in new[]{"netease","qqweb","kgweb"}){
            string cover=null,lyrics=null,url=null,target=null,login=null,track=null,problem=null;
            int count=0,images=0,lines=0;
            try{
                var token=CancellationToken.None;
                await view.CoreWebView2.ExecuteScriptAsync("localStorage.removeItem('"+provider+".useSite')");
                if(provider=="netease"){
                    await VerifyProviderChoice(provider,"providerCancel");
                    await VerifyProviderChoice(provider,"providerGuest");
                }
                await VerifyProviderChoice(provider,"providerLogin");
                for(int i=0;i<65 && siteView==null;i++)await Task.Delay(120);
                if(siteView==null || AllowedSite(provider,"https://music.163.com.invalid",true))throw new InvalidOperationException();
                if(provider=="netease"){
                    var guest=await CloudRequest<AccountReply>("nuser/account/get?client=web",token);
                    if(guest==null || guest.code!=200 || guest.profile!=null)throw new InvalidDataException("Guest profile check failed");
                    var list=await CloudRequest<NetEase.Response>("v6/playlist/detail?id=3778678&n=10",token);
                    if(list==null || list.playlist==null || list.playlist.tracks==null)throw new InvalidDataException("List check failed");
                    await AccountStream(1476431,token);
                    var songs=await NetEase.Search("Imagine",token);
                    count=songs.Length;
                    var song=songs.First();
                    target=SiteSong(provider,song.id.ToString(),null);
                    cover=NetEase.MediaUrl(song.al.picUrl);
                    lyrics=await NetEase.Lyrics(song.id,token);
                    url=await NetEase.Stream(song.id,token);
                }else{
                    using(var session=await MusicPage(provider,ProfileAddress(provider),libraryGeneration)){
                        if(await ProfileState(session.CoreWebView2)!="guest")throw new InvalidDataException("Guest session check failed");
                    }
                    var songs=await MusicCatalog.Search(provider,"Imagine",token);
                    count=songs.Length;
                    var song=songs.First();
                    target=SiteSong(provider,song.id,song.artist+" "+song.title);
                    cover=song.art ?? await MusicCatalog.Cover(song,token);
                    lyrics=await MusicCatalog.Lyrics(provider,song,token);
                    url=await MusicCatalog.Stream(provider,song,token);
                }
                await Task.Delay(3200);
                login=await siteView.CoreWebView2.ExecuteScriptAsync(@"(()=>({host:location.hostname,dialog:/扫码登录|扫码安全登录|扫描二维码|扫码登陆|二维码登录|密码登录|帐号登录|账号登录|手机号登录|微信扫码|QQ登录/.test(document.body.innerText),frames:[...document.querySelectorAll('iframe')].filter(f=>f.offsetHeight>100&&f.offsetWidth>100).map(f=>{try{return new URL(f.src).hostname}catch{return ''}})}))()");
                var shelf=view.CoreWebView2;
                await shelf.ExecuteScriptAsync("query.value='Imagine';window.catalogPlayer.submit(true)");
                for(int n=0;n<60;n++){
                    await Task.Delay(150);
                    images=json.Deserialize<int>(await shelf.ExecuteScriptAsync("[...covers.querySelectorAll('img')].filter(i=>i.naturalWidth>0).length"));
                    if(images>0 && await shelf.ExecuteScriptAsync("all.length>0 && all[0].tracks?.length>0")== "true")break;
                }
                if(images==0)throw new InvalidDataException("No visible artwork");
                if(provider=="qqweb"){
                    lines=await VerifyQQPlayback();
                    qqPlayed=lines>0;
                    track="Direct audio";
                }else{
                await shelf.ExecuteScriptAsync("window.catalogPlayer.command('open:1:'+all[0].id+':0')");
                for(int i=0;i<60 && siteSong==null;i++)await Task.Delay(100);
                await Task.Delay(4200);
                lines=json.Deserialize<int>(await shelf.ExecuteScriptAsync("window.catalogPlayer.lyrics.lines.length"));
                if(lines==0 || target!=siteSong)throw new InvalidDataException("Song selection or lyric mismatch");
                track=await siteView.CoreWebView2.ExecuteScriptAsync(@"(()=>{const probe=d=>({title:d.title.slice(0,65),song:/imagine/i.test(d.body.innerText),controls:[...d.querySelectorAll('a,button,i,span')].filter(b=>b.offsetWidth && (/^播放(歌曲|全部)?$/.test(b.innerText.trim()) || b.title==='播放')).slice(0,5).map(b=>[b.tagName,b.className]),media:d.querySelectorAll('audio,video').length});
                  return [location.pathname,probe(document),[...document.links].filter(a=>/imagine/i.test(a.innerText)).slice(0,3).map(a=>[a.pathname,a.innerText.slice(0,48)]),document.querySelector('#g_iframe')?.contentDocument?probe(document.querySelector('#g_iframe').contentDocument):null]})()");
                }
            }catch(Exception e){problem=e.GetType().Name+" "+e.Message.Split('\n')[0].Substring(0,Math.Min(100,e.Message.Split('\n')[0].Length));}
            bool match=provider=="qqweb"?qqPlayed:SiteTrackPage();
            reports.Add(new{provider,count,images,lines,cover=!String.IsNullOrEmpty(cover),lyrics=(lyrics??"").Length,guestUrl=url!=null,login,track,match,problem});
            pass &= count>0 && match && problem==null && !String.IsNullOrEmpty(cover) && !String.IsNullOrEmpty(lyrics)
                && (login.Contains("\"dialog\":true") || login.Contains("login-user.kugou.com"));
            StopSite();
            File.WriteAllText(Path.Combine(profile,"site-check.json"),json.Serialize(reports));
        }
        if(installedPlayers.Contains("apple"))await VerifyProviderChoice("apple",null);
        // Restore a saved preference. No chooser during verification, and no
        // auto-opening the provider when the isolated guest session expires.
        var core=view.CoreWebView2;
        var skipped=await core.ExecuteScriptAsync(@"(()=>{
            localStorage.setItem('netease.useSite','1');
            $('playerButton').click();playerMenu.querySelector('[data-player=netease]').click();
            return !$('providerChoice').open;
        })()");
        for(int i=0;i<100 && await core.ExecuteScriptAsync("$('providerChoice').open")!="true";i++)await Task.Delay(100);
        pass &= skipped=="true" && source=="netease" && siteForm==null &&
            await core.ExecuteScriptAsync("$('providerChoice').open && !window.catalogPlayer.site")=="true";
        await core.ExecuteScriptAsync("$('providerChoice').close()");
        return pass;
    }
}
#endif
