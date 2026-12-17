using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

internal sealed class MediaState
{
    public bool available, playing, paused, canPlay, canPause;
    public string title="", album="", artist="";
    public string albumId, artwork, repeatMode, albumArtist;
    public bool canStep, canRepeat;
    public bool? canNext,canPrevious;
    internal bool repeatEligible;
    internal bool SameDisplay(MediaState other){
        return other!=null && available==other.available && playing==other.playing && paused==other.paused &&
            canPlay==other.canPlay && canPause==other.canPause && canStep==other.canStep &&
            canRepeat==other.canRepeat && canNext==other.canNext && canPrevious==other.canPrevious &&
            title==other.title && album==other.album && artist==other.artist && albumArtist==other.albumArtist &&
            albumId==other.albumId && repeatMode==other.repeatMode && artwork==other.artwork;
    }
}

internal static class Playback
{
    static Task<T> AsTask<T>(Windows.Foundation.IAsyncOperation<T> operation)
    {
        var result = new TaskCompletionSource<T>();
        operation.Completed = delegate(Windows.Foundation.IAsyncOperation<T> op, Windows.Foundation.AsyncStatus status)
        {
            try {
                if (status == Windows.Foundation.AsyncStatus.Canceled) result.TrySetCanceled();
                else result.TrySetResult(op.GetResults());
            } catch (Exception ex) { result.TrySetException(ex); }
        };
        return result.Task;
    }
    static GlobalSystemMediaTransportControlsSessionManager manager;
    static GlobalSystemMediaTransportControlsSession observed;
    internal static Action Changed;
    static string localArtKey,localArt;
    static int artRevision,cachedRevision;
    static void MediaChanged(GlobalSystemMediaTransportControlsSession s,MediaPropertiesChangedEventArgs args){
        System.Threading.Interlocked.Increment(ref artRevision);Notify();
    }
    static void InfoChanged(GlobalSystemMediaTransportControlsSession s,PlaybackInfoChangedEventArgs args){Notify();}
    static void Notify(){var handler=Changed;if(handler!=null)handler();}
    static string artKey, artData;
    internal static Album MatchAlbum(List<Album> albums,MediaState s)
    {
        if(String.IsNullOrWhiteSpace(s.title)) return null;
        Func<string,string,bool> same=(a,b)=>!String.IsNullOrWhiteSpace(a) && String.Equals(a.Trim(),(b??"").Trim(),StringComparison.OrdinalIgnoreCase);
        var candidates=albums.Where(a=>same(a.title,s.album)).ToList();
        string key=Album.TrackKey(s.title,s.artist);
        // An exact track disambiguates two editions with the same album credit.
        var found=candidates.Where(a=>a.songs.Contains(key)).Take(2).ToList();
        if(found.Count==1) return found[0];
        found=candidates.Where(a=>same(a.artist,s.albumArtist) || same(a.artist,s.artist)).Take(2).ToList();
        if(found.Count==1) return found[0];
        // A title alone (e.g. "Greatest Hits") must not resume another
        // artist's album. Retain a fallback for missing or compound credits.
        if(candidates.Count==1 && (String.IsNullOrWhiteSpace(s.artist) && String.IsNullOrWhiteSpace(s.albumArtist)
            || candidates[0].TrackIndex(s.title,s.artist)>=0))return candidates[0];
        if(!String.IsNullOrWhiteSpace(s.album)) return null;
        found=albums.Where(a=>a.songs.Contains(key)).Take(2).ToList();
        return found.Count==1?found[0]:null;
    }
    static string ThumbnailMime(byte[] data){
        if(data==null || data.Length<12)return null;
        if(data[0]==0xff && data[1]==0xd8 && data[2]==0xff)return "image/jpeg";
        if(BitConverter.ToUInt64(data,0)==0x0a1a0a0d474e5089UL)return "image/png";
        var signature=System.Text.Encoding.ASCII.GetString(data,0,12);
        if(signature.StartsWith("GIF87a",StringComparison.Ordinal) || signature.StartsWith("GIF89a",StringComparison.Ordinal))return "image/gif";
        if(signature.StartsWith("RIFF",StringComparison.Ordinal) && signature.EndsWith("WEBP",StringComparison.Ordinal))return "image/webp";
        return null;
    }
    static async Task<string> ReadArtwork(IRandomAccessStreamReference reference)
    {
        if(reference==null) return null;
        using(var stream=await AsTask<IRandomAccessStreamWithContentType>(reference.OpenReadAsync())) {
            if(stream.Size==0 || stream.Size>4*1024*1024) return null;
            using(var reader=new DataReader(stream.GetInputStreamAt(0))) {
                uint size=await AsTask<uint>(reader.LoadAsync((uint)stream.Size));
                var data=new byte[size];reader.ReadBytes(data);
                if(size!=stream.Size)return null;
                string mime=ThumbnailMime(data);
                return mime==null?null:"data:"+mime+";base64,"+Convert.ToBase64String(data);
            }
        }
    }
    internal static bool MatchesSource(string id,string source)
    {
        string name=(id??"").ToLowerInvariant();
        switch(source){
            case "spotify":return name.Contains("spotify");
            case "cloudmusic":return name.Contains("cloudmusic") || name.Contains("neteasemusic") || name.Contains("网易云音乐") || name.Contains("網易雲音樂");
            case "qq":return name.Contains("qqmusic") || name.Contains("qq音乐") || name.Contains("qq音樂");
            case "kugou":return name.Contains("kugou") || name.Contains("酷狗") || name.EndsWith("kgmusic.exe");
            case "apple":return name.StartsWith("appleinc.applemusicwin_");
            default:return false;
        }
    }
    static async Task<GlobalSystemMediaTransportControlsSession> Session(string source="apple")
    {
        if(manager==null){
            var requested=await AsTask<GlobalSystemMediaTransportControlsSessionManager>(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            if(manager==null){
                manager=requested;
                manager.SessionsChanged+=delegate{System.Threading.Interlocked.Increment(ref artRevision);Notify();};
            }
        }
        var sessions=manager.GetSessions().Where(s=>MatchesSource(s.SourceAppUserModelId,source)).ToList();
        var session=sessions.Count<=1?sessions.FirstOrDefault():sessions.FirstOrDefault(s=>s.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)??sessions[0];
        if(Changed!=null && !Object.ReferenceEquals(session,observed)){
            if(observed!=null){observed.MediaPropertiesChanged-=MediaChanged;observed.PlaybackInfoChanged-=InfoChanged;}
            observed=session;
            if(session!=null){session.MediaPropertiesChanged+=MediaChanged;session.PlaybackInfoChanged+=InfoChanged;}
        }
        return session;
    }
    internal static async Task<MediaState> LocalState(string source)
    {
        var session=await Session(source);
        if(session==null)return new MediaState();
        int revision=artRevision;
        var p=await AsTask<GlobalSystemMediaTransportControlsSessionMediaProperties>(session.TryGetMediaPropertiesAsync());
        if(p==null)return new MediaState();
        string key=String.Join("\n",source,p.Title,p.Artist,p.AlbumTitle,p.AlbumArtist);
        if(revision!=artRevision)return null;
        if(key!=localArtKey || revision!=cachedRevision || localArt==null){
            string thumbnail=null;
            try{thumbnail=await ReadArtwork(p.Thumbnail);}
            catch(Exception ex){Debug.WriteLine(ex);}
            // A newer media event has already queued another read. Discard
            // both the stale labels and the stale thumbnail together.
            if(revision!=artRevision)return null;
            if(thumbnail!=null || localArtKey!=key)localArt=thumbnail;
            localArtKey=key;
            // Keep the same track's last image through transient null reads,
            // but retry on the next poll even if Windows emits no new event.
            cachedRevision=thumbnail==null?-1:revision;
        }
        var info=session.GetPlaybackInfo();
        var controls=info.Controls;
        return new MediaState {
            available=true,playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            paused=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused,
            title=p.Title,album=p.AlbumTitle,albumArtist=p.AlbumArtist,artist=p.Artist,artwork=localArt,
            canPlay=controls.IsPlayEnabled || controls.IsPlayPauseToggleEnabled,
            canPause=controls.IsPauseEnabled || controls.IsPlayPauseToggleEnabled,canNext=controls.IsNextEnabled,
            canPrevious=controls.IsPreviousEnabled,canRepeat=controls.IsRepeatEnabled && info.AutoRepeatMode.HasValue,
            repeatMode=info.AutoRepeatMode==Windows.Media.MediaPlaybackAutoRepeatMode.Track?"one":
                info.AutoRepeatMode==Windows.Media.MediaPlaybackAutoRepeatMode.List?"album":"off"
        };
    }
    internal static async Task<bool> ControlLocal(string source,string command)
    {
        var session=await Session(source);
        if(session==null)return false;
        var info=session.GetPlaybackInfo();
        var c=info.Controls;
        switch(command){
            case "nextTrack":return c.IsNextEnabled && await AsTask<bool>(session.TrySkipNextAsync());
            case "previousTrack":return c.IsPreviousEnabled && await AsTask<bool>(session.TrySkipPreviousAsync());
            case "pause":
                if(info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)return true;
                return c.IsPauseEnabled?await AsTask<bool>(session.TryPauseAsync()):
                    c.IsPlayPauseToggleEnabled && await AsTask<bool>(session.TryTogglePlayPauseAsync());
            case "resume":return info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ||
                (c.IsPlayEnabled?await AsTask<bool>(session.TryPlayAsync()):
                c.IsPlayPauseToggleEnabled && await AsTask<bool>(session.TryTogglePlayPauseAsync()));
            case "repeatAlbum":case "repeatOne":case "repeatOff":
                var mode=command=="repeatAlbum"?Windows.Media.MediaPlaybackAutoRepeatMode.List:
                    command=="repeatOne"?Windows.Media.MediaPlaybackAutoRepeatMode.Track:Windows.Media.MediaPlaybackAutoRepeatMode.None;
                return c.IsRepeatEnabled && await AsTask<bool>(session.TryChangeAutoRepeatModeAsync(mode));
            default:return false;
        }
    }
    internal static async Task<MediaState> State(List<Album> library=null,bool includeArtwork=true)
    {
        var s=await Session();
        if(s==null) return new MediaState();
        var p=await AsTask<GlobalSystemMediaTransportControlsSessionMediaProperties>(s.TryGetMediaPropertiesAsync());
        if(p==null)return new MediaState();
        var i=s.GetPlaybackInfo();
        var state=new MediaState {available=true,playing=i.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            paused=i.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused,
            canPlay=i.Controls.IsPlayEnabled,canPause=i.Controls.IsPauseEnabled,title=p.Title,album=p.AlbumTitle,artist=p.Artist,albumArtist=p.AlbumArtist};
        // The idle Apple Music session sometimes advertises a localized UI label as a track.
        if(!state.playing && String.IsNullOrWhiteSpace(state.album) &&
           (String.IsNullOrWhiteSpace(state.artist) || state.artist=="Apple Music") &&
           new[]{"未在播放","未播放","尚未播放","Not Playing","Nothing Playing"}.Contains((state.title??"").Trim(),StringComparer.OrdinalIgnoreCase))
            return new MediaState();
        if(String.IsNullOrWhiteSpace(state.album) && !String.IsNullOrWhiteSpace(state.artist)) {
            // Apple Music for Windows often puts both fields in its artist string.
            int at=state.artist.IndexOf(" — ",StringComparison.Ordinal);
            if(at>0) {state.album=state.artist.Substring(at+3).Trim();state.artist=state.artist.Substring(0,at).Trim();}
        }
        if(library!=null && !String.IsNullOrWhiteSpace(state.title)) {
            var match=MatchAlbum(library,state);
            state.albumId=match==null?null:match.id;
            if(includeArtwork && match!=null && match.TrackIndex(state.title,state.artist)>=0) {
                state.canStep=match.tracks.Count>1;
                state.repeatEligible=true;
            }
            if(includeArtwork && (match==null || String.IsNullOrEmpty(match.cover))) {
                var key=Album.TrackKey(state.title,state.artist)+"\n"+state.album;
                if(key!=artKey || artData==null) {
                    try { artData=await ReadArtwork(p.Thumbnail);artKey=key; } catch {artData=null;}
                }
                state.artwork=artData;
            }
        }
        return state;
    }
    internal static async Task<bool> Toggle()
    {
        var s=await Session();
        if(s==null) return false;
        return s.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
            ? await AsTask<bool>(s.TryPauseAsync()) : await AsTask<bool>(s.TryPlayAsync());
    }

    internal static async Task<bool> Resume()
    {
        var session=await Session();
        return session!=null && await AsTask<bool>(session.TryPlayAsync());
    }

    internal static async Task<GlobalSystemMediaTransportControlsSession> PlayingSession()
    {
        var session=await Session();
        return session!=null && session.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing?session:null;
    }

    internal static async Task<double> TrackPosition()
    {
        // WinUI can replace the scrubber between finding it and reading
        // its value. Treat that just like an absent control.
        try{
            double position=await Task.Run(()=>MusicClient.Scrubber());
            if(position>=0 && !Double.IsInfinity(position))return position;
        }catch(Exception e){Debug.WriteLine(e.GetType().Name);}
        try{
            var session=await Session();
            var timeline=session==null?null:session.GetTimelineProperties();
            return timeline==null?-1:timeline.Position.TotalSeconds;
        }catch(Exception e){Debug.WriteLine(e.GetType().Name);return -1;}
    }

    internal static async Task<bool> PauseForSwitch(Func<bool> cancelled)
    {
        var session=await Session();
        if(cancelled())return false;
        var playing=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if(session==null || session.GetPlaybackInfo().PlaybackStatus!=playing)return true;
        if(!await AsTask<bool>(session.TryPauseAsync()))return session.GetPlaybackInfo().PlaybackStatus!=playing;
        // Apple Music can acknowledge the command before publishing the paused state.
        var wait=Stopwatch.StartNew();
        while(!cancelled() && session.GetPlaybackInfo().PlaybackStatus==playing){
            if(wait.ElapsedMilliseconds>=1500)return false;
            await Task.Delay(40);
        }
        return !cancelled();
    }
}
