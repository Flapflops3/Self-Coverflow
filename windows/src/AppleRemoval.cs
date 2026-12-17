#if !LOCAL_FILES
using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NativeUI;
using Element=NativeUI.IUIAutomationElement;
using Property=NativeUI.UIA_PropertyIds;
using PatternId=NativeUI.UIA_PatternIds;

internal static partial class MusicClient {
    // Verified Apple Music for Windows 1.1792 cloud-library questions. Other
    // questions (including local file deletion) must stay with the user.
    sealed class CloudQuestion {
        internal readonly string Title,Body,Delete,Cancel;
        internal readonly bool Single;
        internal CloudQuestion(bool single,string title,string body,string delete,string cancel){
            Single=single;Title=title;Body=body;Delete=delete;Cancel=cancel;
        }
    }
    static readonly CloudQuestion[] cloudQuestions={
        new CloudQuestion(false,"确定要从资料库删除这些项目吗？","这将从你所有使用云端音乐资料库的设备中删除这些项目。","从资料库删除","取消"),
        new CloudQuestion(true,"确定要从资料库删除此项目吗？","这将从你所有使用云端音乐资料库的设备中删除此项目。","从资料库删除","取消"),
        new CloudQuestion(false,"Are you sure you want to delete these items from your library?","This will delete these items from all of your devices using Cloud Music Library.","Delete from Library","Cancel"),
        new CloudQuestion(true,"Are you sure you want to delete this item from your library?","This will delete this item from all of your devices using Cloud Music Library.","Delete from Library","Cancel"),
        new CloudQuestion(false,"確定要從資料庫刪除這些項目嗎？","這將會從所有使用「雲端音樂資料庫」的裝置上刪除這些項目。","從資料庫中刪除","取消"),
        new CloudQuestion(true,"確定要從資料庫刪除這個項目嗎？","這將會從所有使用「雲端音樂資料庫」的裝置上刪除此項目。","從資料庫中刪除","取消"),
        new CloudQuestion(false,"確定要從資料庫刪除這些項目嗎？","這將會從所有使用「雲端音樂資料庫」的裝置上刪除這些項目。","從資料庫刪除","取消"),
        new CloudQuestion(true,"確定要從資料庫刪除此項目嗎？","這將會從所有使用「雲端音樂資料庫」的裝置上刪除此項目。","從資料庫刪除","取消")
    };

    // Matching is read-only. It supplies no authorization by itself.
    static Element RemovalPrimary(Element root){
        if(root.CurrentIsEnabled==0)return null;
        var markers=root.FindAll(Descendants,LibraryDialogCondition());
        if(markers.Length!=1)return null;
        var marker=markers.GetElement(0);
        if(marker.CurrentAutomationId!="AskUserExplanation")return null;
        var popups=root.FindAll(Descendants,Client.CreatePropertyCondition(Property.UIA_ClassNamePropertyId,"Popup"));
        Element popup=null;
        for(int i=0;i<popups.Length;i++){
            var candidate=popups.GetElement(i);
            if(Id(candidate,"AskUserExplanation")==null)continue;
            if(popup!=null)return null;
            popup=candidate;
        }
        if(popup==null || popup.CurrentProcessId!=root.CurrentProcessId ||
            popup.CurrentIsOffscreen!=0 || popup.CurrentIsEnabled==0)return null;
        string title=popup.CurrentName;
        var cache=Client.CreateCacheRequest();
        cache.AddProperty(Property.UIA_ClassNamePropertyId);
        cache.AddProperty(Property.UIA_AutomationIdPropertyId);
        cache.AddProperty(Property.UIA_NamePropertyId);
        var rows=popup.FindAllBuildCache(Descendants,Client.CreateTrueCondition(),cache);
        Element primary=null,close=null;
        string body=null;
        bool heading=false;
        for(int i=0;i<rows.Length;i++){
            var row=rows.GetElement(i);
            string id=row.CachedAutomationId,name=row.CachedName;
            switch(row.CachedClassName){
                case "NamedContainerAutomationPeer": if(name!=title)return null;break;
                case "ScrollViewer": if(id!="ContentScrollViewer")return null;break;
                case "TextBlock":
                    if(id=="AskUserExplanation" && body==null && marker.GetRuntimeId().SequenceEqual(row.GetRuntimeId()))body=name;
                    else if(String.IsNullOrEmpty(id) && !heading && name==title)heading=true;
                    else return null;
                    break;
                case "Button":
                    if(id=="PrimaryButton" && primary==null)primary=row;
                    else if(id=="CloseButton" && close==null)close=row;
                    else return null;
                    break;
                default: return null;
            }
        }
        if(!heading || primary==null || close==null || primary.CurrentProcessId!=root.CurrentProcessId ||
           primary.CurrentIsOffscreen!=0 || primary.CurrentIsEnabled==0 || close.CurrentIsEnabled==0)return null;
        return cloudQuestions.Any(q=>q.Title==title && q.Body==body && q.Delete==primary.CachedName &&
            q.Cancel==close.CachedName)?primary:null;
    }

    // Called only on the synchronous path from the verified album menu.
    // Never carry the permission into a later poll, restart, or second prompt.
    static LibraryAction FinishRemoval(Element root,int[] headerId,Album album,Stopwatch wait,Func<bool> cancelled){
        try{
            var question=Id(root,"AskUserExplanation");
            if(question==null || album.count<1 || cancelled())return LibraryAction.NeedsConfirmation;
            var markerId=question.GetRuntimeId();
            string body=question.CurrentName;
            if(!cloudQuestions.Any(q=>q.Body==body && q.Single==(album.count==1)))return LibraryAction.NeedsConfirmation;

            // WinUI may expose the explanation before its buttons become
            // actionable. Only wait for this same question, never a replacement.
            var primary=RemovalPrimary(root);
            if(primary==null && wait.ElapsedMilliseconds<2400 && !cancelled()){
                Thread.Sleep(135);
                primary=RemovalPrimary(root);
            }
            if(primary==null || cancelled())return LibraryAction.NeedsConfirmation;
            var header=FavoriteHeader(root,album);
            if(header==null || !headerId.SequenceEqual(header.GetRuntimeId()))return LibraryAction.NeedsConfirmation;
            var current=Id(root,"AskUserExplanation");
            if(current==null || !markerId.SequenceEqual(current.GetRuntimeId()) || current.CurrentName!=body)
                return LibraryAction.NeedsConfirmation;
            var action=Pattern<IUIAutomationInvokePattern>(primary,PatternId.UIA_InvokePatternId);
            if(action==null || primary.CurrentName!=primary.CachedName || primary.CurrentIsEnabled==0 ||
               primary.CurrentIsOffscreen!=0 || wait.ElapsedMilliseconds>=3000 || cancelled())return LibraryAction.NeedsConfirmation;
            action.Invoke();
            // Let WinUI finish dismissing the prompt before any fallback check.
            for(int i=0;i<10 && !cancelled() && LibraryDialog(root);i++)Thread.Sleep(65);
            return LibraryAction.RemovalSubmitted;
        }catch(COMException){return LibraryAction.NeedsConfirmation;}
        catch(InvalidOperationException){return LibraryAction.NeedsConfirmation;}
    }
}
#endif
