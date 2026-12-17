using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class Shelf
{
    MediaState lastMedia;
    bool pollAgain, confirmAgain, readingRepeat;
    DateTime nextRepeatRead;
    int repeatGeneration;
    string repeatMode;

    // Playback notifications can arrive while a previous WinRT call is in flight.
    // Coalesce bursts, but always read the most recent state before going idle.
    async Task PollMedia(bool confirm=false)
    {
        if(source.Length==0 || IsDirect(source) || source=="files" || IsDisposed || Disposing)return;
        if(polling){
            pollAgain=true;
            confirmAgain|=confirm;
            return;
        }
        polling=true;
        try{
            int revision=sourceRevision;
            MediaState state;
            try {state=source=="apple"?await Playback.State(albums):await Playback.LocalState(source);}
            catch(Exception ex){Debug.WriteLine(ex);return;}
            if(state==null || revision!=sourceRevision || IsDisposed || Disposing)return;
            if(albumQueueId!=state.albumId)albumQueueId=null;
            songTitle=state.title;
            if(lyrics!=null)lyrics.SetSong(songTitle);
            if(embeddedLyrics!=null)embeddedLyrics.SetSong(songTitle);
            if(state.repeatEligible){
                state.repeatMode=repeatMode;
                state.canRepeat=repeatMode!=null;
            }
            if(!state.SameDisplay(lastMedia)){
                lastMedia=state;
                Post(new {type="media",state});
            }else if(confirm)Post(new {type="playbackCheck",playing=state.playing,id=state.albumId});
            if(state.repeatEligible)RefreshRepeatMode();
        }finally{
            polling=false;
            if(pollAgain && !IsDisposed && !Disposing){
                bool requested=confirmAgain;
                pollAgain=confirmAgain=false;
                BeginInvoke((Action)(async delegate {await PollMedia(requested);}));
            }
        }
    }

    // Reading the native repeat button involves a cross-process UI Automation
    // query. Never put it on the path to confirming that audio has started.
    async void RefreshRepeatMode()
    {
        if(readingRepeat || DateTime.UtcNow<nextRepeatRead)return;
        readingRepeat=true;
        int generation=repeatGeneration;
        try{
            string mode=await Task.Run(()=>MusicClient.RepeatMode());
            if(IsDisposed || Disposing || generation!=repeatGeneration)return;
            nextRepeatRead=DateTime.UtcNow.AddSeconds(2);
            repeatMode=mode;
            if(lastMedia!=null && lastMedia.repeatEligible && lastMedia.repeatMode!=mode){
                lastMedia.repeatMode=mode;
                lastMedia.canRepeat=mode!=null;
                Post(new {type="repeatState",mode});
            }
        }catch(Exception ex){Debug.WriteLine(ex);}
        finally{readingRepeat=false;}
    }

    int mediaQueued;
    void QueueMediaUpdate(){
        if(Interlocked.Exchange(ref mediaQueued,1)!=0)return;
        try{BeginInvoke((Action)(async delegate{
            Interlocked.Exchange(ref mediaQueued,0);
            if(!IsDisposed && !Disposing)await PollMedia();
        }));}catch(InvalidOperationException){}
    }
}
