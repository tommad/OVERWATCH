import importlib.util
from pathlib import Path
import tempfile

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('overwatch_launch',ROOT/'services/launch.py')
launcher=importlib.util.module_from_spec(spec);spec.loader.exec_module(launcher)
with tempfile.TemporaryDirectory(prefix='launcher-regression-',dir=ROOT/'tests') as folder:
    bank=Path(folder).resolve();assert bank.is_relative_to(ROOT/'tests')
    (bank/'deps/ctranslate2').mkdir(parents=True)
    model=bank/'models/base.en';model.mkdir(parents=True)
    for name in ['model.bin','config.json','tokenizer.json']:(model/name).write_bytes(b'fixture')
    (bank/'server.py').write_text('raise RuntimeError("legacy bank code must never execute")')
    plan=launcher.build_plan(bank,['--stt-device','cuda'],{'OVERWATCH_STT_BACKEND':'cpu'})
    assert Path(plan['server'])==ROOT/'services/server.py'
    assert plan['arguments'][plan['arguments'].index('--stt-device')+1]=='cpu'
    assert plan['arguments'][plan['arguments'].index('--stt-cpu-model')+1]==str(model)
    (model/'model.bin').unlink()
    rejected=False
    try:launcher.build_plan(bank,[],{})
    except FileNotFoundError:rejected=True
    assert rejected
print('Launcher: plugin-owned worker code, separate model bank, forced CPU fallback, and missing-model rejection passed.')

# Drive the shipped launcher and worker over the same line protocol as the
# supervisor. Only model inference and hardware discovery are stand-ins.
def exercise_worker():
    import base64
    import json
    import os
    import subprocess
    import sys
    import threading
    import time

    with tempfile.TemporaryDirectory(prefix='overwatch-worker-') as folder:
        root = Path(folder)
        data = root/'sidecar'
        deps = data/'deps'
        deps.mkdir(parents=True)
        (deps/'ctranslate2.py').write_text('def get_cuda_device_count(): return 1\n'
            'def get_supported_compute_types(device): return {"float16"}\n')
        (deps/'faster_whisper.py').write_text("""
from pathlib import Path
from types import SimpleNamespace
class WhisperModel:
    def __init__(self, location, device, compute_type, local_files_only, **kwargs):
        assert local_files_only
        assert Path(location).name == ('base.en' if device=='cpu' else 'large-v3-turbo')
        self.device=device
    def transcribe(self, stream, **kwargs):
        data=stream.read()
        if self.device=='cuda' and data!=b'warmup':
            raise RuntimeError('CUDA unavailable during inference')
        return [SimpleNamespace(text='requesting departure')], None
""")
        gpu = root/'gpu/sidecar'
        for model in (data/'models/base.en',gpu/'models/large-v3-turbo'):
            model.mkdir(parents=True)
            for name in ('model.bin','config.json','tokenizer.json'):
                (model/name).write_bytes(b'{}')
        (gpu/'cuda').mkdir()
        for name in ('cublas64_12.dll','cudnn64_9.dll','cudart64_12.dll'):
            (gpu/'cuda'/name).touch()
        (data/'stt-warmup.wav').write_bytes(b'warmup')
        env = dict(os.environ, LOCALAPPDATA=str(root), OVERWATCH_GAME_PID='',
                   OVERWATCH_RECOGNITION_DATA=str(data), OVERWATCH_STT_BACKEND='auto',
                   OVERWATCH_VERIFIED_NVIDIA_SPEECH=str(gpu.parent))
        for attempt in range(2):
            if attempt:
                (gpu/'cuda/cudart64_12.dll').unlink()
            with subprocess.Popen([sys.executable,'-B','-u',str(ROOT/'services/launch.py')],
                    stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,env=env) as worker:
                deadline=threading.Timer(15,worker.kill)
                deadline.start()
                try:
                    def send(request):
                        worker.stdin.write(json.dumps(request).encode()+b'\n')
                        worker.stdin.flush()
                        return json.loads(worker.stdout.readline())
                    for _ in range(300):
                        state=send({'op':'health'})
                        if state['stt']!='loading':
                            break
                        time.sleep(.01)
                    assert state['stt']=='ok' and state['stt_device']==('cpu' if attempt else 'cuda'),state
                    assert 'error' in send({'op':'transcribe','audio_b64':'invalid!'})
                    for n in range(100):
                        response=send({'op':'transcribe','audio_b64':base64.b64encode(b'fixture').decode(),
                                       'prompt':'private test vocabulary'})
                        assert response=={'text':'requesting departure'},(n,response)
                    assert send({'op':'health'})['stt_device']=='cpu'
                    worker.stdin.close()
                    assert worker.wait(timeout=5)==0
                finally:
                    deadline.cancel()
                    if worker.poll() is None:
                        worker.kill()
        log=(root/'OVERWATCH/speech.log').read_text(encoding='utf8')
        assert 'requesting departure' not in log and 'private test vocabulary' not in log
        assert 'GPU recognition unavailable' in log and 'Incomplete NVIDIA speech add-on' in log

exercise_worker()
print('PASS real worker pipes, warmup, bad audio, simulated GPU failure, restart, CPU recovery and 200 requests')
