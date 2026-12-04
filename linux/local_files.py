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
    picture = next((p for p in pictures if p.type == 3), next(iter(pictures), None))
    track = dict(id=hashlib.sha256(os.fsencode(path)).hexdigest(), title=title or path.stem,
                 album=album or path.parent.name, artist=artist, albumArtist=owner or artist,
                 disc=order(disc), number=order(number), art='')
    return track, picture.data if picture else None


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
        if not data or len(data) > 20*1024*1024:
            return ''
        key = hashlib.sha256(data).hexdigest()
        dest = self.cache / key
        if not dest.exists():
            try:
                stream = Gio.MemoryInputStream.new_from_bytes(GLib.Bytes.new(data))
                image = GdkPixbuf.Pixbuf.new_from_stream_at_scale(stream, 400, 400, True, None)
                tmp = dest.with_suffix(f'.{os.getpid()}.tmp')
                image.savev(str(tmp), 'jpeg', ['quality'], ['88'])
                tmp.replace(dest)
            except (OSError, GLib.Error):
                return ''
        return 'shelf-art://cover/' + key

    def scan(self, new=()):
        if self.scanning:
            return
        self.scanning = True
        roots = list(dict.fromkeys([*self.roots, *map(str, new)]))
        self.shelf.emit('fileScan')
        def worker():
            paths, tracks, art = {}, [], {}
            skipped = 0
            def collect(path):
                nonlocal skipped
                if path.suffix.lower() not in FORMATS:
                    return
                try:
                    path = path.resolve(strict=True)
                    key = hashlib.sha256(os.fsencode(path)).hexdigest()
                    if key in paths:
                        return
                    row, picture = metadata(path)
                    album = row['albumArtist'], row['album']
                    if picture and not art.get(album):
                        row['art'] = art[album] = self.thumbnail(picture)
                    tracks.append(row)
                    paths[key] = path
                except (OSError, ValueError, MutagenError, RuntimeError):
                    skipped += 1
            try:
                for item in roots:
                    root = Path(item)
                    if root.is_dir():
                        for parent, _, names in os.walk(root):
                            for name in names:
                                collect(Path(parent) / name)
                    elif root.is_file():
                        collect(root)
                    else:
                        skipped += 1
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
        if self.player:
            self.player.get_bus().remove_signal_watch()
            self.player.set_state(Gst.State.NULL)
            self.player = None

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
            player.set_property('uri', self.paths[key].as_uri())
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
