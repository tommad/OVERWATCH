import base64
import json
import subprocess
import sys
import tempfile
from pathlib import Path

source = (Path(__file__).resolve().parent.parent / "services").as_posix()
program = """
import sys,time
sys.path.insert(0, sys.argv[1])
import server
sys.stdout = sys.stderr
class Model:
    def transcribe(self, audio, prompt):
        if sys.argv[2] == 'stall': time.sleep(12)
        return 'private sample phrase'
server.STT_STATE.engine = Model()
server.STT_REQUEST_TIMEOUT_SECONDS = .15
server.serve_requests()
"""
request = json.dumps({'op':'transcribe', 'audio_b64':base64.b64encode(b'x'*2048).decode()}) + '\n'
for mode, expected in [('ok',0),('stall',75),('ok',0)]:
    run = subprocess.run([sys.executable, '-B', '-c', program, source, mode],
                         input=request, text=True, capture_output=True, timeout=5)
    answer = json.loads(run.stdout)
    assert run.returncode == expected, run.stderr
    assert 'private sample phrase' not in run.stderr, run.stderr
    assert (answer.get('code') == 'stt_timeout' if mode == 'stall'
            else answer.get('text') == 'private sample phrase'), answer
print('Speech worker: private stdout response, no transcript in logs, timeout exit, and new worker response passed.')

with tempfile.TemporaryDirectory(prefix='warmup-regression-',dir=Path(__file__).parent) as folder:
    temporary=Path(folder).resolve()
    assert temporary.is_relative_to(Path(__file__).resolve().parent)
    (temporary/'stt-warmup.wav').write_bytes(b'warm-up fixture')
    warmup_program="""
import os,sys,time
from types import SimpleNamespace
sys.path.insert(0,sys.argv[1])
import server
os.environ['OVERWATCH_RECOGNITION_DATA']=sys.argv[2]
class Hung:
    def transcribe(self,*args):time.sleep(12)
server.LocalRecognizer=lambda options:Hung()
server.STT_WARMUP_TIMEOUT_SECONDS=.05
server.initialize(SimpleNamespace())
"""
    result=subprocess.run([sys.executable,'-B','-c',warmup_program,source,str(temporary)],capture_output=True,text=True,timeout=5)
    assert result.returncode==75,(result.returncode,result.stderr)
print('Speech worker: hung first-inference warm-up exits within its deadline.')

