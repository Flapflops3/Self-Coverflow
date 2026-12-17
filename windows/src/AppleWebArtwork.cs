#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static partial class MusicCatalog {
    // Keep only public preview URLs, never a login cookie or the album page itself.
    static readonly Dictionary<string,Tuple<DateTime,string>> artLinks=new Dictionary<string,Tuple<DateTime,string>>();
    static readonly SemaphoreSlim artArtistLookup=new SemaphoreSlim(1,1);
    static readonly Regex pageId=new Regex(@"<meta\s+name=""apple:content_id""\s+content=""([0-9]+)""",RegexOptions.IgnoreCase);
    static readonly Regex squareImage=new Regex(@"<meta\s+name=""twitter:image""\s+content=""([^""]{1,1024})""",RegexOptions.IgnoreCase);
    internal static string AppleImageLink(string head,string id){
        if(pageId.Match(head).Groups[1].Value!=id)return null;
        string url=WebUtility.HtmlDecode(squareImage.Match(head).Groups[1].Value);
        return AppleImageUrl(url);
    }
    static string AppleImageUrl(string url){
        Uri image;
        if(!Uri.TryCreate(url,UriKind.Absolute,out image) || image.Scheme!="https" || !image.IsDefaultPort ||
           image.UserInfo.Length!=0 || !Regex.IsMatch(image.Host,@"\Ais\d+(-ssl)?\.mzstatic\.com\z") ||
           !Regex.IsMatch(image.AbsolutePath,@"\A/image/thumb/(?:Music|Features)[0-9]*/.+/([1-9]\d{2,3})x\1[^/]*\.(jpg|jpeg|png|webp)\z",RegexOptions.IgnoreCase))
            return null;
        return image.AbsoluteUri;
    }
    static async Task<string> AlbumWebLink(string market,string id,CancellationToken token){
        if(!ValidKey("apple",id)||!Regex.IsMatch(market,@"\A[a-z]{2}\z"))return null;
        var uri=new Uri("https://music.apple.com/"+market+"/album/-/"+id);
        for(int i=0;i<4;i++){
            using(var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                if((int)response.StatusCode>=300 && (int)response.StatusCode<400){
                    var next=response.Headers.Location;
                    if(next==null)return null;
                    uri=new Uri(uri,next);
                    if(uri.Scheme!="https"||uri.Host!="music.apple.com"||!uri.IsDefaultPort||uri.UserInfo.Length!=0||
                       !Regex.IsMatch(uri.AbsolutePath,@"^/[a-z]{2}/album/[^/]+/"+id+@"/?$"))return null;
                    continue;
                }
                if(response.StatusCode!=HttpStatusCode.OK)return null;
                using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using(var abort=token.Register(()=>stream.Dispose())){
                    var buffer=new byte[65536];
                    int used=0;
                    while(used<buffer.Length){
                        token.ThrowIfCancellationRequested();
                        int count=await stream.ReadAsync(buffer,used,Math.Min(8192,buffer.Length-used),token).ConfigureAwait(false);
                        if(count==0)break;
                        used+=count;
                        var head=Encoding.UTF8.GetString(buffer,0,used);
                        if(head.Contains("</head>")||(head.Contains("apple:content_id")&&squareImage.IsMatch(head)))
                            return AppleImageLink(head,id);
                    }
                }
                return null;
            }
        }
        return null;
    }
    // The web album page can redirect to a storefront landing page. Only use
    // the public lookup result for the very same collection ID in that case.
    static async Task<string> LibraryImageLink(string region,string id,CancellationToken token){
        if(!ValidKey("apple",id))return null;
        lock(appleCalls){
            var now=DateTime.UtcNow;
            while(appleCalls.Count>0 && (now-appleCalls.Peek()).TotalSeconds>60)appleCalls.Dequeue();
            if(appleCalls.Count>=9)return null;
            appleCalls.Enqueue(now);
        }
        string market=region=="cn"?"hk":region;
        var reply=await Read("https://itunes.apple.com/lookup?id="+id+"&country="+market,token).ConfigureAwait(false);
        var hit=Items(reply,"results").FirstOrDefault(r=>Str(r,"wrapperType")=="collection" &&
            Str(r,"collectionType")=="Album" && Str(r,"collectionId")==id);
        var url=AppleImageUrl(Str(hit,"artworkUrl100"));
        return url==null?null:url.Replace("/100x100bb.","/600x600bb.");
    }
    static async Task<string> RegionalAlbum(AppleDisc disc,CancellationToken token){
        if(!ValidKey("apple",disc.artistKey??""))return null;
        // Coalesce simultaneous misses for the same artist through AppleLookup's page cache.
        await artArtistLookup.WaitAsync(token).ConfigureAwait(false);
        try{
            var page=await LookupAppleMetadata("discs",disc.artistKey,token,true).ConfigureAwait(false);
            string pair=ApplePair(disc.title,disc.artist);
            var matches=page.albums.Cast<AppleDisc>().Where(d=>d.artistKey==disc.artistKey &&
                ApplePair(d.title,d.artist)==pair && (disc.year==""||d.year==disc.year)).Take(2).ToArray();
            return matches.Length==1?matches[0].storeId:null;
        }finally{artArtistLookup.Release();}
    }
    // The renderer can request only store IDs already present in this library.
    // Never use library titles, local paths or account IDs for background queries.
    internal static Dictionary<string,AppleDisc> LibraryArtwork(IEnumerable<Album> albums,string keys){
        var requested=new HashSet<string>(keys.Split(',').Take(15).Where(k=>ValidKey("apple",k)));
        var items=new Dictionary<string,AppleDisc>();
        foreach(var album in albums){
            if(requested.Count==0)break;
            if(album.storeAlbum==0)continue;
            var id=album.storeAlbum.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if(requested.Remove(id))items.Add(id,new AppleDisc{id="library-"+id,storeId=id,market=Region()});
        }
        return items;
    }
    internal static async Task<string> WebArtwork(AppleDisc disc,CancellationToken token){
        var region=Region();
        string key=region+" "+disc.market+" "+disc.id;
        lock(artLinks){
            Tuple<DateTime,string> saved;
            if(artLinks.TryGetValue(key,out saved)&&saved.Item1>DateTime.UtcNow)return saved.Item2;
        }
        string link=null;
        using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
            limit.CancelAfter(7500);
            var ct=limit.Token;
            bool library=disc.id.StartsWith("library-",StringComparison.Ordinal);
            if(!String.IsNullOrEmpty(disc.storeId)){
                try{link=await AlbumWebLink(region,disc.storeId,ct).ConfigureAwait(false);}
                catch(HttpRequestException){if(!library)throw;ct.ThrowIfCancellationRequested();}
                if(link==null && library)link=await LibraryImageLink(region,disc.storeId,ct).ConfigureAwait(false);
            }
            if(link==null && (region!=disc.market||disc.temporary)){
                var localId=await RegionalAlbum(disc,ct).ConfigureAwait(false);
                if(localId!=null && localId!=disc.storeId)link=await AlbumWebLink(region,localId,ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();
        }
        lock(artLinks){
            if(artLinks.Count>=400)artLinks.Remove(artLinks.OrderBy(x=>x.Value.Item1).First().Key);
            artLinks[key]=Tuple.Create(DateTime.UtcNow.AddMinutes(link==null?1:30),link);
        }
        return link;
    }
}

internal sealed partial class Shelf {
    sealed class ArtWindow {
        internal int serial,active;
        internal readonly CancellationTokenSource stop=new CancellationTokenSource();
        internal readonly HashSet<string> started=new HashSet<string>();
        internal readonly Queue<string> pending=new Queue<string>();
        internal Dictionary<string,MusicCatalog.AppleDisc> items;
    }
    ArtWindow appleArt,libraryArt;
    static void StopArt(ref ArtWindow window){
        var old=window;
        window=null;
        if(old==null)return;
        old.stop.Cancel();
        if(old.active==0)old.stop.Dispose();
    }
    void RequestLibraryArt(int serial,string keys){
        if(source!="apple" || verify)return;
        var items=MusicCatalog.LibraryArtwork(albums,keys);
        StopArt(ref libraryArt);
        if(items.Count==0)return;
        var window=libraryArt=new ArtWindow{serial=serial,items=items};
        foreach(string key in keys.Split(',').Take(15))
            if(items.ContainsKey(key))window.pending.Enqueue(key);
        PumpAppleArt(window);
    }
    void BeginAppleArt(int serial,MusicCatalog.Page page){
        StopArt(ref appleArt);
        var items=page.albums.Cast<MusicCatalog.AppleDisc>().Where(x=>String.IsNullOrEmpty(x.cover)).ToDictionary(x=>x.id);
        foreach(var disc in items.Values.Where(x=>x.temporary)){
            var artists=page.albums.Cast<MusicCatalog.AppleDisc>().Where(x=>!String.IsNullOrEmpty(x.artistKey) &&
                String.Equals(x.artist,disc.artist,StringComparison.OrdinalIgnoreCase)).Select(x=>x.artistKey).Distinct().Take(2).ToArray();
            if(artists.Length==1)disc.artistKey=artists[0];
        }
        appleArt=new ArtWindow{serial=serial,items=items};
    }
    void RequestAppleArt(int serial,string ids){
        var art=appleArt;
        if(art==null||art.serial!=serial||source!="apple"||verify)return;
        art.pending.Clear();
        foreach(string id in ids.Split(',').Take(15))
            if(art.items.ContainsKey(id)&&!art.started.Contains(id))art.pending.Enqueue(id);
        PumpAppleArt(art);
    }
    void PumpAppleArt(ArtWindow art){
        while((art==appleArt || art==libraryArt) && art.active<(art==libraryArt?2:3) && art.pending.Count>0){
            string id=art.pending.Dequeue();
            if(!art.started.Add(id))continue;
            art.active++;
            LoadAppleArt(art,id);
        }
    }
    async void LoadAppleArt(ArtWindow art,string id){
        try{
            var token=art.stop.Token;
            string url=await Task.Run(()=>MusicCatalog.WebArtwork(art.items[id],token),token);
            if(IsDisposed || Disposing || url==null || source!="apple" || token.IsCancellationRequested)return;
            if(art==appleArt)
                Post(new {type="lookupArt",provider="apple",serial=art.serial,covers=new[]{new {id,url}}});
            else if(art==libraryArt && albums.Any(a=>a.storeAlbum.ToString(System.Globalization.CultureInfo.InvariantCulture)==id))
                Post(new {type="libraryArt",provider="apple",serial=art.serial,covers=new[]{new {storeId=id,url}}});
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
        finally{
            art.active--;
            if(art==appleArt || art==libraryArt)PumpAppleArt(art);
            else if(art.active==0)art.stop.Dispose();
        }
    }
}
#endif
