"""Recover only a journaled OVERWATCH bank activation inside its owned data root."""
import json
import os
import re
from pathlib import Path


def recover(root, *, no_links, ready, atomic_json, error):
    journal = root / "activation.json"
    no_links(journal)
    if not journal.is_file():
        return
    try:
        entry = json.loads(journal.read_bytes())
        bank, previous, checksum = entry["bank_id"], entry["previous"], entry["manifest_sha256"]
        if not re.fullmatch(r"[a-z0-9][a-z0-9_.-]{1,63}", bank):
            raise ValueError("bank name")
        if not re.fullmatch("previous-" + re.escape(bank) + r"-[a-f0-9]{8}", previous):
            raise ValueError("retained bank name")
        if not re.fullmatch(r"[a-f0-9]{64}", checksum):
            raise ValueError("manifest checksum")
    except (KeyError, TypeError, ValueError) as failure:
        raise error("Invalid activation recovery journal") from failure
    final, retained = root / bank, root / previous
    for target in (final, retained):
        # A journal is untrusted input; it cannot name a location outside the data root.
        if target.parent != root:
            raise error("Activation recovery path is outside the data root")
        no_links(target)
    if not final.exists() and retained.is_dir():
        os.replace(retained, final)
    if final.is_dir():
        try:
            complete = ready(root, bank, checksum, all_sizes=True)
        except (OSError, ValueError, error):
            complete = False
        if complete:
            atomic_json(root / "active.json", json.loads((final / "bank.ready.json").read_bytes()))
        # Retain an incomplete bank for the normal verified repair path.
        journal.unlink()
    elif not retained.exists():
        raise error("Both journaled activation directories are missing")
