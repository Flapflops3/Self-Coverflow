#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Fields=System.Collections.Generic.Dictionary<string,object>;

internal static partial class MusicCatalog {
    // Only opaque identifiers from a committed result or imported collection
    // are eligible. Album titles, account data and renderer URLs never enter
    // these requests. Single pseudo-albums must resolve by exact song ID.
    internal static bool ValidCoverId(string catalog,string id){
        string expression=catalog=="netease"?@"\Ane-[1-9][0-9]{0,18}\z":
            catalog=="qqweb"?@"\Aqq-(?:single-)?[A-Za-z0-9]{5,32}\z":
            catalog=="kgweb"?@"\Akg-(?:[1-9][0-9]{0,18}|single-[a-fA-F0-9]{32})\z":null;
        return expression!=null && Regex.IsMatch(id??"",expression);
    }
    internal static string NetAlbumPicture(NetEase.Response data,long id){
        if(data==null || id<=0)return null;
        var image=data.album!=null && data.album.id==id?NetEase.MediaUrl(data.album.picUrl):null;
        if(image==null)image=(data.songs??new NetEase.Song[0]).Where(x=>x!=null && x.al!=null && x.al.id==id)
            .Select(x=>NetEase.MediaUrl(x.al.picUrl)).FirstOrDefault(x=>x!=null);
        return image==null?null:image.Split('?')[0]+"?param=500y500";
    }
    internal static string KuGouPicture(Fields info,string id){
        if(info==null || Str(info,"albumid")!=id)return null;
        return Secure(Str(info,"imgurl").Replace("{size}","500"),"imge.kugou.com","imge.kgimg.com");
    }
    internal static async Task<string> ProviderPicture(string catalog,string id,string hash,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(!ValidCoverId(catalog,id))return null;
        string key=id.Substring(3);
        bool single=key.StartsWith("single-",StringComparison.Ordinal);
        if(catalog=="netease"){
            long number;
            if(!Int64.TryParse(key,NumberStyles.None,CultureInfo.InvariantCulture,out number))return null;
            return NetAlbumPicture(await NetEase.Read("v1/album/"+key,token).ConfigureAwait(false),number);
        }
        if(catalog=="qqweb"){
            if(single){
                var mid=key.Substring(7);
                var detail=await QQ("music.pf_song_detail_svr","get_song_detail_yqq",new {song_mid=mid},token).ConfigureAwait(false);
                var track=Child(detail,"track_info");
                if(Str(track,"mid")!=mid)return null;
                key=Str(Child(track,"album"),"mid");
                if(!ValidKey(catalog,key))return null;
            }
            return "https://y.gtimg.cn/music/photo_new/T002R500x500M000"+key+".jpg";
        }
        if(!single){
            try{
                var reply=await Read("https://mobiles.kugou.com/api/v3/album/info?albumid="+key,token).ConfigureAwait(false);
                var url=KuGouPicture(Child(reply,"data"),key);
                if(url!=null)return url;
            }catch(Exception){token.ThrowIfCancellationRequested();}
        }else hash=key.Substring(7);
        // KuGou validates the returned hash. If we know the release, also
        // reject tracks that now point to a different edition.
        if(!Regex.IsMatch(hash??"",@"\A[A-Fa-f0-9]{32}\z"))return null;
        var info=await KuGou(new Track{id=hash},token).ConfigureAwait(false);
        if(info==null || (!single && Str(info,"albumid")!=key))return null;
        return Secure(Str(info,"album_img").Replace("{size}","500"),"imge.kugou.com","imge.kgimg.com");
    }
}

internal sealed partial class Shelf {
    // A library can remain visible behind an unrelated search. Keep its IDs
    // separate so that typing or pressing Escape doesn't discard them.
    readonly Dictionary<string,string> collectionArt=new Dictionary<string,string>(),
        resultArt=new Dictionary<string,string>(), legacyArt=new Dictionary<string,string>();
    CancellationTokenSource providerArtCall;
    void ResetProviderArt(){
        if(providerArtCall!=null)providerArtCall.Cancel();
        collectionArt.Clear();resultArt.Clear();legacyArt.Clear();
    }
    static void IndexProviderArt(Dictionary<string,string> target,IEnumerable<NetEase.Song> songs,
        IEnumerable<MusicCatalog.Track> tracks,bool append=false){
        if(!append)target.Clear();
        if(songs!=null)foreach(var song in songs)
            if(song!=null && song.id>0 && song.al!=null && song.al.id>0)
                target["ne-"+song.al.id.ToString(CultureInfo.InvariantCulture)]=null;
        if(tracks!=null)foreach(var track in tracks)
            if(track!=null && track.albumId!=null)target[track.albumId]=track.id;
    }
    void IndexLookupArt(string catalog,MusicCatalog.Page page,bool append){
        IndexProviderArt(resultArt,page.net,page.songs,append);
        var prefix=catalog=="netease"?"ne-":catalog=="qqweb"?"qq-":"kg-";
        foreach(var key in page.discIds)resultArt[prefix+key]=null;
    }
    static bool HasProviderArt(string id,Dictionary<string,string> library,Dictionary<string,string> results,
        Dictionary<string,string> legacy,out string hash){
        return library.TryGetValue(id,out hash) || results.TryGetValue(id,out hash) || legacy.TryGetValue(id,out hash);
    }
    async Task RequestProviderArt(string catalog,int serial,string keys){
        if(verify || IsDisposed || Disposing)return;
        var provider=source;
        var revision=sourceRevision;
        var ids=keys.Split(',').Take(15).Where(id=>MusicCatalog.ValidCoverId(catalog,id)).Distinct().ToArray();
        if(providerArtCall!=null)providerArtCall.Cancel();
        using(var call=new CancellationTokenSource()){
            providerArtCall=call;
            call.CancelAfter(18000);
            try{
                int next=0;
                // At most two in-flight requests. A slow neighboring cover
                // should not delay the center artwork or occupy a UI thread.
                Func<Task> worker=async ()=>{
                    while(next<ids.Length && !call.IsCancellationRequested){
                        string id=ids[next++],hash;
                        if(!HasProviderArt(id,collectionArt,resultArt,legacyArt,out hash))continue;
                        string url;
                        try{url=await MusicCatalog.ProviderPicture(catalog,id,hash,call.Token);}
                        catch(Exception){continue;}
                        if(call.IsCancellationRequested || source!=provider || revision!=sourceRevision || IsDisposed || Disposing)return;
                        if(url!=null && HasProviderArt(id,collectionArt,resultArt,legacyArt,out hash))
                            Post(new {type="libraryArt",provider,serial,covers=new[]{new {id,url}}});
                    }
                };
                await Task.WhenAll(worker(),worker());
            }finally{if(providerArtCall==call)providerArtCall=null;}
        }
    }
}
#endif
