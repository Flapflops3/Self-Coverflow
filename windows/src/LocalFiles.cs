#if LOCAL_FILES
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Media.Core;
using Windows.Media.Playback;


internal sealed partial class Shelf
{
    sealed class FileTrack {
        public string id, title, album, artist, albumArtist, art;
        public uint disc, number;
    }
    Dictionary<string,string> filePaths=new Dictionary<string,string>();
    string[] fileRoots=new string[0];
    bool scanningFiles;
    MediaPlayer filePlayer;
    string FileCovers {get {return Path.Combine(profile,"covers");}}
    string RootsFile {get {return Path.Combine(profile,"folders.json");}}
    static string Digest(byte[] bytes){
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    static bool MusicFile(string path){
        var ext=Path.GetExtension(path);
        return string.Equals(ext,".mp3",StringComparison.OrdinalIgnoreCase)||string.Equals(ext,".flac",StringComparison.OrdinalIgnoreCase);
    }
    string Thumbnail(TagLib.IPicture picture){
        if(picture==null || picture.Data.Count>20*1024*1024)return "";
        var bytes=picture.Data.Data;string name=Digest(bytes)+".jpg",dest=Path.Combine(FileCovers,name);
        if(!File.Exists(dest)){
            try{
                using(var stream=new MemoryStream(bytes))
                using(var image=Image.FromStream(stream)){
                    double ratio=Math.Min(1,400.0/Math.Max(image.Width,image.Height));
                    using(var bitmap=new Bitmap(image,Math.Max(1,(int)(image.Width*ratio)),Math.Max(1,(int)(image.Height*ratio))))
                    using(var buffer=new MemoryStream()){
                        bitmap.Save(buffer,ImageFormat.Jpeg);File.WriteAllBytes(dest,buffer.ToArray());
                    }
                }
            }catch(ArgumentException){return "";}catch(OutOfMemoryException){return "";}
        }
        return "https://art.local/"+name;
    }
    async Task ScanFiles(string[] added){
        if(scanningFiles)return;
        scanningFiles=true;
        Post(new{type="fileScan"});
        try{
            var roots=fileRoots.Concat(added).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var paths=new Dictionary<string,string>();
            var tracks=new List<FileTrack>();
            int skipped=0;
            await Task.Run(delegate{
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var pictured=new HashSet<Tuple<string,string>>();
                var todo=new Stack<string>(roots);
                while(todo.Count>0){
                    var path=Path.GetFullPath(todo.Pop());
                    if(!seen.Add(path))continue;
                    try{
                        var attrs=File.GetAttributes(path);
                        if((attrs & FileAttributes.Directory)!=0){
                            if((attrs & FileAttributes.ReparsePoint)==0)
                                foreach(var entry in Directory.EnumerateFileSystemEntries(path))todo.Push(entry);
                            continue;
                        }
                        if(!MusicFile(path))continue;
                        using(var file=TagLib.File.Create(path)){
                            var tag=file.Tag;
                            var row=new FileTrack{id=Digest(Encoding.UTF8.GetBytes(path.ToUpperInvariant())),
                                title=string.IsNullOrWhiteSpace(tag.Title)?Path.GetFileNameWithoutExtension(path):tag.Title,
                                artist=tag.FirstPerformer??"",albumArtist=tag.FirstAlbumArtist??tag.FirstPerformer??"",
                                album=string.IsNullOrWhiteSpace(tag.Album)?new DirectoryInfo(Path.GetDirectoryName(path)).Name:tag.Album,
                                number=tag.Track,disc=tag.Disc,art=""};
                            var group=Tuple.Create(row.albumArtist,row.album);
                            if(!pictured.Contains(group)){
                                var pic=tag.Pictures.FirstOrDefault(p=>p.Type==TagLib.PictureType.FrontCover)??tag.Pictures.FirstOrDefault();
                                row.art=Thumbnail(pic);
                                if(row.art.Length>0)pictured.Add(group);
                            }
                            paths[row.id]=path;tracks.Add(row);
                        }
                    }catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
                    catch(TagLib.CorruptFileException){skipped++;}catch(TagLib.UnsupportedFormatException){skipped++;}
                }
                if(added.Length>0){
                    var tmp=RootsFile+".tmp";
                    File.WriteAllText(tmp,new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(roots));
                    if(File.Exists(RootsFile))File.Replace(tmp,RootsFile,null);else File.Move(tmp,RootsFile);
                }
            });
            fileRoots=roots;filePaths=paths;
            Post(new{type="fileLibrary",tracks,skipped});
        }catch(Exception ex){Notice(ex.Message);}finally{scanningFiles=false;}
    }
    async Task StartFileLibrary(){
        if(File.Exists(RootsFile)){
            try{fileRoots=json.Deserialize<string[]>(File.ReadAllText(RootsFile))??new string[0];}
            catch(ArgumentException){Notice(Edition.Text("无法读取文件清单。","Could not read the library list."));}
        }
        await ScanFiles(new string[0]);
    }
    void StopFilePlayer(){
        var old=filePlayer;filePlayer=null;
        if(old!=null){old.Pause();old.Dispose();}
    }
    void FilePlay(string command){
        var args=command.Split(':');int generation;string path;
        if(args.Length!=3 || !int.TryParse(args[1],out generation))return;
        StopFilePlayer();
        if(!filePaths.TryGetValue(args[2],out path)){Post(new{type="fileState",generation,state="error"});return;}
        var player=new MediaPlayer();filePlayer=player;
        Action<string> report=state=>{
            if(IsDisposed || Disposing || !IsHandleCreated)return;
            try{BeginInvoke((Action)delegate{if(player==filePlayer)Post(new{type="fileState",generation,state});});}
            catch(InvalidOperationException){}
        };
        player.MediaFailed+=(s,e)=>report("error");
        player.MediaEnded+=(s,e)=>report("ended");
        player.PlaybackSession.PlaybackStateChanged+=(s,e)=>{
            if(filePlayer!=player)return;
            try{
                var current=s.PlaybackState;
                if(current==MediaPlaybackState.Playing)report("playing");
                else if(current==MediaPlaybackState.Paused)report("paused");
            }catch(ObjectDisposedException){}
        };
        try{
            player.Source=MediaSource.CreateFromUri(new Uri(path));player.Play();
        }catch(Exception){report("error");}
    }
    async Task<bool> FileCommand(string command){
        if(command.StartsWith("filePlay:",StringComparison.Ordinal)){FilePlay(command);return true;}
        if(command=="filePause" || command=="fileResume"){
            if(filePlayer!=null){if(command=="filePause")filePlayer.Pause();else filePlayer.Play();}
            return true;
        }
        if(command!="pickFiles" && command!="pickFolder")return false;
        if(scanningFiles)return true;
        string[] added=new string[0];
        if(command=="pickFolder"){
            using(var dialog=new FolderBrowserDialog{ShowNewFolderButton=false,Description=Edition.Text("选择音乐文件夹","Choose a music folder")})
                if(dialog.ShowDialog(this)==DialogResult.OK)added=new[]{dialog.SelectedPath};
        }else{
            using(var dialog=new OpenFileDialog{Multiselect=true,Filter="MP3 / FLAC|*.mp3;*.flac"})
                if(dialog.ShowDialog(this)==DialogResult.OK)added=dialog.FileNames;
        }
        if(added.Length>0)await ScanFiles(added);return true;
    }
}
#endif
