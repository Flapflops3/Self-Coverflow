"""Index user-selected music and play it directly through GStreamer."""
import hashlib
import json
import os
import threading
from pathlib import Path

import gi
gi.require_version('Gst', '1.0')
from gi.repository import GdkPixbuf, Gio, GLib, Gst, Gtk
from mutagen.flac import FLAC
from mutagen.mp3 import MP3
from mutagen import MutagenError

FORMATS = {'.mp3', '.flac'}
PICTURE_LIMIT = 20 * 1024 * 1024
ART_NAMES = [f'{stem}.{ext}' for stem in ('cover', 'folder', 'front') for ext in ('jpg', 'jpeg', 'png')]


def metadata(path):
    if path.suffix.lower() == '.mp3':
        tags = MP3(path).tags or {}
        def value(key):
            return str(tags.get(key, '')).strip()
        title, artist, album, owner, disc, number = map(value, ('TIT2','TPE1','TALB','TPE2','TPOS','TRCK'))
        pictures = tags.getall('APIC') if tags else []
    else:
        tags = FLAC(path)
        def value(key):
            return tags.get(key, [''])[0].strip()
        title, artist, album, owner, disc, number = map(value, ('title','artist','album','albumartist','discnumber','tracknumber'))
        pictures = tags.pictures
    def order(text):
        first = text.partition('/')[0]
        return int(first) if first.isdecimal() else 0
    track = dict(id=hashlib.sha256(os.fsencode(path)).hexdigest(), title=title or path.stem,
                 album=album or path.parent.name, artist=artist, albumArtist=owner or artist,
                 disc=order(disc), number=order(number), art='')
    return track, sorted(pictures, key=lambda p: p.type != 3)


def valid_thumbnail(path):
    try:
        if not path.is_file() or not 4 <= path.stat().st_size <= 2 * 1024 * 1024:
            return False
        with path.open('rb') as stream:
            stream.seek(-2, os.SEEK_END)
            if stream.read(2) != b'\xff\xd9':
                return False
        image = GdkPixbuf.Pixbuf.new_from_file(str(path))
        return image.get_width() <= 400 and image.get_height() <= 400
    except (OSError, GLib.Error):
        return False


class LocalFiles:
    def __init__(self, shelf, context):
        self.shelf = shelf
        self.file = shelf.config.with_suffix('.folders.json')
        try:
            self.roots = json.loads(self.file.read_text())
            if not isinstance(self.roots, list) or not all(isinstance(v, str) for v in self.roots):
                self.roots = []
        except (OSError, ValueError):
            self.roots = []
        self.paths = {}
        self.tracks = []
        self.scanning = False
        self.cache = Path(GLib.get_user_cache_dir()) / 'self-coverflow-local' / 'covers'
        self.cache.mkdir(exist_ok=True, parents=True)
        context.register_uri_scheme('shelf-art', self.serve_cover)
        Gst.init(None)
        self.player = None
        self.current_path = None
        self.generation = 0

    def serve_cover(self, request, *_):
        name = request.get_path().lstrip('/')
        if len(name) == 64 and all(c in '0123456789abcdef' for c in name):
            try:
                file = Gio.File.new_for_path(str(self.cache / name))
                request.finish(file.read(None), -1, 'image/jpeg')
                return
            except GLib.Error:
                pass
        request.finish(Gio.MemoryInputStream.new(), 0, 'image/jpeg')

    def thumbnail(self, data):
        if not data or len(data) > PICTURE_LIMIT:
            return ''
        key = hashlib.sha256(data).hexdigest()
        dest = self.cache / key
        if dest.is_symlink():
            return ''
        if not valid_thumbnail(dest):
            try:
                stream = Gio.MemoryInputStream.new_from_bytes(GLib.Bytes.new(data))
                image = GdkPixbuf.Pixbuf.new_from_stream_at_scale(stream, 400, 400, True, None)
                tmp = dest.with_suffix(f'.{os.getpid()}.tmp')
                image.savev(str(tmp), 'jpeg', ['quality'], ['88'])
                tmp.replace(dest)
            except (OSError, GLib.Error):
                return ''
        return 'shelf-art://cover/' + key

    def folder_art(self, candidates):
        for path in sorted(candidates, key=lambda p: ART_NAMES.index(p.name.lower())):
            try:
                if path.is_symlink() or not path.is_file() or not 0 < path.stat().st_size <= PICTURE_LIMIT:
                    continue
                with path.open('rb') as stream:
                    art = self.thumbnail(stream.read(PICTURE_LIMIT + 1))
                if art:
                    return art
            except OSError:
                pass
        return ''

    def scan(self, new=()):
        if self.scanning:
            return
        self.scanning = True
        roots = list(dict.fromkeys([*self.roots, *map(str, new)]))
        self.shelf.emit('fileScan')
        def worker():
            paths, tracks, albums, front = {}, [], {}, set()
            folders, album_folders, candidates = {}, {}, {}
            skipped = 0
            def collect(path):
                nonlocal skipped
                if path.suffix.lower() not in FORMATS:
                    return
                try:
                    if path.is_symlink() or not path.is_file():
                        return
                    path = path.resolve(strict=True)
                    key = hashlib.sha256(os.fsencode(path)).hexdigest()
                    if key in paths:
                        return
                    row, pictures = metadata(path)
                    album = row['albumArtist'], row['album']
                    first = albums.setdefault(album, row)
                    folders.setdefault(path.parent, set()).add(album)
                    album_folders.setdefault(album, set()).add(path.parent)
                    if album not in front:
                        for picture in pictures:
                            if picture.type != 3 and first['art']:
                                break
                            art = self.thumbnail(picture.data)
                            if art:
                                first['art'] = art
                                if picture.type == 3:
                                    front.add(album)
                                break
                    tracks.append(row)
                    paths[key] = path
                except (OSError, ValueError, MutagenError, RuntimeError):
                    skipped += 1
            try:
                for item in roots:
                    root = Path(item)
                    if root.is_symlink():
                        continue
                    if root.is_dir():
                        for parent, _, names in os.walk(root.resolve(strict=True)):
                            parent = Path(parent)
                            for name in names:
                                if name.lower() in ART_NAMES:
                                    candidates.setdefault(parent, []).append(parent / name)
                                collect(parent / name)
                    elif root.is_file():
                        collect(root)
                    else:
                        skipped += 1
                # No sidecars for single-file imports, mixed folders, or albums
                # split across several folders. Prefer embedded art on any track.
                for folder, images in candidates.items():
                    groups = folders.get(folder, ())
                    if len(groups) != 1:
                        continue
                    album = next(iter(groups))
                    if len(album_folders[album]) == 1 and not albums[album]['art']:
                        albums[album]['art'] = self.folder_art(images)
                if new:
                    self.file.parent.mkdir(exist_ok=True, parents=True)
                    tmp = self.file.with_suffix(f'.{os.getpid()}.tmp')
                    tmp.write_text(json.dumps(roots))
                    tmp.replace(self.file)
                def ready():
                    self.roots, self.paths, self.tracks = roots, paths, tracks
                    self.scanning = False
                    self.shelf.emit('fileLibrary', tracks=tracks, skipped=skipped)
                GLib.idle_add(ready)
            except Exception as error:
                def failed(message):
                    self.scanning = False
                    self.shelf.emit('fileLibrary', tracks=self.tracks, skipped=0)
                    self.shelf.emit('notice', message=message)
                GLib.idle_add(failed, str(error))
        threading.Thread(target=worker, daemon=True).start()

    def pick(self, folder):
        if self.scanning:
            return
        action = Gtk.FileChooserAction.SELECT_FOLDER if folder else Gtk.FileChooserAction.OPEN
        en = self.shelf.language == 'en'
        choose = 'Add music' if en else '添加音乐'
        dialog = Gtk.FileChooserDialog(title=choose, transient_for=self.shelf.window, action=action)
        dialog.add_buttons('Cancel' if en else '取消', Gtk.ResponseType.CANCEL, choose, Gtk.ResponseType.OK)
        dialog.set_select_multiple(not folder)
        if not folder:
            filt = Gtk.FileFilter()
            filt.set_name('MP3 / FLAC')
            for pattern in ('*.[mM][pP]3','*.[fF][lL][aA][cC]'):
                filt.add_pattern(pattern)
            dialog.add_filter(filt)
        selected = dialog.get_filenames() if dialog.run() == Gtk.ResponseType.OK else []
        dialog.destroy()
        if selected:
            self.scan(selected)

    def stop(self):
        self.current_path = None
        if self.player:
            self.player.get_bus().remove_signal_watch()
            self.player.set_state(Gst.State.NULL)
            self.player = None

    def read_lyrics(self, update):
        # Only inspect the active track on demand. Keep lyric text out of
        # the library index and discard late reads after a track change.
        path, generation = self.current_path, self.generation
        if not path:
            return
        def worker():
            try:
                if path.suffix.lower() == '.mp3':
                    tags = MP3(path).tags
                    text = next((row.text for row in tags.getall('USLT') if row.text.strip()), '') if tags else ''
                    if tags and not text:
                        text = next(('\n'.join(row.text) for row in tags.getall('TXXX')
                                     if row.desc.lower() in ('uslt', 'lyrics', 'unsyncedlyrics')
                                     and any(value.strip() for value in row.text)), '')
                else:
                    tags = FLAC(path)
                    text = next((line for key in ('lyrics', 'unsyncedlyrics')
                                 for line in tags.get(key, []) if line.strip()), '')
            except (OSError, ValueError, MutagenError):
                return
            def ready():
                if self.generation == generation and self.current_path == path:
                    update(text)
            GLib.idle_add(ready)
        threading.Thread(target=worker, daemon=True).start()

    def command(self, cmd, arg):
        if cmd in ('pickFiles', 'pickFolder'):
            self.pick(cmd == 'pickFolder')
        elif cmd == 'filePlay':
            generation, _, key = arg.partition(':')
            self.stop()
            self.generation = int(generation)
            if key not in self.paths:
                self.shelf.emit('fileState', generation=self.generation, state='error')
                return
            player = Gst.ElementFactory.make('playbin', None)
            self.player = player
            # Audio only, including tracks with embedded pictures.
            player.set_property('flags', int(player.get_property('flags')) & ~1)
            self.current_path = self.paths[key]
            player.set_property('uri', self.current_path.as_uri())
            bus = player.get_bus()
            bus.add_signal_watch()
            def event(_, msg):
                if self.player != player:
                    return
                if msg.type == Gst.MessageType.EOS:
                    state = 'ended'
                elif msg.type == Gst.MessageType.ERROR:
                    state = 'error'
                elif msg.type == Gst.MessageType.STATE_CHANGED and msg.src == player:
                    _, current, pending = msg.parse_state_changed()
                    if pending != Gst.State.VOID_PENDING or current not in (Gst.State.PLAYING, Gst.State.PAUSED):
                        return
                    state = 'playing' if current == Gst.State.PLAYING else 'paused'
                else:
                    return
                self.shelf.emit('fileState', generation=self.generation, state=state)
            bus.connect('message', event)
            player.set_state(Gst.State.PLAYING)
        elif cmd in ('filePause','fileResume') and self.player:
            self.player.set_state(Gst.State.PAUSED if cmd == 'filePause' else Gst.State.PLAYING)
