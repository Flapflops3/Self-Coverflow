"""Offline local cover regression. Only synthetic FLAC files, no playback."""
import hashlib
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import gi
gi.require_version('GdkPixbuf', '2.0')
gi.require_version('Gtk', '3.0')
from local_files import LocalFiles, GdkPixbuf, GLib
from mutagen.flac import FLAC, Picture


def fixtures(root, symlinks=True):
    """Also usable for the isolated Windows scanner test."""
    sample = root / 'sample.flac'
    subprocess.run(['ffmpeg', '-loglevel', 'error', '-nostdin', '-f', 'lavfi',
                    '-i', 'anullsrc=r=44100:cl=mono', '-t', '0.05', str(sample)], check=True)

    def image(color):
        bitmap = GdkPixbuf.Pixbuf.new(GdkPixbuf.Colorspace.RGB, False, 8, 10, 10)
        bitmap.fill(color)
        return bitmap.save_to_bufferv('png', [], [])[1]

    red, blue = image(0xff0000ff), image(0x0000ffff)
    (root / 'red.png').write_bytes(red)
    (root / 'blue.png').write_bytes(blue)

    def track(folder, album, name, pictures=()):
        directory = root / folder
        directory.mkdir(exist_ok=True, parents=True)
        target = directory / (name + '.flac')
        shutil.copyfile(sample, target)
        audio = FLAC(target)
        audio['albumartist'] = 'Demo'
        audio['album'] = album
        audio['title'] = name
        for kind, data in pictures:
            picture = Picture()
            picture.type, picture.data, picture.mime = kind, data, 'image/png'
            audio.add_picture(picture)
        audio.save()
        return directory

    track('music/a', 'Embedded', 'One', [(4, blue)])
    track('music/a', 'Embedded', 'Two', [(3, b'broken'), (3, red)]).joinpath('cover.png').write_bytes(blue)
    track('music/b', 'Folder', 'Three').joinpath('Cover.jpg').write_bytes(b'broken')
    (root / 'music/b/FOLDER.PNG').write_bytes(blue)
    track('music/c', 'Mixed A', 'Four').joinpath('cover.png').write_bytes(blue)
    track('music/c', 'Mixed B', 'Five')
    track('music/d', 'Private', 'Six').joinpath('family.png').write_bytes(blue)
    track('single', 'Single file', 'Seven').joinpath('cover.png').write_bytes(red)
    track('music/e', 'Back', 'Eight', [(3, b'broken'), (4, blue)])
    track('music/f', 'Split', 'Nine').joinpath('front.png').write_bytes(red)
    track('music/g', 'Split', 'Ten')
    if symlinks:
        (root / 'music/d/front.png').symlink_to(root / 'red.png')
        (root / 'music/d/symlink.flac').symlink_to(root / 'sample.flac')


class LocalArtworkTest(unittest.TestCase):
    def test_scan(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            fixtures(root)
            scan = LocalFiles.__new__(LocalFiles)
            scan.roots = [str(root / 'music'), str(root / 'single/Seven.flac')]
            scan.scanning = False
            scan.cache = root / 'cache'
            scan.cache.mkdir()
            scan.shelf = self
            red, blue = [hashlib.sha256((root / name).read_bytes()).hexdigest() for name in ('red.png', 'blue.png')]
            (scan.cache / red).write_bytes(b'broken')
            with patch.object(GLib, 'idle_add', lambda fn, *args: fn(*args)), \
                 patch('local_files.threading.Thread.start', lambda thread: thread.run()):
                scan.scan()
            artwork = {(row['album'], row['art'].split('/')[-1]) for row in scan.tracks if row['art']}
            self.assertEqual(len(scan.tracks), 10)
            self.assertEqual(artwork, {('Embedded', red), ('Folder', blue), ('Back', blue)})
            self.assertTrue(GdkPixbuf.Pixbuf.new_from_file(str(scan.cache / red)))

    def emit(self, event, **fields):
        if event == 'notice':
            self.fail(fields['message'])


if __name__ == '__main__':
    if len(sys.argv) == 3 and sys.argv[1] == '--fixtures':
        fixtures(Path(sys.argv[2]), False)
    else:
        unittest.main()
