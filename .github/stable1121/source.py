"""Write the release source from Git objects, independent of checkout line endings."""
import hashlib, subprocess
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

repo = Path(__file__).resolve().parents[2]
commit = '539adeddd62c14b286a6d21db05ef103051aedf0'
prefix = 'OVERWATCH-1.12.1/'
archive = Path('OVERWATCH-1.12.1-Source.zip')
tree = subprocess.check_output(['git','ls-tree','-rz',commit], cwd=repo)
rows = [row.split(b'\t',1) for row in tree.split(b'\0') if row]
blobs = [info.split()[2] for info, name in rows]
entries = subprocess.run(['git','cat-file','--batch'], input=b'\n'.join(blobs)+b'\n',
                         cwd=repo, stdout=subprocess.PIPE, check=True).stdout
start = 0
hashes = {}
with ZipFile(archive, 'w') as z:
    for info, name in rows:
        oid, kind, size = entries[start:entries.index(b'\n',start)].split()
        assert info == b'100644 blob '+oid and kind == b'blob'
        start = entries.index(b'\n',start)+1
        data = entries[start:start+int(size)]
        start += int(size)+1
        member = ZipInfo(prefix+name.decode(), (2027,1,1,0,0,0))
        member.external_attr = 0o100644 << 16
        hashes[member.filename] = hashlib.sha256(data).digest()
        z.writestr(member, data, compress_type=ZIP_DEFLATED, compresslevel=7)
assert start == len(entries)
with ZipFile(archive) as z:
    assert len(rows) == len(set(n.casefold() for n in z.namelist())) == len(z.namelist())
    for name, digest in hashes.items():
        assert hashlib.sha256(z.read(name)).digest() == digest
print('Verified',len(rows),'source files against',commit)
