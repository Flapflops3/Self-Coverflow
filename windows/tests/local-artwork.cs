// Compile alongside LocalFiles.cs with /define:LOCAL_FILES and the Windows
// local edition's references. Generate a synthetic test directory first with
// python3 linux/test_local_artwork.py --fixtures <directory> and pass that path.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Edition {
    public static string Text(string zh,string en){return en;}
}
internal sealed partial class Shelf : IWin32Window {
    string profile;
    JavaScriptSerializer json=new JavaScriptSerializer();
    public IntPtr Handle {get{return IntPtr.Zero;}}
    public bool IsDisposed {get{return false;}}
    public bool Disposing {get{return false;}}
    public bool IsHandleCreated {get{return false;}}
    void BeginInvoke(Action unused){throw new Exception("No playback expected");}
    void Notice(string error){throw new Exception(error);}
    List<FileTrack> captured;
    void Post(object message){
        var property=message.GetType().GetProperty("tracks");
        if(property!=null)captured=(List<FileTrack>)property.GetValue(message,null);
    }
    static void Main(string[] args){
        string root=Path.GetFullPath(args.Single());
        var shelf=new Shelf{profile=Path.Combine(root,"cache")};
        Directory.CreateDirectory(shelf.FileCovers);
        string red=Digest(File.ReadAllBytes(Path.Combine(root,"red.png")))+".jpg";
        string blue=Digest(File.ReadAllBytes(Path.Combine(root,"blue.png")))+".jpg";
        string dest=Path.Combine(shelf.FileCovers,red);
        File.WriteAllText(dest,"broken");
        shelf.fileRoots=new[]{Path.Combine(root,"music"),Path.Combine(root,"single","Seven.flac")};
        shelf.ScanFiles(new string[0]).GetAwaiter().GetResult();
        var art=shelf.captured.Where(t=>t.art.Length>0).ToDictionary(t=>t.album,t=>new Uri(t.art).Segments.Last());
        if(shelf.captured.Count!=10 || art.Count!=3 || art["Embedded"]!=red || art["Folder"]!=blue ||
           art["Back"]!=blue || !ValidThumbnail(dest))throw new Exception("Wrong artwork mapping");
        Console.WriteLine("PASS embedded fallbacks, folder art, mixed directories, cache recovery, private images and individual imports");
    }
}
