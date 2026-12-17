// Isolated WinUI accessibility shapes. No commands are sent to a music client.
// Compile with the .NET Framework x64 compiler and WPF + Shelf.UIAutomation.dll.
// Run the fixture with the path to a built player edition as its argument.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using NativeUI;

static class AppleDialogTest {
    static int failed;
    const string Question="确定要从资料库删除这些项目吗？";
    const string Explanation="这将从你所有使用云端音乐资料库的设备中删除这些项目。";

    // Model the WinUI in-window Popup, not a second WPF HWND.
    sealed class MockPanel : StackPanel {
        readonly string automationClass;
        internal MockPanel(string name){automationClass=name;}
        sealed class Peer : FrameworkElementAutomationPeer {
            internal Peer(MockPanel owner) : base(owner){}
            protected override string GetClassNameCore(){return ((MockPanel)Owner).automationClass;}
            protected override bool IsControlElementCore(){return true;}
        }
        protected override AutomationPeer OnCreateAutomationPeer(){return new Peer(this);}
    }
    static T Named<T>(T control,string id,string name) where T : FrameworkElement {
        AutomationProperties.SetAutomationId(control,id);
        AutomationProperties.SetName(control,name);
        return control;
    }
    static MockPanel Prompt(string scenario,RoutedEventHandler onPrimary=null){
        string title=scenario=="question"?"确定要从播放列表删除这些项目吗？":Question;
        string body=scenario=="files"?"这也将删除电脑上的文件。":Explanation;
        string action=scenario=="download"?"移除下载": "从资料库删除";
        string cancel="取消";
        if(scenario=="single"){
            title="Are you sure you want to delete this item from your library?";
            body="This will delete this item from all of your devices using Cloud Music Library.";
            action="Delete from Library";cancel="Cancel";
        }
        if(scenario=="traditional"){
            title="確定要從資料庫刪除這些項目嗎？";
            body="這將會從所有使用「雲端音樂資料庫」的裝置上刪除這些項目。";
            action="從資料庫中刪除";
        }
        var popup=Named(new MockPanel("Popup"),"",title);
        popup.Children.Add(new TextBlock{Text=title});
        popup.Children.Add(Named(new TextBlock{Text=body},"AskUserExplanation",body));
        var primary=Named(new Button{Height=24},"PrimaryButton",action);
        if(onPrimary!=null)primary.Click+=onPrimary;
        primary.IsEnabled=scenario!="disabled";
        popup.Children.Add(primary);
        popup.Children.Add(Named(new Button{Height=24},"CloseButton",cancel));
        if(scenario=="extra")popup.Children.Add(Named(new Button(),"SecondaryButton","其他操作"));
        if(scenario=="checkbox")popup.Children.Add(new CheckBox{Content="不再询问"});
        if(scenario=="duplicate")popup.Children.Add(Named(new TextBlock{Text=body},"AskUserExplanation",body));
        return popup;
    }
    static void TestRemoval(MethodInfo match,Window window,IUIAutomationElement root){
        if(match==null)throw new Exception("MusicClient.RemovalPrimary not found");
        foreach(var scenario in new[]{"valid","question","download","files","extra","checkbox","duplicate","disabled","dismissed"}){
            window.Dispatcher.Invoke(new Action(()=>{
                window.Content=scenario=="dismissed"?null:Prompt(scenario);
                window.UpdateLayout();
            }));
            var primary=(IUIAutomationElement)match.Invoke(null,new object[]{root});
            if(scenario=="valid"){
                if(primary==null || primary.CurrentAutomationId!="PrimaryButton" || primary.CurrentName!="从资料库删除")
                    throw new Exception("Expected the mock Apple removal button");
            }else if(primary!=null)throw new Exception("Unsafe removal match for "+scenario);
        }
        Console.WriteLine("PASS exact library removal prompt and eight unsafe or absent variants");
    }
    static MockPanel Header(string title){
        const string id="ContainerDetailHeaderLockupRegularContent";
        var header=Named(new MockPanel(id),id,"");
        header.Children.Add(new TextBlock{Text=title});
        header.Children.Add(new TextBlock{Text="Band"});
        return header;
    }
    static void TestRequest(MethodInfo request,Window window,IUIAutomation2 u,IUIAutomationElement root){
        var type=request.GetParameters()[2].ParameterType;
        var album=Activator.CreateInstance(type,true);
        type.GetField("title").SetValue(album,"Fixture");
        type.GetField("artist").SetValue(album,"Band");
        foreach(var scenario in new[]{"remove","single","traditional","existing","add","stale","changed","replaced","wrongCount","files","download"}){
            type.GetField("count").SetValue(album,scenario=="wrongCount" || scenario=="single"?1:10);
            bool add=scenario=="add";
            int menuClicks=0,primaryClicks=0;
            window.Dispatcher.Invoke(new Action(()=>{
                var page=new StackPanel();
                page.Children.Add(Header("Fixture"));
                var label=add?"添加到资料库":scenario=="single"?"Delete from Library":scenario=="traditional"?"從資料庫中刪除":"从资料库删除";
                var item=Named(new Button{Content=label},"TestAction",label);
                page.Children.Add(item);
                MockPanel popup=null;
                popup=Prompt(scenario,delegate{
                    Interlocked.Increment(ref primaryClicks);
                    page.Children.Remove(popup);
                });
                if(scenario=="existing")page.Children.Add(popup);
                item.Click+=delegate{
                    Interlocked.Increment(ref menuClicks);
                    if(scenario=="changed" || scenario=="replaced"){
                        page.Children.RemoveAt(0);
                        page.Children.Insert(0,Header(scenario=="changed"?"Another":"Fixture"));
                    }
                    if(!page.Children.Contains(popup))page.Children.Add(popup);
                    window.UpdateLayout();
                };
                window.Content=page;
                window.UpdateLayout();
            }));
            var action=root.FindFirst(NativeUI.TreeScope.TreeScope_Descendants,
                u.CreatePropertyCondition(UIA_PropertyIds.UIA_AutomationIdPropertyId,"TestAction"));
            if(action==null)throw new Exception("Missing mock menu button");
            Func<bool> cancelled=()=>scenario=="stale" && Thread.VolatileRead(ref menuClicks)>0;
            var result=request.Invoke(null,new object[]{root,action,album,add,cancelled}).ToString();
            // WPF Invoke queues the click at Input priority. Drain it before checking.
            window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{}));
            bool submit=scenario=="remove" || scenario=="single" || scenario=="traditional";
            var remaining=root.FindFirst(NativeUI.TreeScope.TreeScope_Descendants,
                u.CreatePropertyCondition(UIA_PropertyIds.UIA_AutomationIdPropertyId,"AskUserExplanation"));
            if(menuClicks!=(scenario=="existing"?0:1) || primaryClicks!=(submit?1:0) ||
               (result=="RemovalSubmitted")!=submit || (remaining==null)!=submit)
                throw new Exception("Mock "+scenario+" returned "+result+" with menu="+menuClicks+
                                    ", primary="+primaryClicks+", open="+(remaining!=null));
        }
        Console.WriteLine("PASS exactly one removal click in Hans, Hant and EN, no click for stale, existing, added, changed, files or download");
    }
    [STAThread] static int Main(string[] args){
        var client=Assembly.LoadFrom(Path.GetFullPath(args[0])).GetType("MusicClient",true);
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        var dialog=client.GetMethod("LibraryDialog",flags);
        var snapshot=client.GetNestedType("AppleControls",BindingFlags.NonPublic);
        var window=new Window {ShowActivated=false, ShowInTaskbar=false,
            WindowStyle=WindowStyle.None, Left=-20000, Top=-20000, Width=520, Height=320};
        var panel=new StackPanel();
        for(int i=0;i<574;i++)panel.Children.Add(new TextBlock{Text="row"});
        var marker=new TextBlock {Text="test"};
        panel.Children.Add(marker);
        window.Content=panel;
        window.Loaded+=delegate{
            var handle=new WindowInteropHelper(window).Handle;
            new Thread(()=>{
                try{
                    var u=(IUIAutomation2)client.GetProperty("Client",flags).GetValue(null,null);
                    var root=u.ElementFromHandle(handle);
                    foreach(var id in new[]{"SuggestionsPopup","AskUserExplanation","SuggestionsPopup"}){
                        window.Dispatcher.Invoke(new Action(()=>{
                            AutomationProperties.SetAutomationId(marker,id);
                        }));
                        bool expected=id=="AskUserExplanation";
                        var state=Activator.CreateInstance(snapshot,new object[]{root});
                        if((bool)snapshot.GetProperty("Blocked").GetValue(state,null)!=expected ||
                            (bool)dialog.Invoke(null,new object[]{root})!=expected)
                            throw new Exception("Unexpected Apple prompt state for "+id);
                    }
                    Console.WriteLine("PASS suggestion, Apple confirmation, dismissal on a 574-item page");
                    TestRemoval(client.GetMethod("RemovalPrimary",flags),window,root);
                    TestRequest(client.GetMethod("RequestLibraryAction",flags),window,u,root);
                }catch(Exception e){
                    failed=1;
                    Console.Error.WriteLine(e.GetBaseException().Message);
                }finally{window.Dispatcher.BeginInvoke(new Action(window.Close));}
            }).Start();
        };
        new Application().Run(window);
        return failed;
    }
}
