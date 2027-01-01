"""Local first-run setup entry point; no system Python or package install needed."""
from pathlib import Path
import argparse,ctypes,json,os,sys,time
from bank_installer import Installer,InstallError,Cancelled,ready,atomic_json,valid_hash


def verified_descriptor(root, descriptor):
 bank=descriptor['bank_id']
 pin=descriptor['manifest_sha256']
 all_sizes=descriptor.get('verify_all_sizes',False)
 if ready(root,bank,pin,all_sizes=all_sizes):return True
 # The verified NVIDIA files are identical across the three delivery locations.
 if bank=='overwatch-nvidia-stt-1':
  for previous in descriptor.get('previous_manifest_sha256s',[]):
   if valid_hash(previous) and ready(root,bank,previous,all_sizes=True):return True
 return False


def verified_nvidia_bank(data_root, setup_dir):
 descriptor_path=setup_dir/'gpu-release.json'
 if not descriptor_path.is_file():return None
 try:
  descriptor=json.loads(descriptor_path.read_text(encoding='utf-8-sig'))
  bank=descriptor['bank_id'];pin=descriptor['manifest_sha256']
  if bank!='overwatch-nvidia-stt-1' or not valid_hash(pin):return None
  addon=Path(data_root).absolute()/'Addons'/'NvidiaSpeech'
  if verified_descriptor(addon,descriptor):return str(addon/bank)
 except (OSError, InstallError, KeyError, ValueError, TypeError):pass
 return None

def run():
 p=argparse.ArgumentParser();p.add_argument('--descriptor',required=True);p.add_argument('--root',required=True);p.add_argument('--status',required=True);p.add_argument('--cancel',required=True);p.add_argument('--parent',type=int,default=0);p.add_argument('--install',action='store_true');p.add_argument('--loopback-test',action='store_true')
 p.add_argument('--repair-nvidia',action='store_true')
 a=p.parse_args()
 status=Path(a.status);status.parent.mkdir(exist_ok=True,parents=True)
 descriptor_path=Path(a.descriptor).absolute()
 descriptor=json.loads(descriptor_path.read_text(encoding='utf-8-sig'))
 bank=descriptor['bank_id'];pin=descriptor['manifest_sha256']
 if not valid_hash(pin):raise InstallError('This setup package has no verified release manifest yet')
 import re
 if not re.fullmatch('[a-z0-9][a-z0-9_.-]{1,63}',bank):raise InstallError('Invalid radio bank identity')
 if a.repair_nvidia and (not a.install or bank!='overwatch-nvidia-stt-1'):
  raise InstallError('Repair requires an NVIDIA install descriptor')
 pins=descriptor.get('previous_manifest_sha256s',[]) if bank=='overwatch-nvidia-stt-1' else []
 if not isinstance(pins,list) or not all(valid_hash(pin) for pin in pins):raise InstallError('Invalid previous manifest list')
 def emit(state,message,**kw):atomic_json(status,dict(state=state,message=message,**kw))
 def verified(bank_root):
  options=dict(bank_path=str(Path(bank_root).absolute()/bank))
  if descriptor_path.name=='release.json':
   options['nvidia_path']=verified_nvidia_bank(a.root,descriptor_path.parent)
  emit('ready','Radio files verified',**options)
 try:
  if descriptor.get('delivery')=='catalog':
   bundled_root=descriptor_path.parent.parent
   if ready(bundled_root,bank,pin):
    verified(bundled_root);return 0
   raise InstallError('The radio bank included in the NOMM package could not be verified. Reinstall OVERWATCH in NOMM.')
  if not a.repair_nvidia and verified_descriptor(a.root,descriptor):verified(a.root);return 0
 except (FileNotFoundError,KeyError,ValueError):pass
 if descriptor.get('delivery')=='catalog':
  raise InstallError('The radio bank included in the NOMM package is incomplete. Reinstall OVERWATCH in NOMM.')
 if not a.install:emit('needed','Download radio files to finish setup');return 0
 parent=None
 if a.parent and os.name=='nt':
  kernel=ctypes.WinDLL('kernel32',use_last_error=True);kernel.OpenProcess.restype=ctypes.c_void_p
  parent=kernel.OpenProcess(0x100000,False,a.parent)
  if not parent:raise Cancelled('The game is no longer running')
  kernel.WaitForSingleObject.argtypes=[ctypes.c_void_p,ctypes.c_ulong];kernel.CloseHandle.argtypes=[ctypes.c_void_p]
 def cancel():return Path(a.cancel).exists() or bool(parent and kernel.WaitForSingleObject(parent,0)==0)
 last=[0]
 def progress(e):
  now=time.monotonic()
  if now-last[0]<.15 and e['completed']!=e['total']:return
  last[0]=now
  phase=e['phase'];done=e['completed'];total=e['total']
  pct=e.get('percent',100 if phase=='ready' else (80 if phase=='extract' else 0)+(19 if phase=='extract' else 80)*done/max(1,total))
  emit('working',e.get('message','Preparing radio files' if phase=='extract' else 'Checking radio files' if phase=='verify' else 'Downloading radio files'),phase=phase,completed=done,total=total,percent=round(pct,1))
 try:
  final=Installer(a.root,loopback=a.loopback_test,cancel=cancel,progress=progress,bundle=descriptor_path.parent/'bundled').install(descriptor['manifest_url'],pin,expected_bank=bank,previous_pins=pins)
  if final.name!=bank:raise InstallError('Downloaded bank does not match this mod build')
  if not ready(a.root,bank,pin,all_sizes=descriptor.get('verify_all_sizes',False)):raise InstallError('Radio startup files did not verify')
  verified(a.root);return 0
 finally:
  if parent:kernel.CloseHandle(parent)

if __name__=='__main__':
 try:sys.exit(run())
 except Exception as e:
  # The caller gets a specific error, rather than a generic sidecar-unavailable.
  if '--status' in sys.argv:
   path=Path(sys.argv[sys.argv.index('--status')+1]);path.parent.mkdir(exist_ok=True,parents=True)
   atomic_json(path,dict(state='paused' if isinstance(e,Cancelled) else 'error',message=str(e),error_type=type(e).__name__))
  sys.exit(2 if isinstance(e,Cancelled) else 1)
