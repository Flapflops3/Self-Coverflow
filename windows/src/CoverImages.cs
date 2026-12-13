using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

internal sealed partial class Shelf
{
    HashSet<string> coverNames=new HashSet<string>(StringComparer.Ordinal);
    readonly SemaphoreSlim imageReads=new SemaphoreSlim(4);

    // Only artwork named in the local catalog is available to the renderer.
    async void ServeCover(object sender,CoreWebView2WebResourceRequestedEventArgs e)
    {
        var env=view.CoreWebView2.Environment;
        var uri=new Uri(e.Request.Uri);
        var name=Uri.UnescapeDataString(uri.AbsolutePath.Substring(1));
        const string origin="https://shelf.local";
        if(uri.Host!="art.local" || e.Request.Method!="GET" || !coverNames.Contains(name) ||
           (e.Request.Headers.Contains("Origin") && e.Request.Headers.GetHeader("Origin")!=origin)){
            e.Response=env.CreateWebResourceResponse(null,403,"Forbidden","");
            return;
        }
        var deferral=e.GetDeferral();
        try{
            await imageReads.WaitAsync();
            try{
                if(IsDisposed || Disposing)return;
                var path=Path.Combine(Library.Covers,name);
                var bytes=await Task.Run(()=>File.ReadAllBytes(path));
                if(IsDisposed || Disposing)return;
                var mime=bytes.Length>0 && bytes[0]==0x89?"image/png":"image/jpeg";
                string headers="Content-Type: "+mime+"\r\nAccess-Control-Allow-Origin: "+origin+
                    "\r\nCache-Control: private, max-age=300";
                e.Response=env.CreateWebResourceResponse(new MemoryStream(bytes,false),200,"OK",headers);
            }finally{imageReads.Release();}
        }catch(Exception ex){
            Debug.WriteLine(ex);
            if(!IsDisposed && !Disposing)e.Response=env.CreateWebResourceResponse(null,404,"Not Found","");
        }finally{
            try{deferral.Complete();}
            catch(ObjectDisposedException){}
            catch(COMException ex){Debug.WriteLine(ex);}
        }
    }
}
