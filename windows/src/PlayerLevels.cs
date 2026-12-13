using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Read playback peaks and the output gain. Never change volume or capture audio.
internal sealed class PlayerLevels : IDisposable
{
    const ComInterfaceType Unknown=ComInterfaceType.InterfaceIsIUnknown;
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMEnumerator {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(Unknown)]
    interface Devices {void EnumAudioEndpoints(int flow,uint mask,out Collection items);}
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(Unknown)]
    interface Collection {void GetCount(out uint n);void Item(uint i,out Device output);}
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(Unknown)]
    interface Device {void Activate(ref Guid iid,uint ctx,IntPtr data,[MarshalAs(UnmanagedType.IUnknown)]out object result);}
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(Unknown)]
    interface Manager {void Skip1();void Skip2();void GetSessionEnumerator(out Sessions items);}
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(Unknown)]
    interface Sessions {void GetCount(out int n);void GetSession(int i,[MarshalAs(UnmanagedType.IUnknown)]out object session);}
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(Unknown)]
    interface Session {
        void GetState(out int state);
        void Skip2();void Skip3();void Skip4();void Skip5();void Skip6();void Skip7();
        void Skip8();void Skip9();void Skip10();void Skip11();
        void GetProcessId(out uint id);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(Unknown)]
    interface Meter {void GetPeakValue(out float value);}
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(Unknown)]
    interface OutputVolume {
        void Skip1();void Skip2();void Skip3();void Skip4();void Skip5();void Skip6();
        void GetMasterVolumeLevelScalar(out float value);
        void Skip8();void Skip9();void Skip10();void Skip11();void Skip12();
        void GetMute(out int muted);
    }
    sealed class Input {
        internal Meter meter;
        internal OutputVolume output;
        internal float gain=1;
        internal void ReadGain(){
            if(output==null)return;
            try{
                int muted;float volume;
                output.GetMute(out muted);output.GetMasterVolumeLevelScalar(out volume);
                gain=muted!=0?0:volume;
            }catch(COMException){gain=1;}
        }
    }
    readonly List<Input> meters=new List<Input>();
    int tick;
    internal int Gain {get;private set;}
    static void Release(object o){if(o!=null && Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
    public void Dispose(){foreach(var input in meters){Release(input.meter);Release(input.output);}meters.Clear();tick=0;}
    internal int Count {get{return meters.Count;}}
    static bool Owns(uint pid,string player,HashSet<int> browser){
        if(pid==0 || pid>int.MaxValue)return false;
        if(Shelf.IsDirect(player))return browser.Contains((int)pid);
        try{
            using(var proc=Process.GetProcessById((int)pid)){
                string name=proc.ProcessName.ToLowerInvariant();
                switch(player){
                    case "apple":return name=="applemusic" || name=="amplibraryagent";
                    case "qq":return name=="qqmusic" || name=="qqmusicplayer";
                    case "kugou":return name=="kugou" || name=="kgmusic";
                    case "spotify":return name=="spotify";
                    case "cloudmusic":return name=="cloudmusic" || name=="cloudmusicplayer";
                }
            }
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        return false;
    }
    internal void Scan(string player,HashSet<int> browser){
        Dispose();
        Devices devices=null;Collection outputs=null;
        try{
            devices=(Devices)new MMEnumerator();
            devices.EnumAudioEndpoints(0,1,out outputs);
            uint count;outputs.GetCount(out count);
            for(uint i=0;i<count;i++){
                Device device=null;object manager=null;Sessions sessions=null;
                try{
                    outputs.Item(i,out device);
                    Guid id=typeof(Manager).GUID;
                    device.Activate(ref id,23,IntPtr.Zero,out manager);
                    ((Manager)manager).GetSessionEnumerator(out sessions);
                    int n;sessions.GetCount(out n);
                    for(int j=0;j<n;j++){
                        object raw=null;
                        try{
                            sessions.GetSession(j,out raw);
                            uint pid;((Session)raw).GetProcessId(out pid);
                            if(!Owns(pid,player,browser))continue;
                            var meter=raw as Meter;
                            if(meter!=null){
                                var entry=new Input{meter=meter};
                                meters.Add(entry);raw=null;
                                try{
                                    object output;var iid=typeof(OutputVolume).GUID;
                                    device.Activate(ref iid,23,IntPtr.Zero,out output);
                                    entry.output=(OutputVolume)output;
                                }catch(COMException){}
                            }
                        }catch(COMException){}finally{Release(raw);}
                    }
                }catch(COMException ex){Debug.WriteLine(ex);}finally{Release(sessions);Release(manager);Release(device);}
            }
        }finally{Release(outputs);Release(devices);}
    }
    internal int Peak(){
        float max=0,gain=0;
        bool refresh=tick++%4==0;
        foreach(var input in meters){
            if(refresh)input.ReadGain();
            try{
                float value;input.meter.GetPeakValue(out value);
                if(value*input.gain>=max*gain){max=value;gain=input.gain;}
            }
            catch(COMException){}
        }
        Gain=(int)Math.Round(gain*1000);
        return (int)Math.Round(Math.Min(1,max)*1000);
    }
}

internal sealed partial class Shelf
{
    CancellationTokenSource meterSession;
    int meterPending;
    void StopLevelMeter(){
        if(meterSession!=null)meterSession.Cancel();
        meterSession=null;
    }
    async void StartLevelMeter(){
        if(!bottomActive || meterSession!=null)return;
        string player=source;
        var session=meterSession=new CancellationTokenSource();
        var token=session.Token;
        try{
            var browser=IsDirect(player)?new HashSet<int>(view.CoreWebView2.Environment.GetProcessInfos().Select(x=>x.ProcessId)):new HashSet<int>();
            await Task.Run(()=>{
                using(var levels=new PlayerLevels()){
                    var clock=Stopwatch.StartNew();
                    long scan=0;int sent=-1,sentGain=-1;
                    while(!token.IsCancellationRequested){
                        if(clock.ElapsedMilliseconds>=scan){
                            levels.Scan(player,browser);
                            scan=clock.ElapsedMilliseconds+(levels.Count==0?750:12000);
                        }
                        int peak=levels.Peak(),gain=levels.Gain;
                        if(peak==0)scan=Math.Min(scan,clock.ElapsedMilliseconds+1600);
                        if((peak>0 || peak!=sent || gain!=sentGain) && !token.IsCancellationRequested && Interlocked.Exchange(ref meterPending,1)==0){
                            sent=peak;sentGain=gain;
                            BeginInvoke((Action)delegate{
                                Interlocked.Exchange(ref meterPending,0);
                                if(!token.IsCancellationRequested && bottomActive && player==source)
                                    Post(new {type="bottomLevel",peak,gain});
                            });
                        }
                        if(token.WaitHandle.WaitOne(levels.Count==0?200:33))break;
                    }
                }
            });
        }catch(Exception ex){Debug.WriteLine(ex);}
        finally{if(meterSession==session)meterSession=null;session.Dispose();}
    }
}
