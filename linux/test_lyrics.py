"""Run with xvfb-run -a /usr/bin/python3 linux/test_lyrics.py. No player or bus is opened."""
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch

from shelf import Gtk, Shelf
from local_files import LocalFiles


class LyricsTests(unittest.TestCase):
    def setUp(self):
        s = self.s = Shelf.__new__(Shelf)
        s.language, s.prefs, s.files = 'en', {}, None
        s.lyrics_panel = s.lyrics_label = None
        s.ready, s.source, s.mode, s.mini_mode = True, 'player', 'half', False
        s.window = Gtk.Window()
        s.window.set_default_size(472, 306)
        s.window.show_all()
        self.addCleanup(s.window.destroy)
        s.emit = Mock()
        s.players = Mock(proxies={})
        s.last = {'paused': True, 'lyrics': 'Line one\nLine two'}

    def test_panel(self):
        s = self.s
        s.message('lyrics')
        panel = s.lyrics_panel
        self.assertFalse(panel.get_modal())
        self.assertTrue(panel.get_visible())
        self.assertEqual(s.lyrics_label.get_text(), s.last['lyrics'])
        s.message('lyrics:instant')
        self.assertIs(panel, s.lyrics_panel)
        self.assertEqual(s.mode, 'half')
        self.assertFalse(s.mini_mode)
        s.players.command.assert_not_called()
        s.set_lyrics('')
        self.assertEqual(s.lyrics_label.get_text(), 'No lyrics available for this track')
        s.message('miniMode:on')
        self.assertIsNone(s.lyrics_panel)
        s.message('miniMode:off')
        s.message('lyrics')
        s.labels = {}
        s.sync()
        self.assertIsNone(s.lyrics_panel)

    def test_empty_local_track(self):
        s = self.s
        s.files, s.language, s.last = Mock(), 'zh', None
        s.message('lyrics:instant')
        self.assertEqual(s.lyrics_label.get_text(), '当前歌曲暂无可用歌词')
        s.files.command.assert_not_called()
        s.window.destroy()
        self.assertIsNone(s.lyrics_panel)

    def test_embedded_tags(self):
        player = LocalFiles.__new__(LocalFiles)
        player.generation = 1
        values, pending = [], []
        with patch('local_files.threading.Thread') as job, patch('local_files.GLib.idle_add', pending.append), \
                patch('local_files.FLAC', return_value={'lyrics': ['A']}), patch('local_files.MP3') as mp3:
            job.side_effect = lambda target, **_: SimpleNamespace(start=target)
            mp3.return_value.tags.getall.return_value = [SimpleNamespace(text='B')]
            player.current_path = Path('demo.flac')
            player.read_lyrics(values.append)
            pending.pop()()
            player.read_lyrics(values.append)
            player.generation += 1
            player.current_path = Path('demo.mp3')
            pending.pop()()
            player.read_lyrics(values.append)
            pending.pop()()
        self.assertEqual(values, ['A', 'B'])


if __name__ == '__main__':
    unittest.main()
