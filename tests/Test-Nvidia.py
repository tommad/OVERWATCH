"""Use local stand-ins for a grouped NVIDIA bank, driver and model."""
from pathlib import Path
from types import SimpleNamespace
import hashlib
import json
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT/'setup'), str(ROOT/'services')]
import launch
import server

def sha(data):
    return hashlib.sha256(data).hexdigest()

def write_json(path, data):
    path.write_text(json.dumps(data), encoding='utf8')
    return sha(path.read_bytes())

def fixture(path):
    bundle = path/'bundled'
    bundle.mkdir()
    packages, files = [], []
    for key, name in [('cuda', 'sidecar/cuda/cublas64_12.dll'), ('model', 'sidecar/models/large-v3-turbo/model.bin')]:
        payload = key.encode()
        archive = bundle/(key+'.zip')
        with zipfile.ZipFile(archive, 'w') as writer:
            writer.writestr(name, payload)
        data = archive.read_bytes()
        info = dict(path=name,bytes=len(payload),sha256=sha(payload))
        files.append(dict(info,package=key))
        part = dict(url='bundle:'+archive.name,bytes=len(data),sha256=sha(data))
        manifest = dict(schema=1,bank_id=key,files=[info],startup_files=[name],parts=[part],archive_sha256=sha(data))
        pin = write_json(bundle/(key+'.json'),manifest)
        packages.append(dict(id=key,bank_id=key,download_bytes=len(data),manifest_url='bundle:'+key+'.json',manifest_sha256=pin))
    bank = 'overwatch-nvidia-stt-1'
    manifest = dict(schema=2,bank_id=bank,packages=packages,files=files,startup_files=[files[0]['path']])
    pin = write_json(bundle/'root.json',manifest)
    descriptor = dict(bank_id=bank,manifest_url='bundle:root.json',manifest_sha256=pin,verify_all_sizes=True)
    write_json(path/'gpu-release.json',descriptor)
    return descriptor

def exercise(path):
    descriptor = fixture(path)
    data = path/'data'
    status = path/'status.json'
    cancel = path/'stop'
    def run(*args,expected='ready'):
        status.unlink(missing_ok=True)
        result = subprocess.run([sys.executable,'-B',str(ROOT/'setup/setup.py'),'--root',str(data),
            '--descriptor',str(path/'gpu-release.json'),'--status',str(status),'--cancel',str(cancel),*args],
            timeout=20,capture_output=True,text=True)
        response = json.loads(status.read_bytes())
        assert response['state']==expected, (result.stderr,response)
        if expected=='ready':
            assert result.returncode==0
            return Path(response['bank_path'])
    run(expected='needed')
    # Simulate power loss while writing the staged activation marker.
    stage = data/(descriptor['bank_id']+'.staging')
    # Initialize ownership normally before introducing interrupted work.
    cancel.touch()
    run('--install',expected='paused')
    cancel.unlink()
    stage.mkdir(parents=True,exist_ok=True)
    (stage/'bank.ready.json.pending').write_bytes(b'{"bank_id":')
    bank = run('--install')
    assert not (bank/'bank.ready.json.pending').exists()
    print('PASS resume after interrupted grouped activation marker write')
    assert (bank/'sidecar/cuda/cublas64_12.dll').read_bytes()==b'cuda'
    repair = ('--install','--repair-nvidia')
    run(*repair)
    assert not list(data.glob('previous-*'))
    print('PASS grouped install and no-op full verification')
    model = bank/'sidecar/models/large-v3-turbo/model.bin'
    model.write_bytes(b'bad!!')
    # A startup size check cannot detect this, a repair must.
    (path/'bundled/cuda.zip').unlink()
    cancel.touch()
    run(*repair,expected='paused')
    cancel.unlink()
    assert model.read_bytes()==b'bad!!'
    run(*repair)
    assert model.read_bytes()==b'model'
    assert list(data.glob('previous-*'))
    print('PASS paused repair preserves active files and reuses intact component without archive')
    (bank/'bank.ready.json').unlink()
    run('--install')
    assert (bank/'bank.ready.json').is_file()
    old = json.loads((bank/'bank.manifest.json').read_bytes())
    old['packages'][0]['manifest_url']='bundle:retired.json'
    oldpin=write_json(bank/'bank.manifest.json',old)
    descriptor['previous_manifest_sha256s']=[oldpin]
    write_json(path/'gpu-release.json',descriptor)
    write_json(bank/'bank.ready.json',dict(bank_id=bank.name,manifest_sha256=oldpin,files=2))
    model.unlink()
    run(*repair)
    assert model.read_bytes()==b'model'
    print('PASS pinned previous delivery repair and missing marker recovery')
    (bank/'bank.ready.json').unlink()
    (bank/'bank.manifest.json').write_bytes(b'unrelated')
    run(*repair,expected='error')
    assert model.read_bytes()==b'model'
    print('PASS unknown existing bank remains untouched')
    cpu=path/'runtime'
    (cpu/'deps').mkdir(parents=True)
    for parent in (cpu/'models/base.en',bank/'sidecar/models/large-v3-turbo'):
        parent.mkdir(exist_ok=True,parents=True)
        for name in ('model.bin','config.json','tokenizer.json'):
            (parent/name).touch()
    env=dict(OVERWATCH_VERIFIED_NVIDIA_SPEECH=str(bank),OVERWATCH_STT_BACKEND='auto')
    plan=launch.build_plan(cpu,[],env)
    assert plan['backend']=='cpu' and plan['warnings'] and not plan['dll_paths']
    for name in ('cudnn64_9.dll','cudart64_12.dll'):
        (bank/'sidecar/cuda'/name).touch()
    plan=launch.build_plan(cpu,[],env)
    assert plan['backend']=='auto' and str((bank/'sidecar/cuda').resolve()) in plan['dll_paths']
    assert str((bank/'sidecar/models/large-v3-turbo').resolve()) in plan['arguments']
    print('PASS incomplete runtime falls back to CPU and complete add-on selects GPU model')

def probe():
    opts=SimpleNamespace(stt_cpu_model='base.en',stt_model='large-v3-turbo',stt_device='auto',
                         stt_compute_type='auto',stt_beam_size=5,stt_with_timestamps=False)
    def broken(*args):
        raise RuntimeError('CUDA unavailable')
    def load(model,**kwargs):
        return model,kwargs['device'],kwargs['compute_type']
    sys.modules['faster_whisper']=SimpleNamespace(WhisperModel=load)
    driver=SimpleNamespace(get_cuda_device_count=lambda:1,get_supported_compute_types=broken)
    sys.modules['ctranslate2']=driver
    for types in (broken,lambda device:set()):
        driver.get_supported_compute_types=types
        assert server.LocalRecognizer(opts).model==('base.en','cpu','int8')
    driver.get_supported_compute_types=lambda device:{'float16','int8_float16'}
    assert server.LocalRecognizer(opts).model==('large-v3-turbo','cuda','int8_float16')
    driver.get_cuda_device_count=broken
    assert server.LocalRecognizer(opts).model==('base.en','cpu','int8')
    print('PASS capability query failure, empty driver result, supported NVIDIA and no GPU')

with tempfile.TemporaryDirectory() as temp:
    exercise(Path(temp))
probe()
