"""Recreate the reviewed archive from the RC 2 ZIP and the small RC binary delta."""
from pathlib import Path
from zipfile import ZipFile
import hashlib, gzip, subprocess, tempfile, zlib
files = Path(__file__).resolve().parent
src = Path('rc2.zip')
result = Path('OVERWATCH-1.12.1-NO-0.35-Full.zip')

def verify(path, expected):
    with path.open('rb') as f:
        if hashlib.file_digest(f, 'sha256').hexdigest() != expected:
            raise ValueError('Checksum mismatch for '+str(path))

verify(src, '454f92cca2aa571755cfeb1f4e97dec78a5e79661d627760761ec5e404d69272')
with tempfile.TemporaryDirectory() as temp:
    dll = Path(temp) / 'Overwatch.dll'
    with ZipFile(src) as base:
        dll.write_bytes(base.read('BepInEx/plugins/OverwatchRadio/Overwatch.dll'))
    subprocess.run(['git','apply','--binary','-p2',str(files/'plugin.patch')],cwd=temp,check=True)
    verify(dll, '7817075bb491bfa3c756adcad21b6f1d0219dca3e2a7d83000f37899d49e2358')
    with src.open('rb') as old, result.open('wb') as out:
        out.write((files/'before.bin').read_bytes())
        compressor=zlib.compressobj(7,wbits=-15)
        out.write(compressor.compress(dll.read_bytes()))
        out.write(compressor.flush())
        # Unchanged compressed entries from the exact 1.12.1 RC 2 Full installation.
        for start, end in ((38513741, 1791857394),):
            old.seek(start)
            while old.tell() < end:
                chunk=old.read(min(1048576,end-old.tell()))
                if not chunk: raise EOFError
                out.write(chunk)
        out.write(gzip.decompress((files/'tail.gz').read_bytes()))
verify(result, 'f08e85ba87633374ce595d34cf42e518288baa9927af025e8ae17a555ae713a5')
print('Confirmed the reviewed 1.12.1 ZIP')
