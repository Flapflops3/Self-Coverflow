"""Run through the actual packaged GTK/WebKit UI with an isolated library."""
import json
import os
import sys
import tempfile
import time
from pathlib import Path

package, audio = map(lambda p: Path(p).resolve(), sys.argv[1:3])
sys.path.insert(0, str(package))
with tempfile.TemporaryDirectory() as temp:
    for key in ('CONFIG','DATA','CACHE'):
        os.environ['XDG_'+key+'_HOME'] = temp+'/'+key
    from shelf import Shelf, GLib
    from local_files import Gst
    edition = (package/'edition').read_text().strip()
    def wait(condition, description):
        deadline = time.monotonic()+45
        while time.monotonic()<deadline:
            while GLib.MainContext.default().iteration(False):
                pass
            if condition():
                return
            time.sleep(.02)
        raise RuntimeError(description)
    def js(expression):
        result = []
        def received(web, task):
            value = web.evaluate_javascript_finish(task)
            result.append(json.loads(value.to_json(0)))
        shelf.web.evaluate_javascript(expression,-1,None,None,None,received)
        wait(lambda: result, expression)
        return result[0]
    def loaded():
        return shelf.ready and not shelf.files.scanning
    shelf=Shelf(package,edition)
    wait(loaded,'load')
    shelf.files.scan([audio])
    wait(lambda: not shelf.files.scanning,'scan')
    script=Path(__file__).with_name('controls.js').read_text()
    js(script+';true')
    advanced=set()
    def finished():
        p=shelf.files.player
        if p and p.query_position(Gst.Format.TIME)[1] > 300*Gst.MSECOND:
            advanced.add(Path(p.get_property('current-uri') or p.get_property('uri') or '').suffix)
        return js('window.checkResult || ""')
    wait(finished,'playback controls '+edition)
    assert js('window.checkResult')=='pass', js('window.checkResult')
    assert advanced=={'.mp3','.flac'}, advanced
    shelf.window.destroy()
    shelf=Shelf(package,edition)
    wait(loaded,'reopen')
    wait(lambda:js('all.length')==4,'remembered library')
    print(edition,'passed UI, decoded MP3/FLAC position, embedded images, restart')
    shelf.window.destroy()
