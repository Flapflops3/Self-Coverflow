#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// The view sends catalog IDs or a search term. Only this adapter builds network requests.
internal static class NetEase
{
    static readonly HttpClient client=CreateClient();
    static HttpClient CreateClient(){
        var handler=new HttpClientHandler {
            UseCookies=false,AllowAutoRedirect=false,
            AutomaticDecompression=DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        var http=new HttpClient(handler) {
            BaseAddress=new Uri("https://music.163.com/api/"),
            Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=32*1024*1024
        };
        http.DefaultRequestHeaders.Referrer=new Uri("https://music.163.com/");
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 SelfCoverflow/1.0");
        return http;
    }
    // NetEase may return only the first page of song objects alongside the full ID list.
    public class Item { public long id {get;set;} public string name {get;set;} public string picUrl {get;set;} }
    public class Song : Item { public Item al {get;set;} public Item[] ar {get;set;} public string snippet; public string[] lyrics {get;set;} }
    public class Playlist { public Item[] trackIds {get;set;} public Song[] tracks {get;set;} }
    public class SearchResult { public Item[] artists {get;set;} public Song[] songs {get;set;} }
    public class TimedText { public string lyric {get;set;} }
    public class StreamInfo { public long id {get;set;} public string url {get;set;} public object freeTrialInfo {get;set;} }
    public class Response {
        public int code {get;set;}
        public Playlist playlist {get;set;}
        public Item album {get;set;}
        public Item[] hotAlbums {get;set;}
        public bool more {get;set;}
        public SearchResult result {get;set;}
        public TimedText lrc {get;set;}
        public Song[] songs {get;set;}
        public StreamInfo[] data {get;set;}
    }

    internal static async Task<Response> Read(string route,CancellationToken token){
        using(var response=await client.GetAsync(route,token).ConfigureAwait(false)){
            response.EnsureSuccessStatusCode();
            var body=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var result=new JavaScriptSerializer {MaxJsonLength=32*1024*1024}.Deserialize<Response>(body);
            if(result==null || result.code!=200)throw new InvalidDataException();
            return result;
        }
    }
    static string Id(long value){return value.ToString(CultureInfo.InvariantCulture);}
    internal static async Task<Song[]> Search(string text,CancellationToken token){
        var reply=await Read("cloudsearch/pc?type=1&offset=0&limit=30&s="+Uri.EscapeDataString(text),token).ConfigureAwait(false);
        return reply.result==null?new Song[0]:reply.result.songs ?? new Song[0];
    }
    internal static async Task<string> Lyrics(long id,CancellationToken token){
        var reply=await Read("song/lyric?id="+Id(id)+"&lv=1",token).ConfigureAwait(false);
        string text=reply.lrc==null?null:reply.lrc.lyric;
        return text!=null && text.Length<=131072?text:"";
    }
    internal static async Task<Song[]> Load(string kind,long id,CancellationToken token){
        if(kind=="album"){
            var album=await Read("v1/album/"+Id(id),token).ConfigureAwait(false);
            return album.songs ?? new Song[0];
        }
        var list=(await Read("v6/playlist/detail?id="+Id(id)+"&n=1000",token).ConfigureAwait(false)).playlist;
        return await Complete(list,token).ConfigureAwait(false);
    }
    internal static async Task<Song[]> Complete(Playlist list,CancellationToken token){
        if(list==null)throw new InvalidDataException();
        var known=new Dictionary<long,Song>();
        foreach(var song in list.tracks ?? new Song[0])known[song.id]=song;
        if(list.trackIds==null || list.trackIds.Length==0)return list.tracks ?? new Song[0];
        var ids=list.trackIds.Select(t=>t.id).Distinct().ToArray();
        var missing=ids.Where(key=>!known.ContainsKey(key)).ToArray();
        // Bound simultaneous detail requests, then restore the playlist's ID order.
        const int pageSize=100,parallel=3;
        for(int i=0;i<missing.Length;i+=pageSize*parallel){
            token.ThrowIfCancellationRequested();
            var requests=new List<Task<Response>>();
            int end=Math.Min(i+pageSize*parallel,missing.Length);
            for(int start=i;start<end;start+=pageSize){
                var batch=missing.Skip(start).Take(pageSize).Select(key=>"{\"id\":"+Id(key)+"}");
                var route="v3/song/detail?c="+Uri.EscapeDataString("["+String.Join(",",batch)+"]");
                requests.Add(Read(route,token));
            }
            var pages=await Task.WhenAll(requests).ConfigureAwait(false);
            foreach(var page in pages)
                foreach(var song in page.songs ?? new Song[0])known[song.id]=song;
        }
        return ids.Where(known.ContainsKey).Select(key=>known[key]).ToArray();
    }
    internal static string MediaUrl(string value){
        Uri uri;
        if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || !uri.IsDefaultPort ||
            !uri.Host.EndsWith(".music.126.net",StringComparison.OrdinalIgnoreCase) ||
            (uri.Scheme!="http" && uri.Scheme!="https") || uri.UserInfo.Length!=0)return null;
        return new UriBuilder(uri){Scheme="https",Port=-1}.Uri.AbsoluteUri;
    }
    internal static async Task<string> Stream(long id,CancellationToken token){
        var reply=await Read("song/enhance/player/url?ids=%5B"+Id(id)+"%5D&br=128000",token).ConfigureAwait(false);
        var item=(reply.data ?? new StreamInfo[0]).FirstOrDefault(x=>x.id==id && x.freeTrialInfo==null);
        return item==null?null:MediaUrl(item.url);
    }
    internal static object[] Albums(Song[] songs){
        return songs.Where(s=>s!=null && s.id>0 && s.al!=null && s.al.id>0)
            .GroupBy(s=>s.al.id).Select(group=>{
                var album=group.First().al;
                var cover=group.Select(s=>MediaUrl(s.al.picUrl)).FirstOrDefault(url=>url!=null);
                var tracks=group.Select(s=>new {
                    id=Id(s.id),title=s.name,s.snippet,
                    artist=String.Join(", ",(s.ar ?? new Item[0]).Select(a=>a.name))
                }).ToArray();
                return (object)new {
                    id="ne-"+Id(album.id),title=album.name,artist=tracks[0].artist,tracks,
                    localArtwork=cover==null?"":cover.Split('?')[0]+"?param=360y360"
                };
            }).ToArray();
    }
}

internal sealed partial class Shelf
{
    CancellationTokenSource catalogRequest,streamRequest,lyricRequest;
    NetEase.Song[] netEaseResults=new NetEase.Song[0];
    HashSet<long> activeResults=new HashSet<long>();
    HashSet<long> netEaseSongs=new HashSet<long>();
    void CancelNetEase(){
        CloseLibrary();
        if(catalogRequest!=null)catalogRequest.Cancel();
        if(streamRequest!=null)streamRequest.Cancel();
        if(lyricRequest!=null)lyricRequest.Cancel();
        netEaseResults=new NetEase.Song[0];activeResults.Clear();
        netEaseSongs.Clear();
    }
    async Task NetEaseCommand(string command){
        var parts=command.Split(':');
        int serial;
        long id=0;
        if(parts.Length!=4 || !int.TryParse(parts[2],out serial))return;
        string kind=parts[1];
        bool stream=kind=="stream" || kind=="site",lyrics=kind=="lyrics",search=kind=="search";
        if(!stream && !lyrics && !search && kind!="playlist" && kind!="album" && kind!="personal")return;
        if(search && (parts[3].Length==0 || parts[3].Length>1200))return;
        if(!search && (!long.TryParse(parts[3],out id) || id<=0))return;
        var previous=lyrics?lyricRequest:stream?streamRequest:catalogRequest;
        if(previous!=null)previous.Cancel();
        using(var operation=new CancellationTokenSource()){
            if(lyrics)lyricRequest=operation;else if(stream)streamRequest=operation;else catalogRequest=operation;
            var token=operation.Token;
            try{
                var result=netEaseResults.FirstOrDefault(s=>s.id==id);
                bool known=netEaseSongs.Contains(id) || activeResults.Contains(id) || result!=null;
                if(lyrics){
                    string text=known?await NetEase.Lyrics(id,token):"";
                    if(!token.IsCancellationRequested)Post(new {type="netLyrics",serial,text});
                }else if(stream){
                    if(result!=null)activeResults=new HashSet<long>(netEaseResults.Where(s=>s.al.id==result.al.id).Select(s=>s.id));
                    if(known && kind=="site"){
                        if(listenerId>0){
                            string full=null;
                            try{full=await AccountStream(id,token);}catch(InvalidDataException){}
                            token.ThrowIfCancellationRequested();
                            if(full!=null){
                                Post(new{type="siteStream",provider="netease",serial,url=full});
                                return;
                            }
                        }
                        await OpenSite("netease",serial,SiteSong("netease",parts[3],null));return;
                    }
                    string url=known?await NetEase.Stream(id,token):null;
                    if(!token.IsCancellationRequested)Post(new {type="netStream",serial,url});
                }else{
                    var previousResults=netEaseResults;
                    var previousActive=activeResults;
                    NetEase.Song[] songs;
                    if(kind=="personal"){
                        if(listenerId<=0 || !myLists.Contains(id))throw new InvalidDataException();
                        var reply=await CloudRequest<NetEase.Response>("v6/playlist/detail?id="+id+"&n=1000",token);
                        if(reply==null || reply.code!=200)throw new InvalidDataException();
                        songs=await NetEase.Complete(reply.playlist,token);
                    }else songs=search?await NetEase.Search(Uri.UnescapeDataString(parts[3]),token):await NetEase.Load(kind,id,token);
                    var groups=await Task.Run(()=>NetEase.Albums(songs),token);
                    if(token.IsCancellationRequested)return;
                    if(groups.Length==0 && !search && kind!="personal")throw new InvalidDataException();
                    var payload=await Task.Run(()=>new JavaScriptSerializer {MaxJsonLength=16*1024*1024}
                        .Serialize(new {type="netLibrary",serial,albums=groups}),token);
                    if(token.IsCancellationRequested || IsDisposed || Disposing)return;
                    var ids=new HashSet<long>(songs.Where(s=>s!=null).Select(s=>s.id));
                    if(search && groups.Length>0)netEaseResults=songs.Where(s=>s!=null && s.al!=null).ToArray();
                    if(!search && groups.Length>0){
                        netEaseSongs=ids;
                        // An independent artist lookup can finish during a playlist import.
                        if(previousResults==netEaseResults && previousActive==activeResults){
                            netEaseResults=new NetEase.Song[0];activeResults.Clear();
                        }
                    }
                    if(groups.Length>0)IndexProviderArt(search?legacyArt:collectionArt,songs,null);
                    view.CoreWebView2.PostWebMessageAsJson(payload);
                }
            }catch(Exception ex){
                System.Diagnostics.Debug.WriteLine(ex.GetType().Name);
                if(!token.IsCancellationRequested)Post(new {type=lyrics?"netLyrics":stream?"netStream":"netLibrary",serial,error=true});
            }finally{
                if(streamRequest==operation)streamRequest=null;
                if(lyricRequest==operation)lyricRequest=null;
                if(catalogRequest==operation)catalogRequest=null;
            }
        }
    }
}
#endif
