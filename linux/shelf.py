#!/usr/bin/python3
import json
import math
import os
import sys
from pathlib import Path
from collections import Counter

# The Mini rail needs desktop coordinates both for docking and side drags.
# Prefer XWayland when available, but respect an explicit backend selection.
if os.environ.get('DISPLAY') and os.environ.get('WAYLAND_DISPLAY'):
    os.environ.setdefault('GDK_BACKEND', 'x11,wayland')

import gi
import cairo
gi.require_version('Gtk', '3.0')
gi.require_version('Gdk', '3.0')
gi.require_version('WebKit2', '4.1')
from gi.repository import Gdk, GLib, Gtk, Pango, WebKit2

from mpris import Players, describe


class Shelf:
    def __init__(self, root, language):
        local = (root / "local-files").is_file()
        edition = "self-coverflow-local" if local else "self-coverflow"
        self.language = language
        self.page = (root / 'ui/index.html').as_uri()
        self.config = Path(GLib.get_user_config_dir()) / edition / (language + '.json')
        try:
            self.prefs = json.loads(self.config.read_text())
            if not isinstance(self.prefs, dict):
                self.prefs = {}
        except (OSError, ValueError):
            self.prefs = {}
        self.window = Gtk.Window(title='Self Coverflow' if language == 'en' else '唱片架')
        self.window.set_decorated(False)
        visual = self.window.get_screen().get_rgba_visual()
        if visual:
            self.window.set_visual(visual)
        style = Gtk.CssProvider()
        style.load_from_data(b'window { background-color: transparent; }')
        self.window.get_style_context().add_provider(style, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.bottom_dock = None
        self.mini_mode = False
        self.mini_slide = None
        self.lyrics_panel = self.lyrics_label = None
        self.restored_input_size = None
        self.window.connect('configure-event', self.configure)
        self.window.set_default_size(472, 306)
        self.window.set_keep_above(bool(self.prefs.get('pin')))
        self.window.connect('destroy', lambda *_: Gtk.main_quit() if Gtk.main_level() else None)
        manager = WebKit2.UserContentManager()
        manager.register_script_message_handler('shelf')
        manager.connect('script-message-received::shelf',
                        lambda _, result: self.message(result.get_js_value().to_string()))
        edition_dir = edition + '-' + language
        data = WebKit2.WebsiteDataManager(
            base_data_directory=str(Path(GLib.get_user_data_dir()) / edition_dir),
            base_cache_directory=str(Path(GLib.get_user_cache_dir()) / edition_dir))
        context = WebKit2.WebContext.new_with_website_data_manager(data)
        self.files = None
        if local:
            from local_files import LocalFiles
            self.files = LocalFiles(self, context)
            self.window.connect('destroy', lambda *_: self.files.stop())
            self.window.set_title('Self Coverflow · Local Files' if language == 'en' else '唱片架 · 本地文件')
        self.web = WebKit2.WebView(web_context=context, user_content_manager=manager)
        self.web.set_background_color(Gdk.RGBA(0, 0, 0, 0))
        self.window.add(self.web)
        self.ready = False
        self.source = None
        self.labels = None
        self.last = None
        self.idle_timer = 0
        self.resume_timer = 0
        self.players = None if local else Players(self.sync)
        self.web.connect('decide-policy', self.navigation)
        self.web.connect('load-changed', self.loaded)
        self.window.show_all()
        self.size(self.prefs.get('size', 'classic'))
        self.web.load_uri(self.page)

    def navigation(self, _, decision, kind):
        if kind in (WebKit2.PolicyDecisionType.NAVIGATION_ACTION, WebKit2.PolicyDecisionType.NEW_WINDOW_ACTION):
            if decision.get_navigation_action().get_request().get_uri() != self.page:
                decision.ignore()
                return True
        return False

    def loaded(self, _, event):
        if event == WebKit2.LoadEvent.FINISHED:
            self.ready = True
            if self.files:
                self.emit('fileLibrary', tracks=[])
                self.files.scan()
            else:
                self.sync()
            self.emit('size', mode=self.mode)
            self.configure()
            self.emit('pin', pinned=bool(self.prefs.get('pin')))

    def emit(self, kind, **fields):
        if self.ready:
            script = 'window.receiveShelfMessage(' + json.dumps(dict(type=kind, **fields)) + ')'
            self.web.evaluate_javascript(script, -1, None, None, None, None)

    def save(self, key, value):
        self.prefs[key] = value
        self.config.parent.mkdir(parents=True, exist_ok=True)
        temporary = self.config.with_suffix(f'.{os.getpid()}.tmp')
        temporary.write_text(json.dumps(self.prefs))
        temporary.replace(self.config)

    def sync(self):
        if not self.ready:
            return
        # VLC may export both a generic name and an instance name on one connection.
        unique = {}
        for name in sorted(self.players.proxies):
            unique.setdefault(self.players.owners[name], name)
        players = {name: self.players.proxies[name] for name in unique.values()}
        labels = {name: self.players.labels[name] for name in sorted(players)}
        counts = Counter(labels.values())
        for name, label in labels.items():
            if counts[label] > 1:
                labels[name] = f'{label} ({name.rsplit(".", 1)[-1]})'
        if labels != self.labels:
            self.labels = labels
            self.emit('runningPlayers', players=list(labels), labels=labels)
        preferred = self.prefs.get('source')
        if preferred in players:
            selected = preferred
        elif self.source in players:
            selected = self.source
        else:
            selected = next((name for name, proxy in players.items()
                             if proxy.get_cached_property('PlaybackStatus').unpack() == 'Playing'),
                            next(iter(labels), ''))
        if selected != self.source:
            self.close_lyrics()
            self.source = selected
            self.last = None
            self.emit('source', source=selected)
        state = describe(players[selected]) if selected else {}
        if self.last != state:
            self.last = state
            self.emit('media', state=state)
            self.set_lyrics(state.get('lyrics'))

    def close_lyrics(self):
        if self.lyrics_panel:
            self.lyrics_panel.destroy()

    def set_lyrics(self, value):
        if not self.lyrics_label:
            return
        text = value.strip() if isinstance(value, str) else ''
        if not text:
            text = 'No lyrics available for this track' if self.language == 'en' else '当前歌曲暂无可用歌词'
        if text != self.lyrics_label.get_text():
            self.lyrics_label.set_text(text)
            self.lyrics_panel.get_child().get_vadjustment().set_value(0)

    def show_lyrics(self):
        if self.mini_mode:
            return
        if self.lyrics_panel:
            self.lyrics_panel.present()
            return
        panel = self.lyrics_panel = Gtk.Window(title='Lyrics' if self.language == 'en' else '歌词')
        panel.set_transient_for(self.window)
        panel.set_destroy_with_parent(True)
        panel.set_keep_above(bool(self.prefs.get('pin')))
        panel.set_skip_taskbar_hint(True)
        panel.set_focus_on_map(False)
        panel.set_default_size(340, 225)
        def closed(_):
            self.lyrics_panel = self.lyrics_label = None
        panel.connect('destroy', closed)
        panel.connect('key-press-event', lambda _, event: self.close_lyrics() if event.keyval == Gdk.KEY_Escape else False)
        scroll = Gtk.ScrolledWindow()
        scroll.set_policy(Gtk.PolicyType.NEVER, Gtk.PolicyType.AUTOMATIC)
        label = self.lyrics_label = Gtk.Label(xalign=0, yalign=0)
        label.set_line_wrap(True)
        label.set_line_wrap_mode(Pango.WrapMode.WORD_CHAR)
        label.set_max_width_chars(1)
        style = Gtk.CssProvider()
        style.load_from_data(b'label { padding: 14px 20px; background: white; color: #171719; font-size: 16px; font-weight: 600; }')
        label.get_style_context().add_provider(style, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        scroll.add(label)
        panel.add(scroll)
        self.set_lyrics((self.last or {}).get('lyrics'))
        if self.files:
            self.files.read_lyrics(self.set_lyrics)
        self.place_lyrics()
        panel.show_all()

    def place_lyrics(self):
        panel = self.lyrics_panel
        if not panel:
            return
        area = self.window.get_display().get_monitor_at_window(self.window.get_window()).get_workarea()
        x, y = self.window.get_position()
        width, height = self.window.get_size()
        w, h = panel.get_size()
        left = max(area.x, min(x + (width-w)//2, area.x + area.width-w))
        top = y + height + 4
        if top + h > area.y + area.height:
            top = max(area.y, y-h-4)
        panel.move(left, top)

    def size(self, mode):
        area = self.window.get_display().get_monitor_at_window(self.window.get_window()).get_workarea()
        self.mode = mode if mode in ('wide', 'half') else 'classic'
        width = {'classic': min(472, area.width), 'half': area.width // 2, 'wide': area.width}[self.mode]
        self.window.resize(width, 306)
        self.emit('size', mode=self.mode)

    def configure(self, *_):
        if not self.ready or not self.window.get_window():
            return False
        self.place_lyrics()
        if self.restored_input_size is not None and self.restored_input_size != tuple(self.window.get_size()):
            self.restore_input()
        area = self.window.get_display().get_monitor_at_window(self.window.get_window()).get_workarea()
        _, y = self.window.get_position()
        bottom = abs(y + self.window.get_size().height - area.y - area.height) <= 2
        if self.bottom_dock != bottom:
            self.bottom_dock = bottom
            self.emit('dock', bottom=bottom)
        return False

    def restore_input(self):
        self.restored_input_size = tuple(self.window.get_size())
        region = cairo.Region(cairo.RectangleInt(0, 0, *self.restored_input_size))
        self.window.get_window().input_shape_combine_region(region, 0, 0)

    def shape(self, encoded):
        window = self.window.get_window()
        if not encoded:
            window.shape_combine_region(None, 0, 0)
            self.restore_input()
            return
        self.restored_input_size = None
        region = cairo.Region()
        w, h = self.window.get_size()
        for block in encoded.split(';')[:4]:
            x, y, width, height, radius = (int(n) / 10000 for n in block.split(','))
            x, y, width, height = round(x*w), round(y*h), round(width*w), round(height*h)
            radius = min(round(radius*h), width//2, height//2)
            if width < 1 or height < 1:
                continue
            if height > 2*radius:
                region.union(cairo.RectangleInt(x, y+radius, width, height-2*radius))
            for row in range(radius):
                inset = round(radius-math.sqrt(radius**2-(radius-row-.5)**2))
                for edge in (y+row, y+height-row-1):
                    region.union(cairo.RectangleInt(x+inset, edge, width-2*inset, 1))
        window.shape_combine_region(region, 0, 0)
        window.input_shape_combine_region(region, 0, 0)

    def message(self, raw):
        cmd, _, arg = raw.partition(':')
        if cmd == 'lyrics':
            self.show_lyrics()
            return
        if self.files:
            if cmd in ('pickFolder', 'pickFiles', 'filePlay', 'filePause', 'fileResume'):
                self.files.command(cmd, arg)
                if cmd == 'filePlay' and self.lyrics_panel:
                    self.set_lyrics('')
                    self.files.read_lyrics(self.set_lyrics)
                return
            if cmd not in ('shape','miniMode','miniDrag','pin','size','close','dragStart','browse'):
                return
        if cmd == 'shape':
            self.shape(arg)
        elif cmd == 'miniMode':
            self.mini_mode = arg == 'on'
            self.mini_slide = None
            if self.mini_mode:
                self.close_lyrics()
        elif cmd == 'miniDrag' and self.mini_mode:
            if arg == 'start':
                area = self.window.get_display().get_monitor_at_window(self.window.get_window()).get_workarea()
                self.mini_slide = (self.window.get_position()[0], area)
            elif arg == 'end':
                self.mini_slide = None
            elif self.mini_slide and arg.lstrip('-').isdigit():
                start, area = self.mini_slide
                width, height = self.window.get_size()
                x = max(area.x, min(area.x + area.width - width, start + round(int(arg) * width / 10000)))
                self.window.move(x, area.y + area.height - height)
        elif cmd == 'source' and arg in self.players.proxies:
            self.save('source', arg)
            self.sync()
        elif cmd == 'pin':
            pinned = not self.prefs.get('pin', False)
            self.save('pin', pinned)
            self.window.set_keep_above(pinned)
            if self.lyrics_panel:
                self.lyrics_panel.set_keep_above(pinned)
            self.emit('pin', pinned=pinned)
        elif cmd == 'size':
            self.size(arg.split(':')[0])
            self.save('size', self.mode)
        elif cmd == 'close':
            self.window.destroy()
        elif cmd == 'dragStart' and not self.mini_mode:
            pointer = self.window.get_display().get_default_seat().get_pointer()
            _, x, y = pointer.get_position()
            self.window.begin_move_drag(1, x, y, Gtk.get_current_event_time())
        elif cmd == 'browse' and arg.isdecimal():
            if self.idle_timer:
                GLib.source_remove(self.idle_timer)
            def idle():
                self.idle_timer = 0
                self.emit('idle', sequence=int(arg))
                return False
            self.idle_timer = GLib.timeout_add(2500, idle)
        elif cmd == 'syncPlayback':
            self.sync()
        elif cmd in ('toggle', 'resume', 'nextTrack', 'previousTrack', 'repeatOne', 'repeatAlbum', 'repeatOff'):
            name = self.source
            serial = int(arg) if cmd == 'resume' and arg.isdecimal() else 0
            error = 'The player did not confirm the change.' if self.language == 'en' else '播放器未确认操作。'
            def finished(ok):
                if name != self.source:
                    return
                self.sync()
                if serial:
                    if self.resume_timer:
                        GLib.source_remove(self.resume_timer)
                        self.resume_timer = 0
                    def confirm():
                        self.resume_timer = 0
                        if name == self.source and not (self.last or {}).get('playing'):
                            self.emit('playFailed', serial=serial, message=error)
                        return False
                    if ok:
                        self.resume_timer = GLib.timeout_add(4000, confirm)
                    else:
                        confirm()
                else:
                    self.emit('albumCommandDone', message='' if ok else error)
            self.players.command(name, cmd, finished)


if __name__ == '__main__':
    root = Path(__file__).resolve().parent
    try:
        shelf = Shelf(root, (root / 'edition').read_text().strip())
        Gtk.main()
    except GLib.Error as error:
        print(error.message, file=sys.stderr)
        sys.exit(1)
