"""Package a published OVERWATCH Full ZIP for NOMM without extracting it to disk."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import stat
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED


PREFIX = "BepInEx/plugins/OverwatchRadio/"
BANK = "bank-overwatch-100-core/bank.manifest.json"
REQUIRED = {"Overwatch.dll", "OVERWATCH.Vorbis.dll", BANK, "RELEASE-STATUS.json",
            "LICENSE", "NOTICE.md", "report-endpoint.txt", "INSTALL-AND-REMOVE.txt"}
GUIDE = b"""OVERWATCH for Nuclear Option - NOMM installation

Use Nuclear Option Mod Manager to install, enable, update or remove OverwatchRadio.
Close the game before changing versions. Back up your OVERWATCH configuration.
Move any previous manual OverwatchRadio installation outside BepInEx first.

This archive starts at the plugin root. NOMM creates the OverwatchRadio folder.
For a manual installation, use the separate Full ZIP on the GitHub release page.

Open Settings > OVERWATCH to select a microphone and apply radio bindings.
Keep the bundled recording bank, support files and offline CPU recognition together.
Use the same build and recordings on every PC in a multiplayer session.
"""


def digest(stream):
    return hashlib.file_digest(stream, "sha256").hexdigest()


def package(source, target, tag, expected):
    match = re.fullmatch(r"overwatch-v([0-9]+[.][0-9]+[.][0-9]+)", tag)
    if not match:
        raise ValueError("Expected a stable overwatch-vX.Y.Z tag")
    with source.open("rb") as stream:
        if "sha256:" + digest(stream) != expected:
            raise ValueError("Full ZIP digest does not match GitHub")
    with ZipFile(source) as full:
        members = {}
        seen = set()
        for item in full.infolist():
            if item.filename == "START-HERE.txt":
                continue
            if not item.filename.startswith(PREFIX):
                raise ValueError("Unexpected file outside the plugin folder")
            name = item.filename[len(PREFIX):]
            parts = name.split("/")
            if (any(p in ("", ".", "..") or p.endswith((" ", ".")) for p in parts)
                    or "\\" in name or ":" in name or name.casefold() in seen
                    or parts[0].casefold() in {"meta.json", "overwatchradio", "bepinex"}
                    or stat.S_ISLNK(item.external_attr >> 16)):
                raise ValueError(f"Invalid or duplicate plugin path {name!r}")
            seen.add(name.casefold())
            members[name] = item
        missing = REQUIRED.difference(members)
        if missing:
            raise ValueError(f"Required files missing {sorted(missing)}")
        status = json.loads(full.read(members["RELEASE-STATUS.json"]))
        if (status["channel"] != "stable" or status["tag"] != tag
                or status["version"] != match.group(1)):
            raise ValueError("Package version or channel does not match release")
        hashes = {}
        with ZipFile(target, "x", allowZip64=False) as out:
            for name, item in members.items():
                data = GUIDE if name == "INSTALL-AND-REMOVE.txt" else full.read(item)
                hashes[name] = hashlib.sha256(data).hexdigest()
                info = ZipInfo(name, item.date_time)
                info.create_system = 3
                info.external_attr = 0o100644 << 16
                out.writestr(info, data, compress_type=ZIP_DEFLATED, compresslevel=6)
    if hashes["Overwatch.dll"] != status["binary_sha256"] or hashes[BANK] != status["voice_bank_sha256"]:
        raise ValueError("Plugin or bank manifest digest mismatch")
    if target.stat().st_size >= 2**31:
        raise ValueError("NOMM package must fit in a signed 32-bit byte array")
    with ZipFile(target) as result:
        if result.namelist() != list(hashes):
            raise ValueError("Unexpected file list in NOMM archive")
        for name, expected_hash in hashes.items():
            with result.open(name) as member:
                if digest(member) != expected_hash:
                    raise ValueError(f"Content mismatch for {name}")
    print(f"Verified {len(hashes)} files for {tag}")
    with target.open("rb") as stream:
        print(f"sha256:{digest(stream)}  {target.name}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("tag")
    parser.add_argument("digest", help="Full release asset digest from GitHub, including sha256 prefix")
    parser.add_argument("--output", type=Path, default=Path("OVERWATCH-NOMM.zip"))
    args = parser.parse_args()
    package(args.source, args.output, args.tag, args.digest)
