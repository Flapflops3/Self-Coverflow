"""Create small real audio fixtures for the two native players (requires FFmpeg)."""
import subprocess
import sys
from pathlib import Path

out = Path(sys.argv[1])
out.mkdir(parents=True, exist_ok=True)
art = Path(__file__).resolve().parents[2] / 'mac/fixture.jpg'
for ext, tagged, number in [('mp3', True, 1), ('mp3', True, 2), ('flac', True, 1),
                             ('mp3', False, 1), ('flac', False, 1)]:
    group = ext.upper() if tagged else 'Plain ' + ext
    folder = out / group
    folder.mkdir(exist_ok=True)
    command = ['ffmpeg', '-y', '-loglevel', 'error', '-f', 'lavfi', '-i',
               'sine=frequency=320:duration=4']
    if tagged:
        command += ['-i', str(art), '-map', '0:a', '-map', '1:v', '-c:v', 'copy',
                    '-disposition:v', 'attached_pic', '-metadata', 'album=' + group,
                    '-metadata', 'title=Track ' + str(number), '-metadata', 'artist=Fixture',
                    '-metadata', 'track=' + str(number)]
    subprocess.run(command + [str(folder / ('sample ' + str(number) + '.' + ext))], check=True)
