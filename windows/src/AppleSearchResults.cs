#if !LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal static partial class MusicCatalog {
    static string AppleName(string name){
        return Regex.Replace(Simplify((name??"").Normalize(NormalizationForm.FormKC)),@"\s+","").ToLowerInvariant();
    }
    internal static string ApplePair(string name,string artist){
        return AppleName(name)+"\n"+AppleName(artist);
    }
    internal static Album LibraryMatch(IEnumerable<Album> albums,Album target){
        var local=albums.FirstOrDefault(a=>a.id==target.id);
        if(local!=null)return local;
        if(target.storeAlbum>0){
            var byId=albums.Where(a=>a.storeAlbum==target.storeAlbum).Take(2).ToArray();
            if(byId.Length==1)return byId[0];
            if(byId.Length>1)return null;
        }
        if(String.IsNullOrWhiteSpace(target.artist))return null;
        var key=ApplePair(target.title,target.artist);
        var byName=albums.Where(a=>ApplePair(a.title,a.artist)==key).Take(2).ToArray();
        return byName.Length==1 && (target.storeAlbum==0 || byName[0].storeAlbum==0)?byName[0]:null;
    }
    // A missing record is meaningful when verifying a removal. Do not collapse
    // an ambiguous edition into "missing", or rely on the independent star flag.
    internal static bool TryResolveAppleMembership(IEnumerable<Album> albums,Album target,out Album local){
        local=null;
        if(albums==null || target==null || String.IsNullOrWhiteSpace(target.id) ||
            String.IsNullOrWhiteSpace(target.title) || String.IsNullOrWhiteSpace(target.artist))return false;
        if(target.storeAlbum==0 && target.id.StartsWith("am-",StringComparison.Ordinal))return false;
        var key=ApplePair(target.title,target.artist);
        Album found=null;
        foreach(var row in albums){
            bool sameId=row.id==target.id;
            bool sameStore=target.storeAlbum!=0 && row.storeAlbum==target.storeAlbum;
            bool sameName=ApplePair(row.title,row.artist)==key;
            if(!sameId && !sameStore && !sameName)continue;
            // The client header only identifies title and artist. Even an
            // exact ID cannot disambiguate two identical headers for a write.
            if(found!=null || String.IsNullOrWhiteSpace(row.id) ||
                String.IsNullOrWhiteSpace(row.artist) || String.IsNullOrWhiteSpace(row.title))return false;
            if(!sameStore && (target.storeAlbum!=0 && row.storeAlbum!=0 || !sameName))return false;
            found=row;
        }
        if(found!=null && ApplePair(found.title,found.artist)!=key){
            // Store credits can be localized differently from the client's.
            var header=ApplePair(found.title,found.artist);
            if(albums.Any(a=>a!=found && ApplePair(a.title,a.artist)==header))return false;
        }
        local=found;
        return true;
    }
    static string ClientId(string pair){
        using(var sha=SHA256.Create())
            return "am-client-"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(pair)),0,12).Replace("-","");
    }

    // Treat the client's labels as display data, never as authority to edit the account.
    // The cached store pages remain immutable across searches and library refreshes.
    internal static async Task<Page> AppleResults(string kind,string value,Task<MusicClient.SearchPage> native,
        List<Album> library,CancellationToken token){
        Page metadata=null;
        try{metadata=await AppleLookup(kind,value,token);}
        catch(Exception){token.ThrowIfCancellationRequested();if(native==null)throw;}
        var hits=native==null?null:await native;
        token.ThrowIfCancellationRequested();
        if(metadata==null && hits==null)throw new System.IO.InvalidDataException();
        if(metadata==null)metadata=new Page();
        var page=new Page{artists=metadata.artists,apple=new Dictionary<string,Album>(metadata.apple)};
        var discs=metadata.albums.Cast<AppleDisc>().Select(d=>d.Copy()).ToList();
        if(hits!=null){
            var term=AppleName(value);
            var lyric=hits.songs.FirstOrDefault(t=>!String.IsNullOrEmpty(t.snippet) && AppleName(t.snippet).Contains(term));
            if(lyric!=null && !discs.SelectMany(d=>d.tracks).Any(t=>ApplePair(t.title,t.artist)==ApplePair(lyric.title,lyric.artist))
                && AppleName(lyric.title)!=term){
                // The store's keyword index often has no match for a line of lyrics.
                // Resolve the native track by title and require an exact credit match.
                try{
                    var supplement=await AppleLookup("find",lyric.title,token);
                    foreach(var d in supplement.albums.Cast<AppleDisc>()){
                        if(!d.tracks.Any(t=>ApplePair(t.title,t.artist)==ApplePair(lyric.title,lyric.artist)))continue;
                        var old=discs.FirstOrDefault(x=>x.id==d.id);
                        if(old==null){discs.Add(d.Copy());page.apple[d.id]=supplement.apple[d.id];}
                        else old.tracks=old.tracks.Concat(d.Copy().tracks).GroupBy(x=>x.id).Select(g=>g.First()).ToArray();
                    }
                }catch(Exception){token.ThrowIfCancellationRequested();}
            }
            if(AppleName(hits.artist)==term)
                page.artists=page.artists.OrderByDescending(a=>AppleName(a.name)==term).ToArray();
            var ranked=new List<AppleDisc>();
            foreach(var h in hits.albums){
                string key=ApplePair(h.title,h.artist);
                var disc=discs.FirstOrDefault(x=>ApplePair(x.title,x.artist)==key);
                if(disc==null){
                    disc=new AppleDisc{id=ClientId(key),storeId="",title=h.title,artist=h.artist,
                        temporary=true,year="",market=Region(),tracks=new AppleTrack[0]};
                    discs.Add(disc);
                }
                disc.clientMatch=true;
                ranked.Add(disc);
            }
            foreach(var h in hits.songs){
                string key=ApplePair(h.title,h.artist);
                foreach(var d in discs){
                    var t=d.tracks.FirstOrDefault(x=>ApplePair(x.title,x.artist)==key);
                    if(t==null)continue;
                    if(!String.IsNullOrEmpty(h.snippet)&&AppleName(h.snippet).Contains(term))t.snippet=h.snippet;
                    ranked.Add(d);
                }
            }
            discs=ranked.Concat(discs).Distinct().ToList();
        }
        token.ThrowIfCancellationRequested();
        // Link artwork only by a stable ID or a unique album + artist match.
        // Never promote a name match to a favorite or a playable library ID.
        var art=library.Where(a=>!String.IsNullOrEmpty(a.cover)).ToList();
        var byPair=art.ToLookup(a=>ApplePair(a.title,a.artist));
        var byStore=art.Where(a=>a.storeAlbum!=0).ToLookup(a=>a.storeAlbum.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach(var d in discs){
            d.cover=byStore[d.storeId].Select(a=>a.cover).FirstOrDefault();
            if(d.cover!=null||String.IsNullOrWhiteSpace(d.artist))continue;
            var matches=byPair[ApplePair(d.title,d.artist)];
            if(matches.Count()==1)d.cover=matches.First().cover;
        }
        page.albums=discs.Cast<object>().ToArray();
        return page;
    }
}

internal sealed partial class Shelf {
    Task<MusicClient.SearchPage> ClientResults(string value,CancellationToken token){
        if(verify || changingAlbum || pendingAppleAlbums.Count!=0 || !transportCommands.Wait(0))return null;
        int before=request;
        var started=System.Diagnostics.Stopwatch.StartNew();
        var ready=new TaskCompletionSource<MusicClient.SearchPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task.Run(()=>{
            try{
                MusicClient.SearchMinimized(value,()=>token.IsCancellationRequested||before!=request||started.ElapsedMilliseconds>=2550,
                    page=>ready.TrySetResult(page));
            }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
            finally{
                transportCommands.Release();
                ready.TrySetResult(null);
            }
        });
        return WaitForClient(ready.Task,token);
    }
    static async Task<MusicClient.SearchPage> WaitForClient(Task<MusicClient.SearchPage> result,CancellationToken token){
        // A hung automation provider must not block the store response.
        if(await Task.WhenAny(result,Task.Delay(2600,token))!=result)return null;
        return await result;
    }
}
#endif
