using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using Windows.Media.Playback;

// Compile the harness into the build directory to use the shipped WebView resources.
internal class WindowsPlayback {
    static readonly BindingFlags fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static Form form;
    static Type type;
    static string profile;
    static object Field(string name){return type.GetField(name,fields).GetValue(form);}
    static async Task<string> JS(string code){return await ((WebView2)Field("view")).CoreWebView2.ExecuteScriptAsync(code);}
    static async Task Open(){
        form=(Form)Activator.CreateInstance(type,new object[]{true});
        type.GetField("profile",fields).SetValue(form,profile);
        form.Show();
        for(int i=0;i<200;i++){
            await Task.Delay(100);
            if((bool)Field("ready") && !(bool)Field("scanningFiles") && await JS("source==='files'")=="true")return;
        }
        throw new Exception("WebView local library failed to start");
    }
    static async Task Test(string[] args){
        profile=Path.Combine(Path.GetTempPath(),"ShelfPlayback-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(profile);
        type=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Self Coverflow.exe")).GetType("Shelf",true);
        await Open();
        await (Task)type.GetMethod("ScanFiles",fields).Invoke(form,new object[]{new[]{Path.GetFullPath(args[0])}});
        await JS(File.ReadAllText(args[1])+";true");
        bool mp3=false,flac=false;
        for(int i=0;i<400;i++){
            await Task.Delay(100);
            var player=Field("filePlayer") as MediaPlayer;
            if(player!=null && player.PlaybackSession.Position.TotalSeconds>.25){
                var album=await JS("media.album");
                if(album=="\"MP3\"")mp3=true;
                if(album=="\"FLAC\"")flac=true;
            }
            var result=await JS("window.checkResult || ''");
            if(result=="\"pass\"" && mp3 && flac)break;
            if(result!="\"\"" && result!="\"pass\"")throw new Exception(result);
            if(i==399)throw new Exception("Timeout: "+await JS("window.checkStep")+", position "+mp3+"/"+flac);
        }
        form.Close();await Open();
        for(int i=0;i<100;i++){
            if(await JS("all.length===4")=="true")break;
            if(i==99)throw new Exception("Library did not restore");
            await Task.Delay(100);
        }
        form.Close();
        Console.WriteLine("PASS: UI, MP3 and FLAC playback position, artwork and restored library.");
    }
    [STAThread] static void Main(string[] args){
        Application.EnableVisualStyles();
        var timer=new System.Windows.Forms.Timer{Interval=50};
        timer.Tick+=async delegate{
            timer.Stop();
            try{await Test(args);}catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
            finally{Application.ExitThread();}
        };
        timer.Start();Application.Run();
    }
}
