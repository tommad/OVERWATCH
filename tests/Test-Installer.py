import hashlib
import json
import os
import sys
import tempfile
import zipfile
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'setup'))
from bank_installer import Installer,ready
sha=lambda value:hashlib.sha256(value).hexdigest()
with tempfile.TemporaryDirectory(prefix='bank-regression-',dir=ROOT/'tests') as temporary:
    base=Path(temporary).resolve()
    assert base.is_relative_to(ROOT/'tests')
    bundle=base/'bundle';bundle.mkdir();root=base/'data'
    payload=b'approved';archive=bundle/'part.zip'
    with zipfile.ZipFile(archive,'w') as writer:writer.writestr('sidecar/server.py',payload)
    raw=archive.read_bytes()
    manifest=dict(schema=1,bank_id='bank-test',files=[dict(path='sidecar/server.py',bytes=len(payload),sha256=sha(payload))],
        parts=[dict(url='bundle:part.zip',bytes=len(raw),sha256=sha(raw))],archive_sha256=sha(raw),startup_files=['sidecar/server.py'])
    data=json.dumps(manifest).encode();pin=sha(data);(bundle/'manifest.json').write_bytes(data)
    install=Installer(root,bundle=bundle)
    root=install.root
    final=install.install('bundle:manifest.json',pin)
    assert ready(root,'bank-test',pin,all_sizes=True)
    (final/'sidecar/server.py').write_bytes(b'corrupt!')
    install.install('bundle:manifest.json',pin)
    assert (final/'sidecar/server.py').read_bytes()==payload
    assert list(root.glob('previous-bank-test-*'))
    retained=root/'previous-bank-test-deadbeef'
    assert final.parent==root and retained.parent==root
    os.replace(final,retained)
    (root/'activation.json').write_text(json.dumps(dict(bank_id='bank-test',manifest_sha256=pin,previous=retained.name)))
    Installer(root,bundle=bundle).install('bundle:manifest.json',pin)
    assert (final/'sidecar/server.py').read_bytes()==payload
    assert not (root/'activation.json').exists()
    # A journal cannot redirect recovery outside the installer-owned directory.
    (root/'activation.json').write_text(json.dumps(dict(bank_id='bank-test',manifest_sha256=pin,previous='../other')))
    rejected=False
    try:Installer(root,bundle=bundle).install('bundle:manifest.json',pin)
    except Exception as failure:rejected='journal' in str(failure)
    assert rejected
print('Installer: clean activation, damaged-bank repair, retained rollback copy, interrupted activation recovery, and path rejection passed.')
