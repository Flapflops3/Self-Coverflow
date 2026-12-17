"""Follow running MPRIS players on the user's session bus."""
import base64
from functools import lru_cache
from pathlib import Path
from urllib.parse import unquote, urlsplit

from gi.repository import Gio, GLib

PREFIX = 'org.mpris.MediaPlayer2.'
ROOT = 'org.mpris.MediaPlayer2'
PLAYER = ROOT + '.Player'
OBJECT = '/org/mpris/MediaPlayer2'
DBUS = 'org.freedesktop.DBus'
PROPERTIES = DBUS + '.Properties'
FLAGS = Gio.DBusCallFlags.NO_AUTO_START


@lru_cache(maxsize=16)
def local_art(path, modified, size):
    if size > 4 * 1024 * 1024:
        return ''
    data = path.read_bytes()
    if data.startswith(b'RIFF') and data[8:12] == b'WEBP':
        return 'data:image/webp;base64,' + base64.b64encode(data).decode()
    for signature, mime in [(b'\xff\xd8\xff', 'jpeg'), (b'\x89PNG\r\n\x1a\n', 'png'), (b'GIF8', 'gif')]:
        if data.startswith(signature):
            return 'data:image/' + mime + ';base64,' + base64.b64encode(data).decode()
    return ''


def artwork(uri):
    try:
        parsed = urlsplit(uri)
        if parsed.scheme in ('https', 'http') and parsed.hostname:
            return uri
        if parsed.scheme == 'file' and parsed.netloc in ('', 'localhost'):
            path = Path(unquote(parsed.path))
            if path.is_absolute() and path.is_file():
                stat = path.stat()
                return local_art(path, stat.st_mtime_ns, stat.st_size)
    except (OSError, ValueError):
        pass
    return ''


def describe(proxy):
    def prop(name, default=None):
        value = proxy.get_cached_property(name)
        return value.unpack() if value is not None else default

    meta = prop('Metadata', {})
    status = prop('PlaybackStatus', 'Stopped')
    control = prop('CanControl', False)
    loop = prop('LoopStatus')
    return dict(available=True, title=meta.get('xesam:title', ''),
                album=meta.get('xesam:album', ''), artist=', '.join(meta.get('xesam:artist', [])),
                albumArtist=', '.join(meta.get('xesam:albumArtist', [])),
                lyrics=meta.get('xesam:asText', ''),
                artwork=artwork(meta.get('mpris:artUrl', '')), playing=status == 'Playing',
                paused=status == 'Paused', canPlay=control and prop('CanPlay', False),
                canPause=control and prop('CanPause', False), canNext=control and prop('CanGoNext', False),
                canPrevious=control and prop('CanGoPrevious', False), canRepeat=control and loop is not None,
                repeatMode={'Track': 'one', 'Playlist': 'album'}.get(loop, 'off'))


class Players:
    def __init__(self, changed):
        self.changed = changed
        self.owners = {}
        self.proxies = {}
        self.labels = {}
        self.bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
        self.bus.signal_subscribe(DBUS, DBUS, 'NameOwnerChanged', '/org/freedesktop/DBus',
                                  None, Gio.DBusSignalFlags.NONE, self.owner_changed)
        names, = self.bus.call_sync(DBUS, '/org/freedesktop/DBus', DBUS, 'ListNames',
                                    None, None, FLAGS, 2000, None).unpack()
        for name in names:
            if name.startswith(PREFIX):
                try:
                    owner, = self.bus.call_sync(DBUS, '/org/freedesktop/DBus', DBUS, 'GetNameOwner',
                                                GLib.Variant('(s)', (name,)), None, FLAGS, 1000, None).unpack()
                    self.attach(name, owner)
                except GLib.Error:
                    continue  # The player exited between ListNames and GetNameOwner.

    def owner_changed(self, _bus, _sender, _path, _iface, _signal, args):
        name, _, owner = args.unpack()
        if not name.startswith(PREFIX) or self.owners.get(name) == owner:
            return
        self.owners.pop(name, None)
        self.proxies.pop(name, None)
        self.labels.pop(name, None)
        if owner:
            self.attach(name, owner)
        self.changed()

    def attach(self, name, owner):
        self.owners[name] = owner

        def ready(_, result):
            try:
                proxy = Gio.DBusProxy.new_finish(result)
            except GLib.Error:
                return
            if self.owners.get(name) != owner or not proxy.get_cached_property('PlaybackStatus'):
                return
            self.proxies[name] = proxy
            self.labels.setdefault(name, name[len(PREFIX):])
            proxy.connect('g-properties-changed', lambda *_: self.changed())
            self.changed()

        def identified(bus, result):
            try:
                label, = bus.call_finish(result).unpack()
            except GLib.Error:
                return
            if self.owners.get(name) == owner:
                self.labels[name] = label
                self.changed()

        Gio.DBusProxy.new(self.bus, Gio.DBusProxyFlags.DO_NOT_AUTO_START, None, owner,
                          OBJECT, PLAYER, None, ready)
        self.bus.call(owner, OBJECT, PROPERTIES, 'Get', GLib.Variant('(ss)', (ROOT, 'Identity')),
                      None, FLAGS, 2000, None, identified)

    def command(self, name, command, done):
        owner = self.owners.get(name)
        if not owner or name not in self.proxies:
            done(False)
            return
        repeats = {'repeatAlbum': 'Playlist', 'repeatOne': 'Track', 'repeatOff': 'None'}
        methods = {'toggle': 'Pause', 'resume': 'Play', 'nextTrack': 'Next', 'previousTrack': 'Previous'}
        if command in repeats:
            interface, method = PROPERTIES, 'Set'
            args = GLib.Variant('(ssv)', (PLAYER, 'LoopStatus', GLib.Variant('s', repeats[command])))
        else:
            interface, method, args = PLAYER, methods[command], None

        def finished(bus, result):
            try:
                bus.call_finish(result)
                done(True)
            except GLib.Error:
                done(False)

        self.bus.call(owner, OBJECT, interface, method, args, None, FLAGS, 3000, None, finished)
