"""Recreate the reviewed archive from the stable ZIP and the small RC binary delta."""
from pathlib import Path
from zipfile import ZipFile
import hashlib, gzip, subprocess, tempfile, zlib
files = Path(__file__).resolve().parent
src = Path('stable.zip')
result = Path('OVERWATCH-1.12.1-rc.1-NO-0.35-Full.zip')

def verify(path, expected):
    with path.open('rb') as f:
        if hashlib.file_digest(f, 'sha256').hexdigest() != expected:
            raise ValueError('Checksum mismatch for '+str(path))

verify(src, '2bfcb7969a2c4d46823456fc6456fb5748bc4e7cd91a38091b025d0776bc385d')
with tempfile.TemporaryDirectory() as temp:
    dll = Path(temp) / 'Overwatch.dll'
    with ZipFile(src) as base:
        dll.write_bytes(base.read('BepInEx/plugins/OverwatchRadio/Overwatch.dll'))
    subprocess.run(['git','apply','--binary','-p2',str(files/'plugin.patch')],cwd=temp,check=True)
    verify(dll, '3b56d3c8af9e741247dddc846cf62ee19b0ed58785cb4e02bb0e3b893cb2007c')
    with src.open('rb') as old, result.open('wb') as out:
        out.write((files/'before.bin').read_bytes())
        compressor=zlib.compressobj(7,wbits=-15)
        out.write(compressor.compress(dll.read_bytes()))
        out.write(compressor.flush())
        out.write((files/'after.bin').read_bytes())
        # Unchanged compressed entries from the exact 1.12 Full installation.
        for start, end in ((38496486,55972027),(56026971,1791839933)):
            old.seek(start)
            while old.tell() < end:
                chunk=old.read(min(1048576,end-old.tell()))
                if not chunk: raise EOFError
                out.write(chunk)
        out.write(gzip.decompress((files/'tail.gz').read_bytes()))
verify(result, '422bfae5d842e947b66f8e94ed3b4b34406cbb9a2263b617259d015813081873')
print('Confirmed the reviewed RC 1 ZIP')
