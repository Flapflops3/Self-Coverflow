#if !LOCAL_FILES
using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// First-party sign-in and playback stay in the provider's browser profile.
// Never expose the shelf bridge, local virtual hosts or the account session
// to each other. Only media clock values are returned to the shelf.
internal sealed partial class Shelf {
    Form siteForm;
    WebView2 siteView,playingPage;
    string siteProvider,siteSong;
    int siteSerial,siteGeneration;
    bool siteReading;
    readonly Timer siteClock=new Timer{Interval=240};
    static string SiteHome(string provider){
        switch(provider){
            case "netease":return "https://music.163.com/";
            case "qqweb":return "https://y.qq.com/";
            case "kgweb":return "https://www.kugou.com/";
            default:throw new ArgumentException();
        }
    }
    static string SiteName(string provider){
        return provider=="netease"?Edition.Text("网易云音乐","NetEase Cloud Music"):
            provider=="qqweb"?Edition.Text("QQ 音乐","QQ Music"):Edition.Text("酷狗音乐","KuGou Music");
    }
    static bool AllowedSite(string provider,string url,bool auth){
        Uri uri;
        if(!Uri.TryCreate(url,UriKind.Absolute,out uri) || uri.Scheme!="https" ||
           !uri.IsDefaultPort || uri.UserInfo.Length!=0)return false;
        string host=uri.IdnHost.ToLowerInvariant();
        if(host==new Uri(SiteHome(provider)).Host ||
           (provider=="kgweb" && host=="kugou.com"))return true;
        if(!auth)return false;
        return host=="open.weixin.qq.com" || host=="open.work.weixin.qq.com" ||
            host=="graph.qq.com" || host=="xui.ptlogin2.qq.com" || host=="ssl.ptlogin2.qq.com" ||
            host=="ui.ptlogin2.qq.com" || host=="oauth.ptlogin2.qq.com" || host=="connect.qq.com" ||
            (provider=="qqweb" && host=="graph.z.qq.com") ||
            (provider=="netease" && (host=="dl.reg.163.com" || host=="reg.163.com" || host=="passport.163.com")) ||
            (provider=="kgweb" && (host=="login.kugou.com" || host=="login-user.kugou.com" || host=="open.kugou.com"));
    }
    static string SiteSong(string provider,string id,string query){
        string home=SiteHome(provider);
        if(provider=="netease" && Regex.IsMatch(id,@"^[1-9]\d{0,18}$"))return home+"#/song?id="+id;
        if(provider=="qqweb" && Regex.IsMatch(id,"^[a-zA-Z0-9]{5,32}$"))return home+"n/ryqq_v2/songDetail/"+id;
        if(provider=="kgweb" && Regex.IsMatch(id,"^[a-fA-F0-9]{32}$") && !String.IsNullOrWhiteSpace(query))
            return home+"yy/html/search.html#searchType=song&searchKeyWord="+Uri.EscapeDataString(query);
        throw new InvalidDataException();
    }
    void StopSite(){
        siteGeneration++;
        siteClock.Stop();siteClock.Tick-=ReadSiteTime;
        var old=siteForm;
        siteForm=null;siteView=playingPage=null;siteSong=null;siteProvider=null;
        if(old!=null && !old.IsDisposed)old.Dispose();
    }
    async Task<WebView2> NewPage(Form form,CoreWebView2Environment env,string provider,bool popup){
        var browser=new WebView2{Dock=DockStyle.Fill};
        form.Controls.Add(browser);
        await browser.EnsureCoreWebView2Async(env);
        if(browser.IsDisposed || form.IsDisposed)throw new ObjectDisposedException("Player");
        var c=browser.CoreWebView2;
        int generation=siteGeneration;
        // A provider can launch its player in a new window. Only follow
        // audio from the provider's own origin, never a sign-in popup.
        c.IsDocumentPlayingAudioChanged+=delegate{
            if(siteGeneration==generation && siteSong!=null && c.IsDocumentPlayingAudio && AllowedSite(provider,c.Source,false))
                playingPage=browser;
        };
        form.FormClosed+=delegate{
            if(playingPage==browser){
                playingPage=null;
                if(popup && generation==siteGeneration)Post(new{type="siteTime",provider,serial=siteSerial,time=0,paused=true,ended=false});
            }
        };
        if(verify)c.IsMuted=true;
        c.Settings.IsWebMessageEnabled=false;
        c.Settings.AreHostObjectsAllowed=false;
        c.Settings.AreDevToolsEnabled=false;
        c.Settings.IsPasswordAutosaveEnabled=false;
        c.Settings.IsGeneralAutofillEnabled=false;
        c.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
        c.DownloadStarting+=(s,e)=>e.Cancel=true;
        c.NavigationStarting+=(s,e)=>{
            if(!AllowedSite(provider,e.Uri,true) && e.Uri!="about:blank"){e.Cancel=true;return;}
            Uri uri;
            if(Uri.TryCreate(e.Uri,UriKind.Absolute,out uri))form.Text=SiteName(provider)+"   ·   "+uri.IdnHost;
        };
        c.WindowCloseRequested+=(s,e)=>form.Close();
        c.NewWindowRequested+=async (s,e)=>{
            e.Handled=true;
            if(popup || (!AllowedSite(provider,e.Uri,true) && e.Uri!="about:blank"))return;
            var def=e.GetDeferral();
            Form dialog=null;
            try{
                dialog=SiteWindow(provider,true);
                dialog.Show(form);
                var page=await NewPage(dialog,env,provider,true);
                e.NewWindow=page.CoreWebView2;
            }catch(Exception){if(dialog!=null)dialog.Dispose();}
            finally{def.Complete();}
        };
        return browser;
    }
    Form SiteWindow(string provider,bool popup){
        var area=Screen.FromRectangle(ScreenBounds()).WorkingArea;
        int w=Math.Min(area.Width,(int)((popup?610:1080)*scale));
        int h=Math.Min(area.Height,(int)((popup?610:730)*scale));
        return new Form{Text=SiteName(provider),Icon=Icon,StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h),
            BackColor=Color.White,ShowInTaskbar=!popup};
    }
    async Task OpenSite(string provider,int serial,string target){
        if(provider!=source || !IsDirect(provider))return;
        if(target==null && siteForm!=null && siteProvider==provider && siteView!=null){
            siteForm.WindowState=FormWindowState.Normal;siteForm.Show();siteForm.Activate();
            if(AllowedSite(provider,siteView.CoreWebView2.Source,false))
                await PromptSignIn(siteView.CoreWebView2,provider,siteGeneration);
            return;
        }
        StopSite();
        int generation=siteGeneration;
        siteProvider=provider;siteSerial=serial;siteSong=target;
        var form=siteForm=SiteWindow(provider,false);
        form.FormClosed+=delegate{
            if(form!=siteForm)return;
            siteClock.Stop();siteClock.Tick-=ReadSiteTime;
            siteGeneration++;siteForm=null;siteView=playingPage=null;siteProvider=null;siteSong=null;
            if(!Disposing && !IsDisposed)Post(new{type="siteClosed",provider,serial});
        };
        if(verify){form.Opacity=0;form.ShowInTaskbar=false;}
        form.Show();
        try{
            var folder=Path.Combine(profile,verify?"VerifySites":"MusicSites",provider);
            var env=await CoreWebView2Environment.CreateAsync(null,folder);
            if(generation!=siteGeneration)return;
            var browser=await NewPage(form,env,provider,false);
            if(generation!=siteGeneration)return;
            siteView=browser;
            var c=browser.CoreWebView2;
            bool first=true;
            c.NavigationCompleted+=async (s,e)=>{
                if(generation!=siteGeneration || !first || !e.IsSuccess || !AllowedSite(provider,c.Source,false))return;
                first=false;
                if(target==null)await PromptSignIn(c,provider,generation);
            };
            c.Navigate(target??SiteHome(provider));
            if(target!=null){
                siteClock.Tick+=ReadSiteTime;siteClock.Start();
                Post(new{type="siteReady",serial,provider});
            }
        }catch(Exception){
            if(generation==siteGeneration){
                StopSite();
                Post(new{type="siteClosed",provider,serial});
                Notice(Edition.Text("无法打开官方播放器","Could not open the official player"));
            }
        }
    }
    async Task PromptSignIn(CoreWebView2 core,string provider,int generation){
        try{
            // Invoke the visible public entry, never interact with the login form.
            for(int i=0;i<12;i++){
                await Task.Delay(i==0?850:350);
                if(generation!=siteGeneration || !AllowedSite(provider,core.Source,false))return;
                var opened=await core.ExecuteScriptAsync(@"(()=>{const b=[...document.querySelectorAll('a,button,.cmhead1_d5._login')].find(b=>b.offsetWidth && /^登\s*录$/.test(b.textContent.trim()));if(!b)return false;b.click();return true})()");
                if(opened=="true")return;
            }
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
    }
    bool SiteTrackPage(){
        if(siteView==null || siteSong==null || siteView.IsDisposed)return false;
        if(playingPage!=null){
            if(!playingPage.IsDisposed && AllowedSite(siteProvider,playingPage.CoreWebView2.Source,false))return true;
            playingPage=null;
        }
        string url=siteView.CoreWebView2.Source;
        if(!AllowedSite(siteProvider,url,false))return false;
        return Uri.UnescapeDataString(url)==Uri.UnescapeDataString(siteSong) || url.StartsWith(siteSong+"&",StringComparison.Ordinal) ||
            url.StartsWith(siteSong+"?",StringComparison.Ordinal);
    }
    const string SelectMedia="const m=[...document.querySelectorAll('audio')].find(a=>!a.paused)||document.querySelector('audio');";
    async void ReadSiteTime(object sender,EventArgs args){
        if(siteReading || !SiteTrackPage())return;
        int version=siteGeneration;
        siteReading=true;
        try{
            var data=await (playingPage??siteView).CoreWebView2.ExecuteScriptAsync("(()=>{"+SelectMedia+"return m&&m.readyState>=1?[m.currentTime,m.paused?1:0,m.ended?1:0]:null})()");
            if(version!=siteGeneration || !SiteTrackPage() || data=="null")return;
            var values=json.Deserialize<double[]>(data);
            if(values!=null && values.Length==3)Post(new{type="siteTime",provider=siteProvider,serial=siteSerial,time=values[0],paused=values[1]!=0,ended=values[2]!=0});
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
        finally{siteReading=false;}
    }
    async Task SiteCommand(string cmd){
        if(!IsDirect(source))return;
        if(cmd=="site:login"){
            string provider=source;
            await OpenSite(provider,0,null);
            if(source==provider && siteForm!=null){
                if(provider=="netease")await RefreshCloudLists(true);
                else await RefreshWebLists(provider,true);
            }
            return;
        }
        if(cmd=="site:lists"){
            if(source=="netease")await RefreshCloudLists(false);
            else await RefreshWebLists(source,false);
            return;
        }
        if(cmd=="site:guest"){StopSite();CloseLibrary();return;}
        if(cmd=="site:stop"){StopSite();return;}
        var parts=cmd.Split(':');int serial;
        if(parts.Length!=3 || !int.TryParse(parts[1],out serial) || serial!=siteSerial || siteProvider!=source)return;
        if(!SiteTrackPage()){if(siteForm!=null)siteForm.Activate();return;}
        string action=parts[2],script;
        double time;
        if(action=="pause")script="m.pause()";
        else if(action=="resume")script="m.play().catch(()=>{})";
        else if(double.TryParse(action,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out time) && time>=0 && time<86400)
            script="m.currentTime="+time.ToString(CultureInfo.InvariantCulture);
        else return;
        var form=siteForm;
        try{
            var result=await (playingPage??siteView).CoreWebView2.ExecuteScriptAsync("(()=>{"+SelectMedia+"if(!m)return false;"+script+";return true})()");
            if(result!="true" && form==siteForm){form.WindowState=FormWindowState.Normal;form.Activate();}
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
    }
}
#endif
