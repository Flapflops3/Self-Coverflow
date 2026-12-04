"""Build independent English and Simplified Chinese Debian packages."""
import base64
import shutil
import subprocess
import tempfile
import sys
from pathlib import Path

import gi
gi.require_version('GdkPixbuf', '2.0')
from gi.repository import GdkPixbuf

ROOT = Path(__file__).resolve().parents[1]
VERSION = '1.0.0~beta7-1'


def build(stage, lang, local=False):
    version = '1.0.0~local1-1' if local else VERSION
    package = 'self-coverflow-local-' + lang if local else 'self-coverflow-' + lang
    resources = stage / 'usr/share' / package
    ui = resources / 'ui'
    ui.mkdir(parents=True)
    for name in ('shelf.py', 'mpris.py'):
        shutil.copyfile(ROOT / 'linux' / name, resources / name)
    (resources / 'edition').write_text(lang)
    if local:
        (resources / 'local-files').touch()
        shutil.copyfile(ROOT / 'local/player.js', ui / 'player.js')
        shutil.copyfile(ROOT / 'linux/local_files.py', resources / 'local_files.py')
    app = ROOT / 'app'
    localized = ROOT / 'locales/en' if lang == 'en' else app
    for name in ('shelf.css', 'shelf.js', 'compact.js'):
        shutil.copyfile(app / name, ui / name)
    shutil.copyfile(localized / 'strings.js', ui / 'strings.js')
    shutil.copyfile(ROOT / 'mac/bridge.js', ui / 'bridge.js')
    html = (localized / 'index.html').read_text()
    html = html.replace('https://art.local', 'shelf-art:' if local else 'https: http:').replace('https://shelf.local/disc-drive.wav', 'data:')
    html = html.replace('<script defer src="strings.js">', '<script defer src="bridge.js"></script><script defer src="strings.js">')
    if local:
        html = html.replace('src="compact.js"></script>', 'src="compact.js"></script><script defer src="player.js"></script>')
    (ui / 'index.html').write_text(html)
    wav = base64.b64encode((app / 'disc-drive.wav').read_bytes()).decode()
    sound = (app / 'drive-sound.js').read_text().replace("fetch('disc-drive.wav')", "fetch('data:audio/wav;base64," + wav + "')")
    (ui / 'drive-sound.js').write_text(sound)
    GdkPixbuf.Pixbuf.new_from_file(str(app / 'record.ico')).savev(str(resources / 'icon.png'), 'png', [], [])
    launch = stage / 'usr/bin' / package
    launch.parent.mkdir(parents=True)
    launch.write_text(f'#!/bin/sh\nexec /usr/bin/python3 /usr/share/{package}/shelf.py "$@"\n')
    launch.chmod(0o755)
    entry = stage / 'usr/share/applications' / (package + '.desktop')
    entry.parent.mkdir(parents=True)
    title = 'Self Coverflow' if lang == 'en' else '唱片架（中文版）'
    if local:
        title = 'Self Coverflow · Local Files' if lang == 'en' else '唱片架 · 本地文件'
    entry.write_text(f'[Desktop Entry]\nType=Application\nName={title}\nExec={package}\n'
                     f'Icon=/usr/share/{package}/icon.png\nTerminal=false\nCategories=AudioVideo;Audio;Player;\n')
    control = stage / 'DEBIAN/control'
    control.parent.mkdir()
    extra = ', python3-mutagen, gir1.2-gstreamer-1.0, gstreamer1.0-plugins-base, gstreamer1.0-plugins-good, gstreamer1.0-pulseaudio | gstreamer1.0-alsa' if local else ''
    source = 'local MP3 and FLAC files' if local else 'MPRIS music players'
    control.write_text(f'Package: {package}\nVersion: {version}\nArchitecture: all\n'
                       'Maintainer: Flapflops3\nSection: sound\nPriority: optional\n'
                       f'Depends: python3 (>= 3.9), python3-gi, python3-gi-cairo, gir1.2-gtk-3.0, gir1.2-webkit2-4.1 (>= 2.40){extra}\n'
                       'Homepage: https://github.com/Flapflops3/Self-Coverflow\n'
                       f'Description: Cover Flow desktop shelf for {source} ({lang})\n')
    output = ROOT / 'dist' / (f'Self-Coverflow-Local-Linux-{lang}.deb' if local else f'{package}_{version}_all.deb')
    output.parent.mkdir(exist_ok=True)
    subprocess.run(['dpkg-deb', '--root-owner-group', '--build', str(stage), str(output)], check=True)


if __name__ == '__main__':
    for edition in ('en', 'zh'):
        with tempfile.TemporaryDirectory() as stage:
            build(Path(stage), edition, "--local" in sys.argv)
