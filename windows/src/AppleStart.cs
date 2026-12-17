#if !LOCAL_FILES
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

// An Apple Music session can report Playing while the stream is still at zero.
// Only a newly requested album, continuously stuck on its first track, may retry.
internal sealed class AppleStart {
    internal enum Result { Wait, Started, Stopped, Retry, Timeout }
    double previous=-1;
    long zeroSince=-1;
    bool retryAllowed,seenPlaying;
    internal AppleStart(bool newQueue){retryAllowed=newQueue;}
    internal static bool Matches(Album album,int requested,MediaState state){
        return state.albumId==album.id && (requested<0 || album.TrackIndex(state.title,state.artist)==requested);
    }
    internal Result Observe(long ms,bool target,bool playing,bool paused,bool first,double position){
        if(ms>=24000)return Result.Timeout;
        if(!target || !playing){
            if(seenPlaying && (!target || paused))return Result.Stopped;
            zeroSince=-1;
            previous=-1;
            return Result.Wait;
        }
        seenPlaying=true;
        if(!first)retryAllowed=false;
        if(position<0 || Double.IsNaN(position) || Double.IsInfinity(position)){
            previous=-1;
            zeroSince=-1;
            return Result.Wait;
        }
        if(previous>=0 && position>previous)return Result.Started;
        previous=position;
        if(position>0)retryAllowed=false;
        if(retryAllowed){
            if(zeroSince<0)zeroSince=ms;
            if(ms-zeroSince>=9000){
                retryAllowed=false;
                return Result.Retry;
            }
        }
        return Result.Wait;
    }
}

internal sealed partial class Shelf {
    async Task ConfirmAppleStart(Album album,int requested,bool newQueue,int serial,int token,Stopwatch startClock){
        var elapsed=Stopwatch.StartNew();
        Func<bool> superseded=()=>Volatile.Read(ref request)!=token || IsDisposed || Disposing || source!="apple";
        Func<bool> cancelled=()=>superseded() || startClock.ElapsedMilliseconds>=42000;
        // Replaying the album would start track one instead of the selected song.
        var watch=new AppleStart(newQueue && requested<0);
        try{
            while(!cancelled()){
                var s=await Playback.State(albums,false);
                if(cancelled())break;
                bool target=AppleStart.Matches(album,requested,s);
                double position=target && s.playing?await Playback.TrackPosition():-1;
                if(cancelled())break;
                // WinRT can briefly drop metadata during buffering. Do not
                // mistake an empty sample for a switch to a different album.
                bool unavailable=!s.available || String.IsNullOrWhiteSpace(s.title);
                var decision=watch.Observe(elapsed.ElapsedMilliseconds,target || unavailable,target && s.playing,s.paused,
                    album.TrackIndex(s.title,s.artist)==0,position);
                if(decision==AppleStart.Result.Started){
                    if(newQueue)albumQueueId=album.id;
                    Post(new {type="albumProgress",serial,id=album.id});
                    return;
                }
                if(decision==AppleStart.Result.Stopped){
                    Post(new {type="playFailed",serial,message=""});
                    return;
                }
                if(decision==AppleStart.Result.Timeout)break;
                if(decision==AppleStart.Result.Retry && transportCommands.Wait(0)){
                    try{
                        var session=await Playback.PlayingSession();
                        if(session==null || cancelled())continue;
                        var live=await Playback.State(albums,false);
                        if(!cancelled() && live.playing && live.albumId==album.id && live.title==s.title)
                            await Task.Run(()=>MusicClient.RetryVisibleAlbum(album,()=>cancelled() ||
                                session.GetPlaybackInfo().PlaybackStatus!=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing));
                    }finally{transportCommands.Release();}
                }
                await Task.Delay(elapsed.ElapsedMilliseconds<2500?400:850);
            }
        }catch(Exception ex){Debug.WriteLine(ex.GetType().Name);}
        if(!superseded())Post(new {type="playFailed",serial,message=Edition.Text(
            "Apple Music 未确认播放进度，请重试","Apple Music did not confirm playback progress. Try again")});
    }
}

internal static partial class MusicClient {
    internal static bool RetryVisibleAlbum(Album album,Func<bool> cancelled){
        var root=MainWindow();
        if(root==null || cancelled())return false;
        var header=FavoriteHeader(root,album);
        var button=Id(header,"PlayButtonElement");
        if(button==null || !(button.CurrentName=="播放" || button.CurrentName=="Play"))return false;
        int pid;
        GetWindowThreadProcessId(GetForegroundWindow(),out pid);
        if(pid==root.CurrentProcessId || cancelled() || Scrubber()!=0)return false;
        return !cancelled() && Invoke(button);
    }
}
#endif
