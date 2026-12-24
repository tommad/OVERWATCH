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
