// Compile in the staged application's directory with .NET Framework csc.exe.
// Uses the shipped Windows Forms pane, with no WebView navigation or media playback.
using System;
using System.Reflection;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class LyricsPaneTest {
    const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object Field(object obj,string name){return obj.GetType().GetField(name,Flags).GetValue(obj);}
    static void Set(object obj,string name,object value){obj.GetType().GetField(name,Flags).SetValue(obj,value);}
    static object Call(object obj,string name,params object[] args){
        return obj.GetType().GetMethod(name,Flags).Invoke(obj,args);
    }
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Send(Form owner,string cmd){((Task)Call(owner,"Command",cmd)).GetAwaiter().GetResult();}
    static void Frame(Form owner,string provider,int index,string key,string[] lines){
        Send(owner,"lyricsFrame:"+new JavaScriptSerializer().Serialize(new {source=provider,title="Test",first=index,key,lines}));
    }
    [STAThread] static int Main(string[] args){
        try{
            var exe=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Self Coverflow.exe"));
            var shelf=exe.GetType("Shelf",true);
            bool local=args.Length>0;
            var providers=local?new[]{"files"}:new[]{"netease","qqweb","kgweb","cloudmusic","qq","kugou","spotify"};
            using(var owner=(Form)Activator.CreateInstance(shelf,new object[]{true})){
                foreach(var id in providers){
                    Set(owner,"source",id);
                    using(var pane=(Form)Call(owner,"NewLyricsPane",true)){
                        Set(owner,"lyrics",pane);
                        pane.ShowInTaskbar=false;pane.Opacity=0;
                        Check((bool)Field(pane,"external"),"Unexpected Apple lyrics source");
                        Call(pane,"Start",false,owner);
                        Send(owner,"lyrics:instant");
                        Check(pane.Visible && !(bool)Field(owner,"miniMode") && !((Timer)Field(pane,"poll")).Enabled,"Unexpected mode");
                        Frame(owner,id,0,"s1",new[]{"First","Second","Third"});
                        Check((string)Field(pane,"song")=="Test","Missing title");
                        if(!local){
                            Frame(owner,id,1,"s1",null);
                            Frame(owner,"unrelated",0,"s2",new[]{"Wrong"});
                            Check((int)Field(pane,"first")==1 && ((string[])Field(pane,"lines"))[1]=="Second","Late update");
                            if(id=="netease" || id=="qqweb" || id=="kgweb"){
                                string request="";
                                Set(pane,"externalSeek",(Action<string,int>)((key,row)=>request+=key+"-"+row));
                                float scale=(float)Field(pane,"scale");
                                var mouse=new MouseEventArgs(MouseButtons.Left,1,(int)(54*scale),(int)(48*scale),0);
                                Call(pane,"OnMouseDown",mouse);Call(pane,"OnMouseUp",mouse);
                                Call(pane,"OnMouseDown",mouse);
                                Frame(owner,id,0,"s2",new[]{"New"});
                                Call(pane,"OnMouseUp",mouse);
                                Check(request=="s1-1","Unexpected seek: "+request);
                            }else Check((string)Field(pane,"externalKey")=="","Desktop lyrics must be read-only");
                            Frame(owner,id,-1,"",new string[0]);
                        }
                        Check(((string[])Field(pane,"lines")).Length==0 && (int)Field(pane,"first")==-1,"Song retained");
                        pane.Close();
                    }
                }
            }
            Console.WriteLine("PASS native pane, source isolation, selection and updates: "+String.Join(", ",providers));
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}