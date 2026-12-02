#!/usr/bin/python3
import json
import os
import sys
from pathlib import Path
from collections import Counter

import gi
gi.require_version('Gtk', '3.0')
gi.require_version('WebKit2', '4.1')
from gi.repository import GLib, Gtk, WebKit2

from mpris import Players, describe


class Shelf:
    def __init__(self, root, language):
        self.language = language
        self.page = (root / 'ui/index.html').as_uri()
        self.config = Path(GLib.get_user_config_dir()) / 'self-coverflow' / (language + '.json')
        try:
            self.prefs = json.loads(self.config.read_text())
            if not isinstance(self.prefs, dict):
                self.prefs = {}
        except (OSError, ValueError):
            self.prefs = {}
        self.window = Gtk.Window(title='Self Coverflow' if language == 'en' else '唱片架')
        self.window.set_decorated(False)
        self.window.set_default_size(472, 306)
        self.window.set_keep_above(bool(self.prefs.get('pin')))
        self.window.connect('destroy', lambda *_: Gtk.main_quit() if Gtk.main_level() else None)
        manager = WebKit2.UserContentManager()
        manager.register_script_message_handler('shelf')
        manager.connect('script-message-received::shelf',
                        lambda _, result: self.message(result.get_js_value().to_string()))
        edition_dir = 'self-coverflow-' + language
        data = WebKit2.WebsiteDataManager(
            base_data_directory=str(Path(GLib.get_user_data_dir()) / edition_dir),
            base_cache_directory=str(Path(GLib.get_user_cache_dir()) / edition_dir))
        context = WebKit2.WebContext.new_with_website_data_manager(data)
        self.web = WebKit2.WebView(web_context=context, user_content_manager=manager)
        self.window.add(self.web)
        self.ready = False
        self.source = None
        self.labels = None
        self.last = None
        self.idle_timer = 0
        self.resume_timer = 0
        self.players = Players(self.sync)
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
            self.sync()
            self.emit('size', mode=self.mode)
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
            self.source = selected
            self.last = None
            self.emit('source', source=selected)
        state = describe(players[selected]) if selected else {}
        if self.last != state:
            self.last = state
            self.emit('media', state=state)

    def size(self, mode):
        area = self.window.get_display().get_monitor_at_window(self.window.get_window()).get_workarea()
        self.mode = mode if mode in ('wide', 'half') else 'classic'
        width = {'classic': min(472, area.width), 'half': area.width // 2, 'wide': area.width}[self.mode]
        self.window.resize(width, 306)
        self.emit('size', mode=self.mode)

    def message(self, raw):
        cmd, _, arg = raw.partition(':')
        if cmd == 'source' and arg in self.players.proxies:
            self.save('source', arg)
            self.sync()
        elif cmd == 'pin':
            pinned = not self.prefs.get('pin', False)
            self.save('pin', pinned)
            self.window.set_keep_above(pinned)
            self.emit('pin', pinned=pinned)
        elif cmd == 'size':
            self.size(arg.split(':')[0])
            self.save('size', self.mode)
        elif cmd == 'close':
            self.window.destroy()
        elif cmd == 'dragStart':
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
