"""Data-bank installer for the isolated .155 first-run candidate.

Used by the isolated in-game first-run setup. Uses stdlib only; never executes
downloaded files. The caller supplies a manifest digest pinned in its trusted
release package. Loopback transport is an explicit test-only API option.
"""
from pathlib import Path,PurePosixPath
import hashlib,json,os,re,shutil,stat,urllib.request,urllib.parse,zipfile,io,bisect,time,base64,uuid,gzip

class InstallError(Exception):pass
class Cancelled(InstallError):pass
BLOCK=256*1024
ROOTS={'RecordedRadio','CasComponents','Brain','sidecar','ThirdPartyNotices'}
ROOT_FILES={'cast-assignments.jsonl','overwatch-release.json'}

def filesystem_root(path):
 p=Path(path).absolute();s=str(p)
 # Installer workspace paths can be longer than final service paths. Use the
 # Windows extended form without requiring a machine-wide registry change.
 if os.name=='nt' and not s.startswith('\\\\?\\'):
  s='\\\\?\\UNC\\'+s[2:] if s.startswith('\\\\') else '\\\\?\\'+s
  p=Path(s)
 return p

def digest(path,cancel=None):
 with Path(path).open('rb') as f:
  h=hashlib.sha256()
  while True:
   if cancel is not None and cancel():raise Cancelled('Installation paused; verified files are retained')
   b=f.read(BLOCK)
   if not b:return h.hexdigest()
   h.update(b)

def valid_hash(x):return isinstance(x,str) and re.fullmatch('[a-f0-9]{64}',x) is not None
def url_ok(url,loopback):
 p=urllib.parse.urlsplit(url)
 if p.username or p.password:raise InstallError('Credentials are not permitted in a data URL')
 if p.scheme=='https' and p.hostname:return
 if loopback and p.scheme=='http' and p.hostname in ('127.0.0.1','localhost','::1'):return
 raise InstallError('Data downloads require HTTPS')

class Redirect(urllib.request.HTTPRedirectHandler):
 def __init__(self,loopback):self.loopback=loopback
 def redirect_request(self,req,fp,code,msg,headers,newurl):
  url_ok(newurl,self.loopback)
  return super().redirect_request(req,fp,code,msg,headers,newurl)

def relative(name):
 if not isinstance(name,str) or not name or '\\' in name or ':' in name or '\0' in name:raise InstallError('Unsafe payload path')
 p=PurePosixPath(name)
 if p.is_absolute() or any(x in ('','..','.') for x in name.split('/')):raise InstallError('Unsafe payload path')
 if p.parts[0] not in ROOTS and name not in ROOT_FILES:raise InstallError('Payload is outside the radio data bank')
 if any(x.endswith((' ','.')) or x.split('.')[0].upper() in ({'CON','PRN','AUX','NUL'}|{f'COM{i}' for i in range(1,10)}|{f'LPT{i}' for i in range(1,10)}) for x in p.parts):raise InstallError('Unsafe Windows filename')
 return p

def no_links(path):
 p=Path(path)
 for item in [p,*p.parents]:
  if item.exists() or item.is_symlink():
   s=item.lstat()
   if stat.S_ISLNK(s.st_mode) or getattr(s,'st_file_attributes',0)&0x400:raise InstallError('Data path contains a link or junction')

def unique_pairs(pairs):
 d={}
 for k,v in pairs:
  if k in d:raise InstallError('Duplicate manifest key')
  d[k]=v
 return d

def decode_manifest(data):
 if data.startswith(b'\x1f\x8b'):
  with gzip.GzipFile(fileobj=io.BytesIO(data)) as f:data=f.read(32*1024**2+1)
 if len(data)>32*1024**2:raise InstallError('Expanded manifest too large')
 return json.loads(data,object_pairs_hook=unique_pairs)

def validate(m):
 if m.get('schema') not in (1,2) or not re.fullmatch('[a-z0-9][a-z0-9_.-]{1,63}',m.get('bank_id','')):raise InstallError('Unsupported bank manifest')
 if not isinstance(m.get('files'),list) or not 1<=len(m['files'])<=262144:raise InstallError('Invalid file list')
 seen=set()
 for f in m['files']:
  relative(f.get('path'));key=f['path'].casefold()
  if key in seen:raise InstallError('Duplicate payload path')
  seen.add(key)
  if type(f.get('bytes')) is not int or not 0<=f['bytes']<=8*1024**3 or not valid_hash(f.get('sha256')):raise InstallError('Invalid file identity')
 if m['schema']==2:
  if not isinstance(m.get('packages'),list) or not 1<=len(m['packages'])<=1024:raise InstallError('Invalid component list')
  ids=set()
  for p in m['packages']:
   name=p.get('id','')
   if not re.fullmatch('[a-z0-9][a-z0-9_-]{1,39}',name) or name in ids:raise InstallError('Invalid component identity')
   ids.add(name)
   if not re.fullmatch('[a-z0-9][a-z0-9_.-]{1,63}',p.get('bank_id','')) or not valid_hash(p.get('manifest_sha256')) or not isinstance(p.get('manifest_url'),str):raise InstallError('Invalid component manifest')
   if type(p.get('download_bytes')) is not int or not 0<p['download_bytes']<=64*1024**3:raise InstallError('Invalid component size')
  if any(f.get('package') not in ids for f in m['files']) or ids!={f.get('package') for f in m['files']}:raise InstallError('Invalid component membership')
 else:
  if not isinstance(m.get('parts'),list) or not 1<=len(m['parts'])<=1024:raise InstallError('Invalid part list')
  for p in m['parts']:
   if type(p.get('bytes')) is not int or not 1<=p['bytes']<=2*1024**3 or not valid_hash(p.get('sha256')) or not isinstance(p.get('url'),str):raise InstallError('Invalid part identity')
   start=p.get('source_offset',0);total=p.get('source_bytes',p['bytes'])
   if type(start) is not int or type(total) is not int or start<0 or total>2*1024**3 or start+p['bytes']>total:raise InstallError('Invalid source range')
  if not valid_hash(m.get('archive_sha256')):raise InstallError('Archive digest missing')
  if 'suffix_b64' in m:
   try:suffix=base64.b64decode(m['suffix_b64'],validate=True)
   except Exception:raise InstallError('Invalid archive suffix')
   if len(suffix)>8*1024**2:raise InstallError('Archive suffix too large')

def atomic_json(path,value):
 temp=path.with_name(path.name+'.pending')
 with temp.open('w',encoding='utf-8') as f:json.dump(value,f);f.flush();os.fsync(f.fileno())
 deadline=time.monotonic()+2
 while True:
  try:os.replace(temp,path);break
  except PermissionError:
   # Windows readers/antivirus can briefly hold a destination without delete
   # sharing. Keep the previous complete JSON and retry the atomic replacement.
   if time.monotonic()>=deadline:raise
   time.sleep(.025)

class Installer:
 def __init__(self,root,*,loopback=False,progress=None,cancel=None,free_space=None,bundle=None):
  self.root=filesystem_root(root);no_links(self.root)
  if self.root.exists() and any(self.root.iterdir()) and not (self.root/'.overwatch-data-root').is_file():raise InstallError('Refusing an unrelated existing directory')
  self.root.mkdir(parents=True,exist_ok=True)
  (self.root/'.overwatch-data-root').touch(exist_ok=True)
  self.loopback=loopback;self.progress=progress or (lambda x:None);self.cancel=cancel or (lambda:False)
  self.free_space=free_space or (lambda p:shutil.disk_usage(p).free)
  self.bundle=Path(bundle).absolute() if bundle else None
  self.http=urllib.request.build_opener(urllib.request.ProxyHandler({}),Redirect(loopback))
 def check(self):
  if self.cancel():raise Cancelled('Installation paused; verified downloads are retained')
 def emit(self,phase,done,total):self.progress(dict(phase=phase,completed=done,total=total))
 def bundled_asset(self,url):
  if not url.startswith('bundle:'):return None
  name=url[len('bundle:'):]
  if self.bundle is None or not re.fullmatch(r'[A-Za-z0-9][A-Za-z0-9_.-]{0,127}',name):
   raise InstallError('Invalid bundled setup asset')
  asset=self.bundle/name
  no_links(asset)
  if not asset.is_file():raise InstallError('Bundled setup asset is missing: '+name)
  return asset
 def manifest(self,url,expected):
  if not valid_hash(expected):raise InstallError('Trusted manifest digest required')
  asset=self.bundled_asset(url)
  if asset is not None:
   with asset.open('rb') as r:data=r.read(32*1024**2+1)
  else:
   url_ok(url,self.loopback)
   with self.http.open(url,timeout=30) as r:data=r.read(32*1024**2+1)
  if len(data)>32*1024**2 or hashlib.sha256(data).hexdigest()!=expected:raise InstallError('Manifest failed verification')
  m=decode_manifest(data);validate(m);self.manifest_bytes=data;return m
 def part(self,p,index,cache):
  asset=self.bundled_asset(p['url'])
  if asset is not None:
   if p.get('source_offset',0) or p.get('source_bytes',p['bytes'])!=p['bytes']:
    raise InstallError('Bundled archives must contain exactly one complete part')
   if asset.stat().st_size!=p['bytes'] or digest(asset,self.cancel)!=p['sha256']:
    raise InstallError('Bundled archive failed verification')
   return asset
  url_ok(p['url'],self.loopback)
  path=cache/(p['sha256']+'.part');no_links(path)
  if path.is_file() and path.stat().st_size==p['bytes'] and digest(path,self.cancel)==p['sha256']:return path
  for attempt in range(3):
   self.check();offset=path.stat().st_size if path.exists() else 0
   if offset>=p['bytes']:path.unlink();offset=0
   start=p.get('source_offset',0);source_total=p.get('source_bytes',p['bytes']);subset=start!=0 or source_total!=p['bytes'];end=start+p['bytes']-1
   range_value=f'bytes={start+offset}-{end}' if subset else f'bytes={offset}-'
   req=urllib.request.Request(p['url'],headers={'Range':range_value} if offset or subset else {})
   try:
    with self.http.open(req,timeout=30) as response:
     status=response.status
     if status==206:
      cr=response.headers.get('Content-Range','')
      if cr!=f'bytes {start+offset}-{end}/{source_total}':raise InstallError('Invalid resume response')
     elif status==200:
      if subset:raise InstallError('Download server ignored the required byte range')
      offset=0
     else:raise InstallError('Unexpected download response')
     with path.open('ab' if offset else 'wb') as out:
      while True:
       self.check();b=response.read(min(BLOCK,p['bytes']-offset+1))
       if not b:break
       offset+=len(b)
       if offset>p['bytes']:raise InstallError('Download exceeds expected size')
       out.write(b);self.emit('download',getattr(self,'downloaded',0)+offset,getattr(self,'download_total',p['bytes']))
    if offset!=p['bytes']:raise InstallError('Incomplete download')
    if digest(path)!=p['sha256']:path.unlink();raise InstallError('Part checksum mismatch')
    return path
   except Cancelled:raise
   except Exception:
    if attempt==2:raise
  raise InstallError('Unreachable download state')
 def install(self,url,expected,*,expected_bank=None,previous_pins=()):
  lease=self.root/'.install.lock';no_links(lease);lock=lease.open('a+b')
  try:
   try:
    if os.name=='nt':
     import msvcrt
     # Windows can lock beyond EOF. Never append a byte on every retry.
     lock.seek(0);msvcrt.locking(lock.fileno(),msvcrt.LK_NBLCK,1)
    else:
     import fcntl
     fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
   except OSError:raise InstallError('Another OVERWATCH setup is using this data folder')
   from activation_recovery import recover
   recover(self.root,no_links=no_links,ready=ready,atomic_json=atomic_json,error=InstallError)
   m=self.manifest(url,expected)
   if expected_bank is not None and m['bank_id']!=expected_bank:
    raise InstallError('Downloaded bank does not match this mod build')
   if m['schema']==2:return self.install_grouped(m,expected,previous_pins)
   cache=self.root/'downloads';cache.mkdir(exist_ok=True);no_links(cache)
   total=sum(p['bytes'] for p in m['parts']);expanded=sum(f['bytes'] for f in m['files'])
   # A retry must not demand a second copy of verified downloaded/staged bytes.
   credit=0
   for p in m['parts']:
    hit=cache/(p['sha256']+'.part');no_links(hit)
    if hit.is_file() and hit.stat().st_size==p['bytes'] and digest(hit)==p['sha256']:credit+=p['bytes']
   prior=self.root/(m['bank_id']+'.staging');no_links(prior)
   staged=0
   if prior.is_dir():
    for f in m['files']:
     self.check();hit=prior.joinpath(*relative(f['path']).parts);no_links(hit)
     if hit.is_file() and hit.stat().st_size==f['bytes'] and digest(hit)==f['sha256']:staged+=f['bytes']
   need=(total-credit)+(expanded-staged)+64*1024**2
   if self.free_space(self.root)<need:raise InstallError('Not enough download/staging space; current bank is unchanged')
   self.downloaded=0;self.download_total=total;parts=[]
   for i,p in enumerate(m['parts']):
    parts.append(self.part(p,i,cache));self.downloaded+=p['bytes'];self.emit('download',self.downloaded,total)
   if 'suffix_b64' in m:
    tail=self.root/'archive-tail.bin';no_links(tail);tail.write_bytes(base64.b64decode(m['suffix_b64'],validate=True));parts.append(tail)
   h=hashlib.sha256()
   for p in parts:
    with p.open('rb') as f:
     while True:
      self.check();b=f.read(BLOCK)
      if not b:break
      h.update(b)
   if h.hexdigest()!=m['archive_sha256']:raise InstallError('Combined archive failed verification')
   stage=self.root/(m['bank_id']+'.staging');no_links(stage);stage.mkdir(exist_ok=True)
   expected_files={f['path']:f for f in m['files']}
   with MultipartStream(parts) as combined,zipfile.ZipFile(combined) as z:
    seen=set()
    for e in z.infolist():
     self.check();name=e.filename
     if e.is_dir():continue
     relative(name)
     if name not in expected_files or name in seen or stat.S_ISLNK(e.external_attr>>16):raise InstallError('Unexpected archive entry')
     seen.add(name);info=expected_files[name]
     if e.file_size!=info['bytes']:raise InstallError('Unexpected expanded size')
     target=stage.joinpath(*relative(name).parts);no_links(target);target.parent.mkdir(parents=True,exist_ok=True)
     if target.is_file() and target.stat().st_size==info['bytes'] and digest(target)==info['sha256']:continue
     temp=target.with_name(target.name+'.pending');no_links(temp);fh=hashlib.sha256();written=0
     with z.open(e) as source,temp.open('wb') as out:
      while True:
       self.check();b=source.read(BLOCK)
       if not b:break
       written+=len(b)
       if written>info['bytes']:raise InstallError('Expanded file exceeds manifest')
       fh.update(b);out.write(b)
     if written!=info['bytes'] or fh.hexdigest()!=info['sha256']:raise InstallError('Payload file failed verification')
     os.replace(temp,target);self.emit('extract',len(seen),len(expected_files))
    if seen!=set(expected_files):raise InstallError('Archive omits required files')
   self.check();final=self.root/m['bank_id'];no_links(final)
   marker=dict(bank_id=m['bank_id'],manifest_sha256=expected,files=len(expected_files))
   (stage/'bank.manifest.json').write_bytes(self.manifest_bytes)
   atomic_json(stage/'bank.ready.json',marker)
   if final.exists():
    try:previous_marker=json.loads((final/'bank.ready.json').read_text())
    except (OSError,ValueError):previous_marker=None
    if previous_marker is not None and previous_marker!=marker:raise InstallError('Different bank already occupies this version')
    # The trusted manifest and fully verified stage authorize repair of this
    # exact version. Never delete the old bank during activation.
    previous=self.root/('previous-'+m['bank_id']+'-'+uuid.uuid4().hex[:8]);no_links(previous)
    atomic_json(self.root/'activation.json',dict(bank_id=m['bank_id'],manifest_sha256=expected,previous=previous.name))
    os.replace(final,previous)
    try:os.replace(stage,final)
    except Exception:
     if not final.exists():os.replace(previous,final)
     raise
   else:os.replace(stage,final)
   self.check();atomic_json(self.root/'active.json',marker)
   (self.root/'activation.json').unlink(missing_ok=True)
   for p in parts:
    if p.parent==cache or p==self.root/'archive-tail.bin':p.unlink(missing_ok=True)
   self.emit('ready',1,1);return final
  finally:
   lock.close() # OS locking releases automatically, including after a crash.

 def install_grouped(self,m,expected,previous_pins=()):
  """Small independently verified components; retain the old bank until commit."""
  root_manifest=self.manifest_bytes
  stage=self.root/(m['bank_id']+'.staging');final=self.root/m['bank_id']
  no_links(stage);no_links(final)
  marker=dict(bank_id=m['bank_id'],manifest_sha256=expected,files=len(m['files']))
  if final.exists():
   saved=final/'bank.manifest.json';no_links(saved);no_links(final/'bank.ready.json')
   try:same=json.loads((final/'bank.ready.json').read_bytes())==marker
   except (OSError,ValueError):same=False
   if not same:
    # Only repair a damaged marker if the stored manifest proves ownership.
    # Earlier NVIDIA delivery manifests must describe exactly the same payload.
    identity=digest(saved,self.cancel) if saved.is_file() else None
    if identity!=expected:
     if not identity or identity not in previous_pins:raise InstallError('Different bank already occupies this version')
     previous=decode_manifest(saved.read_bytes());validate(previous)
     def files(bank):return {(f['path'],f['bytes'],f['sha256']) for f in bank['files']}
     if previous['bank_id']!=m['bank_id'] or files(previous)!=files(m):
      raise InstallError('Previous NVIDIA files do not match this release')
  groups={p['id']:[] for p in m['packages']}
  for f in m['files']:groups[f['package']].append(f)
  have=set();oldgood={};childgood={};old=None
  active=self.root/'active.json';no_links(active)
  if active.is_file():
   try:
    old_id=json.loads(active.read_bytes()).get('bank_id','')
    if re.fullmatch('[a-z0-9][a-z0-9_.-]{1,63}',old_id):old=self.root/old_id;no_links(old)
   except (ValueError,KeyError):pass
  if final.is_dir():old=final
  def matches(path,f):
   no_links(path)
   return path.is_file() and path.stat().st_size==f['bytes'] and digest(path,self.cancel)==f['sha256']
  for i,f in enumerate(m['files']):
   self.check();name=f['path'];target=stage.joinpath(*relative(name).parts)
   if stage.is_dir() and matches(target,f):have.add(name)
   elif old is not None and old.is_dir():
    source=old.joinpath(*relative(name).parts)
    if matches(source,f):oldgood[name]=source
   if i%1000==0 or m['bank_id']=='overwatch-nvidia-stt-1':
    self.progress(dict(phase='plan',completed=i+1,total=len(m['files']),percent=5*(i+1)/len(m['files']),message='Checking reusable files'))
  # A clean repair should neither duplicate the active bank nor need free space.
  if final.is_dir() and len(oldgood)==len(m['files']) and ready(self.root,m['bank_id'],expected,all_sizes=True):
   self.check();atomic_json(active,marker);self.emit('ready',1,1);return final
  # Credits include valid files left in an interrupted inactive component,
  # even if it had not reached its own ready marker before the interruption.
  for package in m['packages']:
   base=self.root/'_packages'/package['id'];no_links(base)
   if not (base/'.overwatch-data-root').is_file():continue
   candidates=[base/package['bank_id'],base/(package['bank_id']+'.staging')]
   for f in groups[package['id']]:
    self.check();name=f['path']
    if name in have or name in oldgood:continue
    for candidate in candidates:
     p=candidate.joinpath(*relative(name).parts)
     if candidate.is_dir() and matches(p,f):childgood[name]=p;break
  hardlinks=False
  if oldgood:
   a=self.root/('.link-test-'+uuid.uuid4().hex);b=a.with_suffix('.link')
   try:a.write_bytes(b'test');os.link(a,b);hardlinks=True
   except OSError:pass
   finally:a.unlink(missing_ok=True);b.unlink(missing_ok=True)
  known=have|set(oldgood)|set(childgood)
  pending=[p for p in m['packages'] if any(f['path'] not in known for f in groups[p['id']])]
  scratch=max([p['download_bytes']+sum(f['bytes'] for f in groups[p['id']] if f['path'] in known) for p in pending]+[0])
  expanded=sum(f['bytes'] for f in m['files'] if f['path'] not in have and f['path'] not in childgood and not (hardlinks and f['path'] in oldgood))
  need=expanded+scratch+64*1024**2;free=self.free_space(self.root)
  if free<need:raise InstallError(f'Not enough space on {self.root.anchor}: {need/1e9:.1f} GB needed, {free/1e9:.1f} GB free. Choose a data folder on another drive. Current radio files are unchanged.')
  stage.mkdir(exist_ok=True)
  for name,source in childgood.items():
   self.check();target=stage.joinpath(*relative(name).parts);no_links(target);target.parent.mkdir(exist_ok=True,parents=True);os.replace(source,target);have.add(name)
  for f in m['files']:
   self.check();name=f['path']
   if name not in oldgood:continue
   target=stage.joinpath(*relative(name).parts);no_links(target);target.parent.mkdir(exist_ok=True,parents=True)
   if target.exists():target.unlink()
   if hardlinks:os.link(oldgood[name],target)
   else:
    temp=target.with_name(target.name+'.pending');shutil.copyfile(oldgood[name],temp);os.replace(temp,target)
   have.add(name)
  work=self.root/'_packages';no_links(work);work.mkdir(exist_ok=True)
  total_download=sum(p['download_bytes'] for p in m['packages']);done_download=0;last=[5.0]
  def report(phase,done,total,percent,message):
   last[0]=max(last[0],min(99.9,percent));self.progress(dict(phase=phase,completed=done,total=total,percent=last[0],message=message))
  for package in m['packages']:
   self.check();wanted=groups[package['id']]
   if all(f['path'] in have for f in wanted):
    completed_work=work/package['id'];no_links(completed_work)
    if (completed_work/'.overwatch-data-root').is_file():shutil.rmtree(completed_work)
    done_download+=package['download_bytes'];report('extract',len(have),len(m['files']),70*done_download/total_download+29*len(have)/len(m['files']),'Reusing verified radio files');continue
   package_root=work/package['id'];no_links(package_root)
   def progress(e):
    if e['phase']=='download':report('download',done_download+e['completed'],total_download,70*(done_download+e['completed'])/total_download+29*len(have)/len(m['files']),'Downloading radio files')
    elif e['phase']=='extract':report('extract',e['completed'],e['total'],70*(done_download+package['download_bytes'])/total_download+29*(len(have)+e['completed']*sum(f['path'] not in have for f in wanted)/max(1,len(wanted)))/len(m['files']),'Preparing radio files')
   child=Installer(package_root,loopback=self.loopback,progress=progress,cancel=self.cancel,free_space=self.free_space,bundle=self.bundle)
   cm=child.manifest(package['manifest_url'],package['manifest_sha256'])
   def identities(files):return {(f['path'],f['bytes'],f['sha256']) for f in files}
   if cm['schema']!=1 or cm['bank_id']!=package['bank_id'] or not identities(wanted)<=identities(cm['files']) or sum(p['bytes'] for p in cm['parts'])!=package['download_bytes']:raise InstallError('Component does not match the trusted bank manifest')
   source=package_root/cm['bank_id'];no_links(source)
   # A prior interrupted merge may already have moved some child files into
   # parent staging. Verify that union before deciding a network retry is needed.
   prior_good=(source/'bank.manifest.json').is_file() and digest(source/'bank.manifest.json')==package['manifest_sha256']
   if prior_good:
    prior_good=all(f['path'] in have or matches(source.joinpath(*relative(f['path']).parts),f) for f in wanted)
   if not prior_good:source=child.install(package['manifest_url'],package['manifest_sha256'])
   for f in wanted:
    self.check();name=f['path']
    if name in have:continue
    src=source.joinpath(*relative(name).parts);target=stage.joinpath(*relative(name).parts);no_links(target);target.parent.mkdir(exist_ok=True,parents=True)
    os.replace(src,target);have.add(name)
   done_download+=package['download_bytes']
   report('extract',len(have),len(m['files']),70*done_download/total_download+29*len(have)/len(m['files']),'Radio component verified')
   # Exactly this owned, inactive component folder; never an old active bank.
   no_links(package_root);shutil.rmtree(package_root)
  for i,f in enumerate(m['files'],1):
   self.check();p=stage.joinpath(*relative(f['path']).parts)
   if not p.is_file() or p.stat().st_size!=f['bytes']:raise InstallError('Prepared radio bank is incomplete')
   if i%500==0:report('verify',i,len(m['files']),99+.9*i/len(m['files']),'Final radio-file check')
  expected_paths={f['path'] for f in m['files']};allowed=expected_paths|{'bank.manifest.json','bank.ready.json'}
  for p in stage.rglob('*'):
   if p.is_file() and p.relative_to(stage).as_posix() not in allowed:
    rel=p.relative_to(stage).as_posix()
    # An interrupted atomic_json can leave this exact temporary marker.
    # Rebuild it from verified contents, never promote partial metadata.
    if rel=='bank.ready.json.pending' or (rel.endswith('.pending') and rel[:-8] in have):
     no_links(p);p.unlink()
    else:raise InstallError('Unexpected file in prepared bank: '+str(p))
  (stage/'bank.manifest.json').write_bytes(root_manifest);atomic_json(stage/'bank.ready.json',marker);self.check()
  previous=None
  if final.exists():
   previous=self.root/('previous-'+m['bank_id']+'-'+uuid.uuid4().hex[:8]);no_links(previous)
   atomic_json(self.root/'activation.json',dict(bank_id=m['bank_id'],manifest_sha256=expected,previous=previous.name))
   os.replace(final,previous)
  try:os.replace(stage,final)
  except Exception:
   if previous is not None and not final.exists():os.replace(previous,final)
   raise
  atomic_json(self.root/'active.json',marker)
  (self.root/'activation.json').unlink(missing_ok=True)
  self.emit('ready',1,1);return final


class MultipartStream(io.RawIOBase):
 """Seekable view over immutable verified chunks; no extra full archive copy."""
 def __init__(self,parts):
  self.parts=[Path(p) for p in parts];self.starts=[0];self.position=0
  for p in self.parts:self.starts.append(self.starts[-1]+p.stat().st_size)
 def readable(self):return True
 def seekable(self):return True
 def tell(self):return self.position
 def seek(self,offset,whence=0):
  n=offset if whence==0 else self.position+offset if whence==1 else self.starts[-1]+offset
  if n<0:raise ValueError('Negative archive seek')
  self.position=n;return n
 def read(self,size=-1):
  left=max(0,self.starts[-1]-self.position)
  if size>=0:left=min(left,size)
  blocks=[]
  while left:
   i=bisect.bisect_right(self.starts,self.position)-1
   n=min(left,self.starts[i+1]-self.position)
   with self.parts[i].open('rb') as f:f.seek(self.position-self.starts[i]);b=f.read(n)
   if len(b)!=n:raise InstallError('Verified archive chunk changed')
   blocks.append(b);self.position+=n;left-=n
  return b''.join(blocks)

def ready(root,bank_id,expected,*,all_sizes=False):
 root=filesystem_root(root);no_links(root);bank=root/bank_id;no_links(bank)
 path=bank/'bank.manifest.json';no_links(path)
 if not path.is_file() or digest(path)!=expected:return False
 m=decode_manifest(path.read_bytes());validate(m)
 if m['bank_id']!=bank_id:return False
 marker_path=bank/'bank.ready.json';no_links(marker_path)
 if not marker_path.is_file():return False
 try:marker=json.loads(marker_path.read_bytes())
 except ValueError:return False
 if marker!={'bank_id':bank_id,'manifest_sha256':expected,'files':len(m['files'])}:return False
 files={f['path']:f for f in m['files']}
 if all_sizes:
  for name,f in files.items():
   p=bank.joinpath(*relative(name).parts);no_links(p)
   if not p.is_file() or p.stat().st_size!=f['bytes']:return False
 required=m.get('startup_files',[])
 if not required:raise InstallError('Startup verification list is missing')
 for name in required:
  f=files[name];p=bank.joinpath(*relative(name).parts);no_links(p)
  if not p.is_file() or p.stat().st_size!=f['bytes'] or digest(p)!=f['sha256']:return False
 return True
