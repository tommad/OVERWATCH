"""Recreate the reviewed archive from the RC 1 ZIP and the small RC binary delta."""
from pathlib import Path
from zipfile import ZipFile
import hashlib, gzip, subprocess, tempfile, zlib
files = Path(__file__).resolve().parent
src = Path('rc1.zip')
result = Path('OVERWATCH-1.12.1-rc.2-NO-0.35-Full.zip')

def verify(path, expected):
    with path.open('rb') as f:
        if hashlib.file_digest(f, 'sha256').hexdigest() != expected:
            raise ValueError('Checksum mismatch for '+str(path))

verify(src, '422bfae5d842e947b66f8e94ed3b4b34406cbb9a2263b617259d015813081873')
with tempfile.TemporaryDirectory() as temp:
    dll = Path(temp) / 'Overwatch.dll'
    with ZipFile(src) as base:
        dll.write_bytes(base.read('BepInEx/plugins/OverwatchRadio/Overwatch.dll'))
    subprocess.run(['git','apply','--binary','-p2',str(files/'plugin.patch')],cwd=temp,check=True)
    verify(dll, 'c50f5c231a6ca384b92161e9ca4accbb77277a410f8b4f3eab3ce99ce3f1d44f')
    with src.open('rb') as old, result.open('wb') as out:
        out.write((files/'before.bin').read_bytes())
        compressor=zlib.compressobj(7,wbits=-15)
        out.write(compressor.compress(dll.read_bytes()))
        out.write(compressor.flush())
        # Unchanged compressed entries from the exact 1.12.1 RC 1 Full installation.
        for start, end in ((0, 37770), (38527658, 38544572), (38546667, 38547133), (38548714, 1791837217)):
            old.seek(start)
            while old.tell() < end:
                chunk=old.read(min(1048576,end-old.tell()))
                if not chunk: raise EOFError
                out.write(chunk)
        out.write(gzip.decompress((files/'tail.gz').read_bytes()))
verify(result, '454f92cca2aa571755cfeb1f4e97dec78a5e79661d627760761ec5e404d69272')
print('Confirmed the reviewed RC 2 ZIP')
