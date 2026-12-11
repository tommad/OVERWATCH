"""Start the approved shared clone pool using a portable or explicit local runtime."""
from pathlib import Path
import argparse,json,os,runpy,subprocess,sys

def build_plan(root,arguments,environment=None):
    root=Path(root).resolve();environment=os.environ if environment is None else environment
    config=Path(environment.get('OVERWATCH_LOCAL_RUNTIME_CONFIG',root/'local-runtime.json'))
    local=json.loads(config.read_text(encoding='utf-8-sig')) if config.is_file() else {}
    if local and local.get('schema')!=1:raise ValueError('Unsupported local runtime metadata')
    parser=argparse.ArgumentParser(add_help=False)
    parser.add_argument('--launcher-check',action='store_true')
    parser.add_argument('--device',choices=('auto','cpu','cuda'),default=environment.get('OVERWATCH_VOICE_DEVICE',local.get('clone_device','auto')))
    options,remaining=parser.parse_known_args(arguments)
    if options.device not in ('auto','cpu','cuda'):raise ValueError('Invalid clone voice device')
    workspace=Path(local.get('clone_workspace',root/'CloneVoice')).resolve()
    bundle=Path(local.get('clone_bundle',workspace/'Voices')).resolve()
    python=Path(local.get('clone_python',local.get('python',sys.executable))).resolve()
    cpu=Path(local.get('cpu_model',root/'models/base.en')).resolve()
    dependencies=[workspace/'deps',workspace/'radio-voice-deps',root/'deps',bundle,workspace]
    dlls=[workspace/'deps/torch/lib',workspace/'overlord-cuda-runtime/torch/lib',workspace/'radio-voice-deps/ctranslate2',root/'deps/ctranslate2']
    definitions=json.loads((bundle/'voices.json').read_text(encoding='utf-8-sig'))
    if 'overlord' not in definitions:raise ValueError('Approved Overwatch clone profile missing')
    for voice,entry in definitions.items():
        profile=(bundle/entry['profile']).resolve()
        if bundle not in profile.parents or not profile.is_file():raise ValueError('Assigned clone profile missing or outside its bundle: '+voice)
    if not python.is_file():raise FileNotFoundError('Clone Python runtime missing: '+str(python))
    for required in [workspace/'clone-model/config.json',workspace/'clone-model/model.safetensors',cpu/'model.bin']:
        if not required.is_file():raise FileNotFoundError('Clone service component missing: '+str(required))
    server=root/'radio_voice_service.py'
    if not server.is_file():raise FileNotFoundError('Shared clone service missing')
    args=['--workspace',str(workspace),'--bundle',str(bundle),'--device',options.device,'--cpu-model',str(cpu),
          '--cache-root',str(Path(environment.get('LOCALAPPDATA',root))/'OVERWATCH/clone-cache'),*remaining]
    return dict(python=str(python),server=str(server),workspace=str(workspace),bundle=str(bundle),voices=sorted(definitions),
                dependency_paths=[str(p) for p in dependencies if p.is_dir()],dll_paths=[str(p) for p in dlls if p.is_dir()],
                device=options.device,arguments=args,check_only=options.launcher_check)

def main():
    root=Path(__file__).resolve().parent;plan=build_plan(root,sys.argv[1:])
    if plan['check_only']:print(json.dumps(plan,indent=2));return
    if Path(plan['python']).resolve()!=Path(sys.executable).resolve():
        raise SystemExit(subprocess.run([plan['python'],str(root/'launch_clone.py'),*sys.argv[1:]]).returncode)
    sys.path[:0]=plan['dependency_paths']
    os.environ.update(TOKENIZERS_PARALLELISM='false',HF_HUB_OFFLINE='1',TRANSFORMERS_OFFLINE='1')
    sys.dont_write_bytecode=True
    numba_cache=Path(os.environ.get('LOCALAPPDATA',root))/'OVERWATCH/numba-cache'
    numba_cache.mkdir(parents=True,exist_ok=True)
    os.environ['NUMBA_CACHE_DIR']=str(numba_cache)
    os.environ.setdefault('OMP_NUM_THREADS','2');os.environ.setdefault('MKL_NUM_THREADS','2')
    handles=[os.add_dll_directory(p) for p in plan['dll_paths']] if hasattr(os,'add_dll_directory') else []
    os.environ['PATH']=os.pathsep.join([*plan['dll_paths'],os.environ.get('PATH','')])
    sys.argv=[plan['server'],*plan['arguments']]
    runpy.run_path(plan['server'],run_name='__main__')

if __name__=='__main__':main()
