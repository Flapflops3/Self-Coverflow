#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static partial class MusicCatalog {
    internal sealed class Singer {
        public string key,name;
    }
    internal sealed class Page {
        public Singer[] artists=new Singer[0];
        public object[] albums=new object[0];
        internal Track[] songs=new Track[0];
        internal string[] discIds=new string[0];
        internal Dictionary<string,Album> apple=new Dictionary<string,Album>();
        internal NetEase.Song[] net=new NetEase.Song[0];
    }
    static string Line(string text,string term){
        if(String.IsNullOrEmpty(text))return "";
        foreach(var line in WebUtility.HtmlDecode(Regex.Replace(text,@"</?(?:em|b)>|\[[\d:.]+\]","",RegexOptions.IgnoreCase)).Split('\n')){
            int start=line.IndexOf(term,StringComparison.OrdinalIgnoreCase);
            if(start<0)continue;
            string part=line.Substring(Math.Max(0,start-14)).Trim();
            return part.Length>64?part.Substring(0,64):part;
        }
        return "";
    }
    static async Task<T[]> Optional<T>(Task<T[]> call,CancellationToken token){
        try{return await call.ConfigureAwait(false);}
        catch(Exception){token.ThrowIfCancellationRequested();return new T[0];}
    }
    static async Task<Singer[]> Singers(string provider,string term,CancellationToken token){
        if(provider=="netease"){
            var data=await NetEase.Read("cloudsearch/pc?type=100&limit=5&offset=0&s="+Encode(term),token);
            return (data.result==null || data.result.artists==null?new NetEase.Item[0]:data.result.artists)
                .Where(x=>x.id>0).Select(x=>new Singer{key=x.id.ToString(CultureInfo.InvariantCulture),name=x.name}).ToArray();
        }
        var reply=await Read("https://c.y.qq.com/soso/fcgi-bin/client_search_cp?format=json&p=1&n=5&t=9&w="+Encode(term),token);
        return Items(Child(Child(reply,"data"),"singer"),"list").Select(x=>new Singer{key=Str(x,"singerMID"),name=Label(x,"singerName")}).ToArray();
    }
    static async Task<NetEase.Song[]> LineSongs(string term,CancellationToken token){
        var reply=await NetEase.Read("cloudsearch/pc?type=1006&limit=12&offset=0&s="+Encode(term),token);
        return reply.result==null?new NetEase.Song[0]:reply.result.songs ?? new NetEase.Song[0];
    }
    static async Task<Track[]> QQLines(string term,CancellationToken token){
        var r=await Read("https://c.y.qq.com/soso/fcgi-bin/client_search_cp?format=json&p=1&n=12&t=7&w="+Encode(term),token);
        var tracks=new List<Track>();
        foreach(var row in Items(Child(Child(r,"data"),"lyric"),"list")){
            var t=QQTrack(row,true);
            if(t==null)continue;
            t.snippet=Line(Str(row,"lyric"),term);
            if(t.snippet.Length>0)tracks.Add(t);
        }
        return DistinctTracks(tracks);
    }
    static async Task CheckLine(Track song,string term,CancellationToken token){
        try{
            using(var wait=CancellationTokenSource.CreateLinkedTokenSource(token)){
                wait.CancelAfter(1100);
                song.snippet=Line(await Lyrics("kgweb",song,wait.Token),term);
            }
        }catch(Exception){token.ThrowIfCancellationRequested();}
    }
    static object[] Groups(Track[] tracks){
        return tracks.GroupBy(t=>t.albumId).Select(g=>{
            var first=g.First();
            return (object)new {id=g.Key,title=String.IsNullOrEmpty(first.album)?first.title:first.album,artist=first.artist,localArtwork=g.Select(s=>s.art).FirstOrDefault(url=>!String.IsNullOrWhiteSpace(url)) ?? "",
                tracks=g.Select(t=>new {t.id,t.title,t.artist,t.duration,t.locked,t.snippet}).ToArray()};
        }).ToArray();
    }
    internal static async Task<Page> Find(string provider,string term,CancellationToken token){
        var page=new Page();
        var artists=provider=="kgweb"?null:Optional(Singers(provider,term,token),token);
        if(provider=="netease"){
            var lyrics=term.Length<2?null:Optional(LineSongs(term,token),token);
            var songs=await Optional(NetEase.Search(term,token),token);
            var extra=lyrics==null?new NetEase.Song[0]:await lyrics;
            foreach(var t in extra)t.snippet=Line(String.Join("\n",t.lyrics ?? new string[0]),term);
            page.net=songs.Concat(extra.Where(x=>!String.IsNullOrEmpty(x.snippet))).Where(s=>s.al!=null && s.al.id>0 && s.id>0)
                .GroupBy(s=>s.id).Select(g=>g.Last()).ToArray();
            page.albums=NetEase.Albums(page.net);
        }else{
            var lyrics=provider=="qqweb" && term.Length>=2?Optional(QQLines(term,token),token):null;
            var songs=provider=="kgweb"?await Search(provider,term,token):await Optional(Search(provider,term,token),token);
            var extra=lyrics==null?new Track[0]:await lyrics;
            page.songs=songs.Concat(extra).GroupBy(t=>t.id).Select(g=>g.Last()).ToArray();
            if(provider=="kgweb"){
                // KuGou includes lyric hits in song search. Only label verified lines.
                if(term.Length>=3 && songs.Length>0 && !songs.Take(3).Any(t=>
                    (t.title+" "+t.artist+" "+t.album).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))
                    await Task.WhenAll(songs.Take(2).Select(t=>CheckLine(t,term,token)));
                page.artists=songs.SelectMany(s=>s.singers).Select(s=>new Singer{key=Str(s,"id"),name=Label(s,"name")}).ToArray();
            }
            page.albums=Groups(page.songs);
        }
        if(artists!=null)page.artists=await artists;
        page.artists=page.artists.Where(s=>!String.IsNullOrEmpty(s.name) && ValidKey(provider,s.key) &&
            s.name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).GroupBy(a=>a.key).Select(g=>g.First()).Take(4).ToArray();
        return page;
    }
    static bool ValidKey(string provider,string key){
        return Regex.IsMatch(key,provider=="qqweb"?@"\A[a-zA-Z0-9]{5,32}\z":@"\A[1-9]\d{0,17}\z");
    }
    internal static async Task<Page> Discs(string provider,string key,CancellationToken token){
        if(!ValidKey(provider,key))throw new InvalidDataException();
        var list=new List<object>();
        var seen=new HashSet<string>();
        const int count=50;
        for(int offset=0;offset<1500;){
            int before=list.Count;
            if(provider=="netease"){
                var r=await NetEase.Read("artist/albums/"+key+"?limit="+count+"&offset="+offset,token);
                foreach(var row in r.hotAlbums ?? new NetEase.Item[0]){
                    offset++;
                    string id=row.id.ToString(CultureInfo.InvariantCulture);
                    if(row.id<=0 || !seen.Add(id))continue;
                    var url=NetEase.MediaUrl(row.picUrl);
                    list.Add(new {id="ne-"+id,discKey=id,title=row.name,localArtwork=url==null?"":url.Split('?')[0]+"?param=360y360"});
                }
                if(!r.more)break;
            }else{
                bool qq=provider=="qqweb";
                var url=qq?"https://c.y.qq.com/v8/fcg-bin/fcg_v8_singer_album.fcg?format=json&singermid="+key+"&num="+count+"&order=time&begin="+offset:
                    "https://mobiles.kugou.com/api/v3/singer/album?singerid="+key+"&pagesize="+count+"&page="+(offset/count+1);
                var reply=await Read(url,token);
                var data=Child(reply,"data");
                if(data==null)throw new InvalidDataException();
                foreach(var row in Items(data,qq?"list":"info")){
                    offset++;
                    string id=Str(row,qq?"albumMID":"albumid");
                    if(!ValidKey(provider,id) || !seen.Add(id))continue;
                    string art=qq?"https://y.gtimg.cn/music/photo_new/T002R300x300M000"+id+".jpg":
                        Secure(Str(row,"imgurl").Replace("{size}","400"),"imge.kugou.com","imge.kgimg.com");
                    list.Add(new {id=(qq?"qq-":"kg-")+id,discKey=id,title=Label(row,qq?"albumName":"albumname"),localArtwork=art ?? ""});
                }
                if(offset>=Num(data,"total"))break;
            }
            if(before==list.Count)break;
        }
        return new Page{albums=list.ToArray(),discIds=seen.ToArray()};
    }
    internal static async Task<Page> DiscTracks(string provider,string key,CancellationToken token){
        if(!ValidKey(provider,key))throw new InvalidDataException();
        var page=new Page();
        if(provider=="netease"){
            long id=Int64.Parse(key,CultureInfo.InvariantCulture);
            page.net=(await NetEase.Load("album",id,token)).Where(s=>s.al!=null && s.al.id==id && s.id>0).ToArray();
            page.albums=NetEase.Albums(page.net);
            return page;
        }
        if(provider=="qqweb")page.songs=await Collection("album",key,token);
        else{
            var songs=new List<Track>();
            for(int n=1;n<=20;n++){
                var r=await Read("https://mobiles.kugou.com/api/v3/album/song?albumid="+key+"&pagesize=50&page="+n,token);
                var d=Child(r,"data");
                var rows=Items(d,"info").ToArray();
                foreach(var row in rows){
                    string hash=Str(row,"hash");
                    if(!Regex.IsMatch(hash,"^[a-fA-F0-9]{32}$") || Str(row,"album_id")!=key)continue;
                    var fields=Label(row,"filename").Split(new[]{" - "},2,StringSplitOptions.None);
                    songs.Add(new Track{id=hash.ToUpperInvariant(),albumId="kg-"+key,title=fields.Last(),artist=fields.Length>1?fields[0]:"",
                        locked=Num(row,"privilege")==10,duration=Num(row,"duration")});
                }
                if(rows.Length==0 || n*50>=Num(d,"total"))break;
            }
            page.songs=DistinctTracks(songs);
        }
        page.albums=Groups(page.songs);
        return page;
    }
}

internal sealed partial class Shelf {
    // Previews cannot replace IDs authorized for the playing queue or the committed shelf.
    CancellationTokenSource lookupCall,discCall;
    MusicCatalog.Page preview;
    Dictionary<string,Album> storeAlbums=new Dictionary<string,Album>();
    int previewId;
    void CancelLookup(){
        if(lookupCall!=null)lookupCall.Cancel();
        if(discCall!=null)discCall.Cancel();
        StopArt(ref appleArt);
        preview=null;storeAlbums.Clear();resultArt.Clear();
    }
    async Task LookupCommand(string cmd){
        var p=cmd.Split(':');
        int serial;
        if(p.Length!=5 || p[1]!=source || !Int32.TryParse(p[3],out serial) || p[4].Length>1200)return;
        string provider=source,kind=p[2];
        string catalog=provider=="qq"?"qqweb":provider=="cloudmusic"?"netease":provider=="kugou"?"kgweb":provider;
        if(catalog!="apple" && !IsDirect(catalog))return;
        if(kind=="libraryArt"){
            if(catalog=="apple")RequestLibraryArt(serial,Uri.UnescapeDataString(p[4]));
            else await RequestProviderArt(catalog,serial,Uri.UnescapeDataString(p[4]));
            return;
        }
        if(catalog=="apple" && kind=="art"){
            RequestAppleArt(serial,Uri.UnescapeDataString(p[4]));
            return;
        }
        if(kind=="use"){
            if(provider=="apple" && preview!=null && serial==previewId){
                storeAlbums=preview.apple;
                BeginAppleArt(serial,preview);
            }
            if(catalog!="apple" && preview!=null && serial==previewId)IndexLookupArt(catalog,preview,false);
            if(IsDirect(provider) && preview!=null && serial==previewId){
                netEaseResults=preview.net;hits=preview.songs;preview=null;
            }
            return;
        }
        if(kind=="cancel"){CancelLookup();return;}
        if(catalog=="apple" && kind=="abort"){
            if(lookupCall!=null)lookupCall.Cancel();
            return;
        }
        bool tracks=kind=="tracks";
        if(tracks?!IsDirect(provider):(kind!="find" && kind!="discs"))return;
        var previous=tracks?discCall:lookupCall;
        if(previous!=null)previous.Cancel();
        using(var op=new CancellationTokenSource()){
            if(tracks)discCall=op;else lookupCall=op;
            var token=op.Token;
            try{
                string value=Uri.UnescapeDataString(p[4]).Trim();
                if(value.Length==0 || value.Length>192)throw new InvalidDataException();
                var library=albums;
                var native=catalog=="apple" && kind=="find"?ClientResults(value,token):null;
                var page=await Task.Run(async ()=>{
                    if(catalog=="apple")return await MusicCatalog.AppleResults(kind,value,native,library,token);
                    if(tracks)return await MusicCatalog.DiscTracks(provider,value,token);
                    if(kind=="discs")return await MusicCatalog.Discs(catalog,value,token);
                    return await MusicCatalog.Find(catalog,value,token);
                },token);
                token.ThrowIfCancellationRequested();
                if(tracks){
                    IndexLookupArt(catalog,page,true);
                    if(page.net.Length>0)netEaseResults=netEaseResults.Concat(page.net).GroupBy(s=>s.id).Select(g=>g.First()).ToArray();
                    if(page.songs.Length>0)hits=hits.Concat(page.songs).GroupBy(s=>s.id).Select(g=>g.First()).ToArray();
                }else{preview=page;previewId=serial;}
                Post(new {type="lookup",provider,kind,serial,page.albums,page.artists});
            }catch(Exception){
                if(!token.IsCancellationRequested)Post(new {type="lookup",provider,kind,serial,error=true});
            }finally{
                if(tracks && discCall==op)discCall=null;
                if(lookupCall==op)lookupCall=null;
            }
        }
    }
}
#endif
