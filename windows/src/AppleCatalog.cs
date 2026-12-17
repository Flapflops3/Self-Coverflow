#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Fields=System.Collections.Generic.Dictionary<string,object>;

internal static partial class MusicCatalog {
    internal sealed class AppleTrack {
        public string id,title,artist,snippet;
    }
    internal sealed class AppleDisc {
        public string linkKey {get{return ApplePair(title,artist);}}
        internal string artistKey;
        public string id,title,artist,storeId,market,year,cover;
        public bool temporary,clientMatch;
        public AppleTrack[] tracks;
        internal AppleDisc Copy(){
            var copy=(AppleDisc)MemberwiseClone();
            copy.tracks=tracks.Select(t=>new AppleTrack{id=t.id,title=t.title,artist=t.artist}).ToArray();
            return copy;
        }
    }
    // Metadata only. Browsing a store result never changes Apple Music's library or queue.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int LCMapStringEx(string locale,uint flags,string input,int length,StringBuilder output,int size,IntPtr version,IntPtr reserved,IntPtr sort);
    static string Simplify(string name){
        if(String.IsNullOrWhiteSpace(name))return "";
        var text=new StringBuilder(name.Length*2+1);
        // Include the terminator. A positive cchSrc leaves the marshaled buffer
        // unterminated, making identical names compare differently across calls.
        return LCMapStringEx("zh-CN",0x02000000,name,-1,text,text.Capacity,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)>0?text.ToString():name;
    }
    static string Region(){
        string code=RegionInfo.CurrentRegion.TwoLetterISORegionName.ToLowerInvariant();
        return Regex.IsMatch(code,"^[a-z]{2}$")?code:"us";
    }
    static readonly Dictionary<string,Tuple<DateTime,Page>> applePages=new Dictionary<string,Tuple<DateTime,Page>>();
    static readonly Queue<DateTime> appleCalls=new Queue<DateTime>();
    internal static Task<Page> AppleLookup(string kind,string value,CancellationToken token){
        return LookupAppleMetadata(kind,value,token,false);
    }
    // Song-only results can credit a guest performer instead of the album artist.
    // The displayed album and the native operation must carry the same credit.
    static string AppleAlbumCredit(Fields row){
        var credit=Label(row,"collectionArtistName");
        return credit.Length!=0?credit:Label(row,"artistName");
    }
    static async Task<Page> LookupAppleMetadata(string kind,string value,CancellationToken token,bool artwork){
        bool artist=kind=="discs";
        if((!artist && kind!="find") || (artist && !ValidKey("apple",value)))throw new InvalidDataException();
        // The mainland keyword service returns artist rows only. Use the HK
        // metadata index for discovery, then resolve artists in the local store.
        var country=Region();
        string market=country=="cn" && !artist?"hk":country;
        var key=market+" "+kind+" "+value.ToLowerInvariant();
        var now=DateTime.UtcNow;
        lock(applePages){
            Tuple<DateTime,Page> hit;
            if(applePages.TryGetValue(key,out hit) && (now-hit.Item1).TotalMinutes<5)return hit.Item2;
            while(appleCalls.Count>0 && (now-appleCalls.Peek()).TotalSeconds>60)appleCalls.Dequeue();
            // Background cross-store matches must leave capacity for user searches.
            if(appleCalls.Count>=(artwork?9:19))throw new InvalidDataException();
            appleCalls.Enqueue(now);
        }
        string route=artist?"lookup?id="+value+"&entity=album&limit=200":
            "search?media=music&entity=musicArtist,album,song&limit=45&term="+Encode(value);
        var reply=await Read("https://itunes.apple.com/"+route+"&country="+market,token);
        if(Num(reply,"resultCount",-1)<0)throw new InvalidDataException();
        var rows=Items(reply,"results").ToArray();
        var page=new Page();
        if(!artist){
            var term=Simplify(value);
            page.artists=rows.Where(row=>Str(row,"wrapperType")=="artist" && ValidKey("apple",Str(row,"artistId")))
                .Select(row=>new Singer{key=Str(row,"artistId"),name=Label(row,"artistName")})
                .Where(s=>Simplify(s.name).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)
                .Select(s=>new Singer{key=s.key,name=String.Equals(Simplify(s.name),term,StringComparison.OrdinalIgnoreCase)?value:s.name})
                .Take(4).ToArray();
        }
        page.albums=rows.Where(row=>ValidKey("apple",Str(row,"collectionId")) && Label(row,"collectionName").Length>0)
            .GroupBy(row=>Str(row,"collectionId")).Select(group=>{
                var row=group.FirstOrDefault(r=>Str(r,"wrapperType")=="collection") ?? group.First();
                var year=Str(row,"releaseDate");
                var keyId="am-"+group.Key;
                var albumArtist=AppleAlbumCredit(row);
                page.apple[keyId]=new Album{id=keyId,storeAlbum=UInt64.Parse(group.Key,CultureInfo.InvariantCulture),
                    title=Label(row,"collectionName"),artist=albumArtist};
                var tracks=group.Where(r=>Str(r,"kind")=="song" && ValidKey("apple",Str(r,"trackId")))
                    .GroupBy(r=>Str(r,"trackId")).Select(g=>g.First())
                    .Select(r=>new AppleTrack{id=Str(r,"trackId"),title=Label(r,"trackName"),artist=Label(r,"artistName")}).ToArray();
                var artistKey=Str(row,"collectionArtistId");
                if(!ValidKey("apple",artistKey))artistKey=Str(row,"artistId");
                return (object)new AppleDisc{id=keyId,storeId=group.Key,artistKey=artistKey,market=market,year=year.Length>3?year.Substring(0,4):"",
                    title=Label(row,"collectionName"),artist=albumArtist,tracks=tracks};
            }).ToArray();
        token.ThrowIfCancellationRequested();
        lock(applePages){
            if(applePages.Count>=32)applePages.Remove(applePages.OrderBy(pair=>pair.Value.Item1).First().Key);
            applePages[key]=Tuple.Create(now,page);
        }
        return page;
    }
}
#endif
