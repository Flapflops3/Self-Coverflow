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
    const int PictureLimit=20*1024*1024;
    static readonly string[] ArtNames={"cover.jpg","cover.jpeg","cover.png","folder.jpg","folder.jpeg","folder.png","front.jpg","front.jpeg","front.png"};
    sealed class AlbumCover {
        internal FileTrack first;
        internal bool front;
        internal string folder;
    }
    static bool ValidThumbnail(string path){
        try{
            using(var stream=File.OpenRead(path)){
                if(stream.Length<4 || stream.Length>2*1024*1024)return false;
                stream.Seek(-2,SeekOrigin.End);
                if(stream.ReadByte()!=0xff || stream.ReadByte()!=0xd9)return false;
                stream.Position=0;
                using(var image=Image.FromStream(stream,false,true))
                    return image.RawFormat.Guid==ImageFormat.Jpeg.Guid && image.Width<=400 && image.Height<=400;
            }
        }catch(ArgumentException){return false;}catch(OutOfMemoryException){return false;}
        catch(IOException){return false;}
    }
    string Thumbnail(byte[] bytes){
        if(bytes==null || bytes.Length==0 || bytes.Length>PictureLimit)return "";
        string name=Digest(bytes)+".jpg",dest=Path.Combine(FileCovers,name);
        try{
            bool exists=File.Exists(dest);
            if(exists && (File.GetAttributes(dest) & FileAttributes.ReparsePoint)!=0)return "";
            if(!exists || !ValidThumbnail(dest)){
                using(var stream=new MemoryStream(bytes))
                using(var image=Image.FromStream(stream)){
                    if((long)image.Width*image.Height>64000000)return "";
                    double ratio=Math.Min(1,400.0/Math.Max(image.Width,image.Height));
                    using(var bitmap=new Bitmap(image,Math.Max(1,(int)(image.Width*ratio)),Math.Max(1,(int)(image.Height*ratio))))
                    {
                        string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
                        try{
                            bitmap.Save(tmp,ImageFormat.Jpeg);
                            if(exists)File.Replace(tmp,dest,null);else File.Move(tmp,dest);
                        }finally{if(File.Exists(tmp))File.Delete(tmp);}
                    }
                }
            }
            return "https://art.local/"+name;
        }catch(ArgumentException){return "";}catch(OutOfMemoryException){return "";}
        catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}
        catch(System.Runtime.InteropServices.ExternalException){return "";}
    }
    void EmbeddedArt(AlbumCover album,TagLib.IPicture[] pictures){
        // Prefer a front cover even when an earlier track contained a back cover.
        foreach(var pic in pictures.Where(p=>p!=null).OrderByDescending(p=>p.Type==TagLib.PictureType.FrontCover)){
            bool front=pic.Type==TagLib.PictureType.FrontCover;
            if(!front && album.first.art.Length>0)break;
            if(pic.Data==null || pic.Data.Count>PictureLimit)continue;
            var art=Thumbnail(pic.Data.Data);
            if(art.Length==0)continue;
            album.first.art=art;album.front=front;
            break;
        }
    }
    string FolderArt(List<string> candidates){
        foreach(var path in candidates.OrderBy(f=>Array.IndexOf(ArtNames,Path.GetFileName(f).ToLowerInvariant()))){
            try{
                var file=new FileInfo(path);
                if((file.Attributes & (FileAttributes.ReparsePoint|FileAttributes.Directory|FileAttributes.Offline))!=0 ||
                   file.Length<=0 || file.Length>PictureLimit)continue;
                var art=Thumbnail(File.ReadAllBytes(path));
                if(art.Length>0)return art;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return "";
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
                var covers=new Dictionary<Tuple<string,string>,AlbumCover>();
                var folders=new Dictionary<string,AlbumCover>(StringComparer.OrdinalIgnoreCase);
                var candidates=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
                var todo=new Stack<string>(roots);
                while(todo.Count>0){
                    var path=Path.GetFullPath(todo.Pop());
                    if(!seen.Add(path))continue;
                    try{
                        var attrs=File.GetAttributes(path);
                        if((attrs & FileAttributes.ReparsePoint)!=0)continue;
                        if((attrs & FileAttributes.Directory)!=0){
                            // Only inspect sidecars in folders the user elected to index.
                            var images=new List<string>();
                            foreach(var entry in Directory.EnumerateFileSystemEntries(path)){
                                if(ArtNames.Contains(Path.GetFileName(entry),StringComparer.OrdinalIgnoreCase))images.Add(entry);
                                todo.Push(entry);
                            }
                            if(images.Count>0)candidates[path]=images;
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
                            var folder=Path.GetDirectoryName(path);
                            AlbumCover cover,prior;
                            if(!covers.TryGetValue(group,out cover))covers[group]=cover=new AlbumCover{first=row,folder=folder};
                            else if(!String.Equals(cover.folder,folder,StringComparison.OrdinalIgnoreCase))cover.folder=null;
                            folders[folder]=folders.TryGetValue(folder,out prior) && prior!=cover?null:cover;
                            if(!cover.front)EmbeddedArt(cover,tag.Pictures);
                            paths[row.id]=path;tracks.Add(row);
                        }
                    }catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
                    catch(TagLib.CorruptFileException){skipped++;}catch(TagLib.UnsupportedFormatException){skipped++;}
                }
                foreach(var entry in candidates){
                    AlbumCover album;
                    if(folders.TryGetValue(entry.Key,out album) && album!=null && album.folder!=null && album.first.art.Length==0)
                        album.first.art=FolderArt(entry.Value);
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
    string fileTrackId;
    static string[] EmbeddedLyrics(string path){
        try{
            using(var file=TagLib.File.Create(path,TagLib.ReadStyle.None)){
                var text=file.Tag.Lyrics;
                // Some encoders store unsynced lyrics as TXXX:USLT.
                if(String.IsNullOrWhiteSpace(text)){
                    var id3=file.GetTag(TagLib.TagTypes.Id3v2,false) as TagLib.Id3v2.Tag;
                    if(id3!=null){
                        var names=new[]{"USLT","LYRICS","UNSYNCEDLYRICS"};
                        var row=id3.GetFrames().OfType<TagLib.Id3v2.UserTextInformationFrame>()
                            .FirstOrDefault(f=>names.Contains(f.Description,StringComparer.OrdinalIgnoreCase));
                        if(row!=null)text=String.Join("\n",row.Text);
                    }
                }
                if(!String.IsNullOrWhiteSpace(text))
                    return text.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries);
            }
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.GetType().Name);}
        return new string[0];
    }
    async Task ShowFileLyrics(string title,string id){
        var pane=lyrics;
        var current=filePlayer;
        pane.SetExternal(title,new string[0],-1,"");
        string path;
        if(current==null || id!=fileTrackId || !filePaths.TryGetValue(id,out path))return;
        var lines=await Task.Run(()=>EmbeddedLyrics(path));
        if(current==filePlayer && pane==lyrics && pane.Visible)pane.SetExternal(title,lines,-1,"");
    }
    void StopFilePlayer(){
        fileTrackId=null;
        var old=filePlayer;filePlayer=null;
        if(old!=null){old.Pause();old.Dispose();}
    }
    void FilePlay(string command){
        var args=command.Split(':');int generation;string path;
        if(args.Length!=3 || !int.TryParse(args[1],out generation))return;
        StopFilePlayer();
        if(!filePaths.TryGetValue(args[2],out path)){Post(new{type="fileState",generation,state="error"});return;}
        var player=new MediaPlayer();filePlayer=player;fileTrackId=args[2];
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
