"""Run against installed packages under dbus-run-session and xvfb-run."""
import json
import os
import subprocess
import sys
import tempfile
import time
from pathlib import Path

lang = sys.argv[1]
installed = Path(os.environ.get('SHELF_TEST_PACKAGE', '/usr/share/self-coverflow-' + lang))
sys.path.insert(0, str(installed))


def until(predicate, label):
    deadline = time.monotonic() + 12
    while time.monotonic() < deadline:
        while GLib.MainContext.default().iteration(False):
            pass
        if predicate():
            return
        time.sleep(.035)
    raise AssertionError(f'{label}: selected={shelf.source}, owners={shelf.players.owners}, '
                         f'title={(shelf.last or {}).get("title")}, playing={(shelf.last or {}).get("playing")}')


def js(script):
    result = []
    def finished(web, task):
        try:
            result.append(web.evaluate_javascript_finish(task).to_json(0))
        except GLib.Error as error:
            result.append(error)
    shelf.web.evaluate_javascript(script, -1, None, None, None, finished)
    until(lambda: bool(result), script)
    if isinstance(result[0], Exception):
        raise result[0]
    return json.loads(result[0])


def click(id_):
    js(f"document.getElementById('{id_}').click(); true")


def displayed(expr, label):
    until(lambda: js('Boolean(' + expr + ')'), label)
    print(lang, label, flush=True)


with tempfile.TemporaryDirectory() as folder:
    os.environ['XDG_CONFIG_HOME'] = folder
    os.environ['XDG_DATA_HOME'] = folder + '/data'
    os.environ['XDG_CACHE_HOME'] = folder + '/cache'
    # GLib caches the XDG directories when GTK is imported.
    from shelf import Shelf, GLib
    assert Path(GLib.get_user_config_dir()) == Path(folder)
    files = []
    for number in (1, 2):
        track = f'{folder}/{number}.mp3'
        subprocess.run(['ffmpeg', '-loglevel', 'error', '-f', 'lavfi', '-i', 'anullsrc', '-i',
                        str(installed / 'icon.png'), '-map', '0:a', '-map', '1:v', '-t', '90',
                        '-c:v', 'copy', '-disposition:v', 'attached_pic', '-metadata', f'title=Song {number}',
                        '-metadata', f'album=Album {number}', '-metadata', 'artist=Shelf Test', track], check=True)
        files.append(track)
    shelf = Shelf(installed, lang)
    until(lambda: shelf.ready, 'WebKit load')
    displayed("document.documentElement.lang.startsWith('" + lang + "') && $('transport').disabled && !source",
              'localized shelf with no player')
    with subprocess.Popen(['cvlc', '-I', 'dummy', '--aout', 'dummy',
                           '--no-video', '--no-one-instance', *files],
                          stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as vlc:
        try:
            displayed("media.playing && $('album').textContent === 'Album 1' && media.artist === 'Shelf Test'",
                      'live VLC metadata')
            displayed("Boolean(document.querySelector('.cover img')?.naturalWidth)", 'decoded cover art')
            click('transport')
            displayed('media.paused', 'pause')
            click('transport')
            displayed("media.playing && !pendingPlay", 'resume')
            click('next')
            displayed("media.title === 'Song 2' && all.length === 2", 'next track and album history')
            click('prev')
            displayed("media.title === 'Song 1'", 'previous track')
            for mode in ('album', 'one', 'off'):
                click('repeat')
                displayed(f"media.repeatMode === '{mode}' && !transportBusy", 'repeat ' + mode)
            click('pin')
            displayed("$('pin').getAttribute('aria-pressed') === 'true'", 'pin state')
            for mode in ('half', 'wide', 'classic'):
                click('sizeHandle')
                displayed(f"document.body.dataset.mode === '{mode}' && innerHeight === 306", 'width ' + mode)
            area = shelf.window.get_display().get_monitor_at_window(shelf.window.get_window()).get_workarea()
            shelf.window.move(area.x + 20, area.y + area.height - shelf.window.get_size().height)
            until(lambda: shelf.bottom_dock, 'bottom dock')
            js("sizeHandle.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown'})); true")
            displayed("document.querySelector('main.mini') && !$('miniSleeve').hidden && $('miniSleeve').querySelector('img').naturalWidth", 'fold to playing sleeve')
            displayed("Math.abs($('miniRail').getBoundingClientRect().bottom-innerHeight)<2", 'rail touches desktop bottom')
            start_x = shelf.window.get_position()[0]
            shelf.message('miniDrag:start')
            shelf.message('miniDrag:1000')
            shelf.message('miniDrag:end')
            until(lambda: shelf.window.get_position()[0] > start_x and shelf.bottom_dock, 'slide along bottom edge')
            click('miniRail')
            displayed("!$('miniLyrics').hidden && $('miniLyrics').offsetHeight>80 && $('miniLyrics').offsetWidth===$('miniRail').offsetWidth", 'equal-width drawer')
            click('sizeHandle')
            displayed("!document.querySelector('main.folding') && $('miniLyrics').hidden", 'return to Classic')
            click('searchToggle')
            js("query.value='Album 2'; query.dispatchEvent(new Event('input')); query.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true})); true")
            displayed("$('album').textContent === 'Album 2'", 'search history')
            displayed("runningPlayers.length === 1 && $('playerControl').hidden", 'one player listed once')
            with subprocess.Popen(['cvlc', '-I', 'dummy', '--aout', 'dummy',
                                   '--no-video', '--no-one-instance', files[1]],
                                  stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) as second:
                try:
                    displayed("runningPlayers.length === 2 && !$('playerControl').hidden", 'two live players')
                    click('playerButton')
                    js("playerMenu.querySelector('[aria-checked=false]').click(); true")
                    displayed("media.title === 'Song 2' && media.playing", 'switch to second player')
                    click('transport')
                    displayed('media.paused', 'pause second player')
                finally:
                    second.terminate()
            displayed("runningPlayers.length === 1 && media.playing && media.title === 'Song 1'",
                      'fallback to first player still playing')
        finally:
            vlc.terminate()
    displayed("!source && $('transport').disabled", 'player exit')
    shelf.window.destroy()
