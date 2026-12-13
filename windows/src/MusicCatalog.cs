#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Fields=System.Collections.Generic.Dictionary<string,object>;

// The shelf can select only returned tracks. Account playback is resolved in
// the provider profile, and only an approved media URL reaches the audio player.
internal static class MusicCatalog
{
    internal sealed class Track {
        public string id,title,artist,albumId,album,art;
        public int duration;
        public long number;
        public bool locked;
    }
    static readonly HttpClient client=new HttpClient(new HttpClientHandler {
        UseCookies=false,AllowAutoRedirect=false,
        SslProtocols=System.Security.Authentication.SslProtocols.Tls12,
        AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }){Timeout=TimeSpan.FromSeconds(9),MaxResponseContentBufferSize=4*1024*1024};
    static readonly string guest=(1000000000L+BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(),0)).ToString(CultureInfo.InvariantCulture);
    static MusicCatalog(){client.DefaultRequestHeaders.UserAgent.ParseAdd("SelfCoverflow/1.0");}
    static object Field(Fields d,string name){
        object value;
        return d!=null && d.TryGetValue(name,out value)?value:null;
    }
    static Fields Child(Fields d,string name){return Field(d,name) as Fields;}
    static IEnumerable<Fields> Items(Fields d,string name){return (Field(d,name) as object[] ?? new object[0]).OfType<Fields>();}
    static string Str(Fields d,string name){return Convert.ToString(Field(d,name),CultureInfo.InvariantCulture) ?? "";}
    static int Num(Fields d,string name,int fallback=0){int n;return int.TryParse(Str(d,name),out n)?n:fallback;}
    static string Label(Fields d,string name){
        return WebUtility.HtmlDecode(Regex.Replace(Str(d,name),"</?em>","",RegexOptions.IgnoreCase)).Trim();
    }
    static string Encode(string s){return Uri.EscapeDataString(s);}
    static async Task<Fields> Read(string url,CancellationToken token){
        using(var response=await client.GetAsync(url,token).ConfigureAwait(false)){
            response.EnsureSuccessStatusCode();
            var body=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new JavaScriptSerializer {MaxJsonLength=4*1024*1024}.DeserializeObject(body) as Fields;
        }
    }
    static string Secure(string value,params string[] hosts){
        Uri uri;
        if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || !uri.IsDefaultPort || uri.UserInfo.Length!=0 ||
           (uri.Scheme!="http" && uri.Scheme!="https") || !hosts.Contains(uri.Host,StringComparer.OrdinalIgnoreCase))return null;
        return new UriBuilder(uri){Scheme="https",Port=-1}.Uri.AbsoluteUri;
    }
    static async Task<Fields> QQ(string module,string method,object param,CancellationToken token){
        var payload=new {comm=new {ct=24,format="json"},req_0=new {module,method,param}};
        var reply=await Read("https://u.y.qq.com/cgi-bin/musicu.fcg?data="+Encode(new JavaScriptSerializer().Serialize(payload)),token).ConfigureAwait(false);
        var result=Child(reply,"req_0");
        if(Num(reply,"code",-1)!=0 || Num(result,"code",-1)!=0)return null;
        return Child(result,"data");
    }
    static async Task<Fields> KuGou(Track song,CancellationToken token){
        var info=await Read("https://m.kugou.com/app/i/getSongInfo.php?cmd=playInfo&hash="+song.id,token).ConfigureAwait(false);
        if(!String.Equals(Str(info,"hash"),song.id,StringComparison.OrdinalIgnoreCase))return null;
        return info;
    }
    static Track QQTrack(Fields s,bool legacy){
        string id=Str(s,legacy?"songmid":"mid"),album=legacy?Str(s,"albummid"):Str(Child(s,"album"),"mid");
        long number;
        if(!Regex.IsMatch(id,"^[a-zA-Z0-9]{5,32}$") || !long.TryParse(Str(s,legacy?"songid":"id"),out number))return null;
        bool hasAlbum=Regex.IsMatch(album,"^[a-zA-Z0-9]{5,32}$");
        return new Track{id=id,number=number,albumId="qq-"+(hasAlbum?album:"single-"+id),
            title=Label(s,legacy?"songname":"title"),album=legacy?Label(s,"albumname"):Label(Child(s,"album"),"name"),
            duration=Num(s,"interval"),artist=String.Join(", ",Items(s,"singer").Select(person=>Label(person,"name"))),
            locked=Num(Child(s,"pay"),legacy?"payplay":"pay_play",-1)!=0,
            art=hasAlbum?"https://y.gtimg.cn/music/photo_new/T002R300x300M000"+album+".jpg":""};
    }
    static Track[] DistinctTracks(IEnumerable<Track> songs){
        return songs.Where(t=>t!=null && t.title.Length>0 && t.duration>0).GroupBy(t=>t.id).Select(g=>g.First()).ToArray();
    }
    internal static async Task<Track[]> Collection(string kind,string id,CancellationToken token){
        long listId=0;
        bool album=kind=="album";
        if(album?!Regex.IsMatch(id,"^[a-zA-Z0-9]{5,32}$"):(!long.TryParse(id,out listId) || listId<=0))throw new InvalidDataException();
        var tracks=new List<Track>();
        const int size=50;
        for(int offset=0;offset<1000;){
            var page=album?
                await QQ("music.musichallAlbum.AlbumSongList","GetAlbumSongList",new {albumMid=id,begin=offset,num=size,order=2},token).ConfigureAwait(false):
                await QQ("music.srfDissInfo.DissInfo","CgiGetDiss",new {disstid=listId,dirid=0,song_begin=offset,song_num=size,onlysong=0},token).ConfigureAwait(false);
            if(page==null || Num(page,"code")!=0 || Num(page,"sac_forbid")!=0)throw new InvalidDataException();
            var items=Items(page,album?"songList":"songlist").ToArray();
            if(items.Length==0)break;
            tracks.AddRange(items.Select(item=>QQTrack(album?Child(item,"songInfo"):item,false)));
            offset+=items.Length;
            if(offset>=Num(page,album?"totalNum":"songlist_size"))break;
        }
        return DistinctTracks(tracks);
    }
    internal static async Task<Track[]> Search(string provider,string query,CancellationToken token){
        var tracks=new List<Track>();
        if(provider=="qqweb"){
            var result=await Read("https://c.y.qq.com/soso/fcgi-bin/client_search_cp?format=json&w="+Encode(query)+"&p=1&n=24",token).ConfigureAwait(false);
            if(Num(result,"code",-1)!=0)throw new InvalidDataException();
            tracks.AddRange(Items(Child(Child(result,"data"),"song"),"list").Select(song=>QQTrack(song,true)));
        }else if(provider=="kgweb"){
            var result=await Read("https://songsearch.kugou.com/song_search_v2?keyword="+Encode(query)+"&page=1&pagesize=12&platform=WebFilter&format=json",token).ConfigureAwait(false);
            if(Num(result,"status")!=1)throw new InvalidDataException();
            foreach(var song in Items(Child(result,"data"),"lists")){
                string id=Str(song,"FileHash"),album=Str(song,"AlbumID");
                if(!Regex.IsMatch(id,"^[a-fA-F0-9]{32}$"))continue;
                tracks.Add(new Track{id=id,albumId="kg-"+(Regex.IsMatch(album,"^[1-9][0-9]{0,18}$")?album:"single-"+id),
                    title=Label(song,"SongName"),album=Label(song,"AlbumName"),artist=Label(song,"SingerName"),
                    art=Secure(Str(song,"AlbumImage").Replace("{size}","400"),"imge.kugou.com","imge.kgimg.com"),
                    duration=Num(song,"Duration"),locked=Num(song,"Privilege")==10});
            }
        }
        return DistinctTracks(tracks);
    }
    internal static async Task<string> Cover(Track song,CancellationToken token){
        try{
            var info=await KuGou(song,token).ConfigureAwait(false);
            if("kg-"+Str(info,"albumid")!=song.albumId)return null;
            return Secure(Str(info,"album_img").Replace("{size}","400"),"imge.kugou.com","imge.kgimg.com");
        }catch(OperationCanceledException){if(token.IsCancellationRequested)throw;return null;}
        catch(Exception){return null;}
    }
    internal sealed class PlaySource {
        internal string[] urls=new string[0];
        internal bool subscription;
    }
    internal static async Task<PlaySource> QQSource(Track track,Func<string,CancellationToken,Task<Fields>> session,CancellationToken token){
        var detail=await QQ("music.pf_song_detail_svr","get_song_detail_yqq",new {song_mid=track.id},token);
        var song=Child(detail,"track_info");
        var file=Child(song,"file");
        string media=Str(file,"media_mid");
        if(Str(song,"mid")!=track.id || !Regex.IsMatch(media,"^[a-zA-Z0-9]{5,32}$"))throw new InvalidDataException("Incomplete track details");
        track.number=Num(song,"id");
        track.duration=Num(song,"interval");
        if(track.duration<=0)throw new InvalidDataException();
        bool mp3=Num(file,"size_128mp3")>0;
        var filename=(mp3?"M500":"C400")+track.id+media+(mp3?".mp3":".m4a");
        var request=new {comm=new{ct=24,cv=0,format="json"},req_0=new{module="music.vkey.GetVkey",method="UrlGetVkey",
            param=new{guid=guest,filename=new[]{filename},songmid=new[]{track.id},songtype=new[]{0},loginflag=session==null?0:1,platform="20"}}};
        string body=Encode(new JavaScriptSerializer().Serialize(request));
        token.ThrowIfCancellationRequested();
        // The authenticated callback must run on the WinForms UI thread.
        var response=session==null?await Read("https://u.y.qq.com/cgi-bin/musicu.fcg?data="+body,token):await session(body,token);
        var reply=Child(response,"req_0");
        if(Num(response,"code",-1)!=0 || Num(reply,"code",-1)!=0)throw new InvalidDataException("Playback request rejected");
        var data=Child(reply,"data");
        var item=Items(data,"midurlinfo").FirstOrDefault(t=>Str(t,"songmid")==track.id);
        if(item==null)throw new InvalidDataException("Missing recording in playback response");
        var path=Str(item,"purl");
        var result=new PlaySource();
        if(Num(item,"result",-1)!=0 || String.IsNullOrEmpty(path)){
            result.subscription=Num(Child(song,"pay"),"pay_play")==1;
            return result;
        }
        // QQ can canonicalize multiple song IDs onto the same media file.
        var canonical=(mp3?"M500":"C400")+media+(mp3?".mp3":".m4a");
        if(!path.StartsWith(filename+"?",StringComparison.Ordinal) && !path.StartsWith(canonical+"?",StringComparison.Ordinal))
            throw new InvalidDataException("Unexpected media file");
        result.urls=(Field(data,"sip") as object[] ?? new object[0]).OfType<string>()
            .Select(server=>Secure(server+path,"aqqmusic.tc.qq.com","sjy6.stream.qqmusic.qq.com","isure.stream.qqmusic.qq.com"))
            .Where(url=>url!=null).Distinct().ToArray();
        if(result.urls.Length==0)throw new InvalidDataException("No approved media host");
        return result;
    }
    internal static async Task<string> Stream(string provider,Track track,CancellationToken token){
        if(track.locked)return null;
        if(provider=="qqweb")return (await QQSource(track,null,token)).urls.FirstOrDefault();
        var info=await KuGou(track,token).ConfigureAwait(false);
        if(Num(info,"status")!=1 || Num(info,"pay_type",-1)!=0 || Num(info,"is_free_part")!=0 ||
           Math.Abs((double)Num(info,"timeLength")-track.duration)>3)return null;
        return Secure(Str(info,"url"),"sharefs.kugou.com");
    }
    static string Decode(string encoded){
        if(String.IsNullOrEmpty(encoded) || encoded.Length>174764)return "";
        return Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
    }
    internal static async Task<string> Lyrics(string provider,Track track,CancellationToken token){
        if(provider=="qqweb"){
            var result=await QQ("music.musichallSong.PlayLyricInfo","GetPlayLyricInfo",
                new {songID=track.number,songMID=track.id,trans=0,roma=0,qrc=0},token).ConfigureAwait(false);
            return Decode(Str(result,"lyric"));
        }
        long ms=track.duration*1000L;
        var found=await Read("https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&keyword="+
            Encode(track.artist+" - "+track.title)+"&duration="+ms+"&hash="+track.id,token).ConfigureAwait(false);
        var hit=Items(found,"candidates").FirstOrDefault(t=>Math.Abs(Num(t,"duration")-ms)<2500 &&
            String.Equals(Label(t,"singer"),track.artist,StringComparison.OrdinalIgnoreCase) &&
            Label(t,"song").Length>0 && track.title.IndexOf(Label(t,"song"),StringComparison.OrdinalIgnoreCase)>=0);
        if(hit==null)return "";
        var response=await Read("https://lyrics.kugou.com/download?ver=1&client=pc&id="+Encode(Str(hit,"id"))+
            "&accesskey="+Encode(Str(hit,"accesskey"))+"&fmt=lrc&charset=utf8",token).ConfigureAwait(false);
        return Decode(Str(response,"content"));
    }
}

internal sealed partial class Shelf
{
    readonly Dictionary<string,CancellationTokenSource> onlineOperations=new Dictionary<string,CancellationTokenSource>();
    MusicCatalog.Track[] hits=new MusicCatalog.Track[0],playingHits=new MusicCatalog.Track[0],imported=new MusicCatalog.Track[0];
    void CancelOnline(){
        foreach(var request in onlineOperations.Values.ToArray())request.Cancel();
        onlineOperations.Clear();
        hits=playingHits=imported=new MusicCatalog.Track[0];
    }
    async Task OnlineCommand(string command){
        var args=command.Split(':');
        int serial;
        if(args.Length!=4 || (source!="qqweb" && source!="kgweb") || args[0]!=source ||
           !int.TryParse(args[2],out serial) || args[3].Length>1200 || args[3].Length==0)return;
        string kind=args[1],provider=source;
        bool import=kind=="personal" || (provider=="qqweb" && (kind=="album" || kind=="playlist"));
        string channel=import?"search":kind=="site" || kind=="account"?"stream":kind;
        if(channel!="search" && channel!="stream" && channel!="lyrics")return;
        CancellationTokenSource previous;
        if(onlineOperations.TryGetValue(channel,out previous))previous.Cancel();
        using(var operation=new CancellationTokenSource()){
            onlineOperations[channel]=operation;
            var token=operation.Token;
            bool sent=false;
            try{
                if(channel=="search"){
                    string term=Uri.UnescapeDataString(args[3]).Trim();
                    if(term.Length==0 || term.Length>192)throw new InvalidDataException();
                    var songs=kind=="personal"?await PersonalTracks(provider,term,token):
                        import?await MusicCatalog.Collection(kind,term,token):await MusicCatalog.Search(provider,term,token);
                    token.ThrowIfCancellationRequested();
                    var groups=songs.GroupBy(t=>t.albumId).ToArray();
                    var albums=groups.Select(g=>{
                        var t=g.First();
                        return new {id=t.albumId,title=String.IsNullOrEmpty(t.album)?t.title:t.album,artist=t.artist,
                            localArtwork=t.art ?? "",tracks=g.Select(s=>new {s.id,s.artist,s.title,s.duration,s.locked}).ToArray()};
                    }).ToArray();
                    if(import && songs.Length>0){
                        imported=songs;hits=playingHits=new MusicCatalog.Track[0];
                    }else if(songs.Length>0)hits=songs;
                    Post(new {type="netLibrary",serial,albums});sent=true;
                    if(provider!="kgweb")return;
                    // A failed artwork lookup must never block search or playback.
                    for(int i=0;i<groups.Length;i+=3){
                        token.ThrowIfCancellationRequested();
                        var batch=groups.Skip(i).Take(3).Select(g=>g.First()).Where(t=>t.art==null).ToArray();
                        var art=await Task.WhenAll(batch.Select(t=>MusicCatalog.Cover(t,token)));
                        token.ThrowIfCancellationRequested();
                        var covers=batch.Select((t,n)=>new {id=t.albumId,url=art[n]}).Where(c=>c.url!=null).ToArray();
                        if(covers.Length>0)Post(new {type="catalogCovers",serial,covers});
                    }
                }else{
                    var track=hits.Concat(playingHits).Concat(imported).FirstOrDefault(t=>t.id==args[3]);
                    if(track==null)throw new InvalidDataException();
                    if(channel=="stream"){
                        if(hits.Contains(track))playingHits=hits.Where(t=>t.albumId==track.albumId).ToArray();
                        if(provider=="qqweb"){
                            Func<string,CancellationToken,Task<Fields>> session=null;
                            if(kind=="account" || kind=="site")session=(body,cancel)=>ProfileRequest<Fields>("qqweb",body,cancel);
                            var resolved=await MusicCatalog.QQSource(track,session,token);
                            token.ThrowIfCancellationRequested();
                            Post(new{type="netStream",serial,provider,url=resolved.urls.FirstOrDefault(),
                                alternate=resolved.urls.Skip(1).FirstOrDefault(),resolved.subscription,track.duration});
                            return;
                        }
                        if(kind=="site"){
                            await OpenSite(provider,serial,SiteSong(provider,track.id,track.artist+" "+track.title));return;
                        }
                        var url=await MusicCatalog.Stream(provider,track,token);
                        if(!token.IsCancellationRequested)Post(new {type="netStream",serial,url});
                    }else{
                        var text=await MusicCatalog.Lyrics(provider,track,token);
                        if(!token.IsCancellationRequested)Post(new {type="netLyrics",serial,text});
                    }
                }
            }catch(Exception ex){
                System.Diagnostics.Debug.WriteLine(ex.GetType().Name);
                if(!sent && !token.IsCancellationRequested)Post(new {type=channel=="search"?"netLibrary":channel=="stream"?"netStream":"netLyrics",serial,error=true});
            }finally{
                CancellationTokenSource current;
                if(onlineOperations.TryGetValue(channel,out current) && current==operation)onlineOperations.Remove(channel);
            }
        }
    }
}
#endif
