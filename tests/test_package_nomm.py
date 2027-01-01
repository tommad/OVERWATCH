"""Run with python3 tests/test_package_nomm.py."""

import hashlib
import json
from pathlib import Path
import sys
import tempfile
import unittest
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import package_nomm as nomm


class TestNomm(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.source = Path(directory.name) / "Full.zip"
        self.target = Path(directory.name) / "OVERWATCH-NOMM.zip"
        self.tag = "overwatch-v1.12.1"
        self.files = {name: name.encode() for name in nomm.REQUIRED}
        self.files["services/worker.py"] = b"test payload"
        self.files["RELEASE-STATUS.json"] = json.dumps({
            "channel": "stable", "version": "1.12.1", "tag": self.tag,
            "binary_sha256": hashlib.sha256(self.files["Overwatch.dll"]).hexdigest(),
            "voice_bank_sha256": hashlib.sha256(self.files[nomm.BANK]).hexdigest(),
        }).encode()

    def build(self, tag=None, digest=None):
        with ZipFile(self.source, "w") as z:
            z.writestr("START-HERE.txt", b"manual")
            for name, data in self.files.items():
                z.writestr(nomm.PREFIX + name, data)
        checksum = "sha256:" + hashlib.sha256(self.source.read_bytes()).hexdigest()
        nomm.package(self.source, self.target, tag or self.tag, digest or checksum)

    def test_layout_and_no_overwrite(self):
        self.build()
        with ZipFile(self.target) as z:
            self.assertEqual(set(z.namelist()), set(self.files))
            for name, data in self.files.items():
                self.assertEqual(z.read(name), nomm.GUIDE if name == "INSTALL-AND-REMOVE.txt" else data)
        with self.assertRaises(FileExistsError):
            self.build()

    def test_reject_bad_release(self):
        with self.assertRaises(ValueError):
            self.build(digest="sha256:" + "0" * 64)
        for tag in ["overwatch-v1.12.1-rc.2", "overwatch-v1.12.2", "v1.12.1"]:
            with self.subTest(tag=tag), self.assertRaises(ValueError):
                self.build(tag=tag)

    def test_reject_bad_paths(self):
        for name in ["../outside", "meta.json", "OverwatchRadio/Overwatch.dll",
                     "BepInEx/plugins/nested", "OVERWATCH.dll", "C:/test", "folder\\file"]:
            self.files[name] = b"bad"
            with self.subTest(name=name), self.assertRaises(ValueError):
                self.build()
            del self.files[name]

    def test_missing_bank(self):
        del self.files[nomm.BANK]
        with self.assertRaises(ValueError):
            self.build()

    def test_reject_mismatched_binary(self):
        self.files["Overwatch.dll"] = b"replaced"
        with self.assertRaises(ValueError):
            self.build()


if __name__ == "__main__":
    unittest.main()
