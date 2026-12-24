"""Recording families/slots survive prose replacement; removed text stays removed."""
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
baseline = json.loads((Path(__file__).with_name('fallback-contracts.json')).read_text(encoding='utf-8'))
banks = json.loads((ROOT/'src/Speech/phrases.json').read_text(encoding='utf-8-sig'))
for family, expected in baseline['families'].items():
    variants = banks[family]
    assert len(variants) >= baseline['minimum_variants'][family], (family, 'Fallback variation lost')
    assert isinstance(variants, list) and variants and all(isinstance(s, str) and s.strip() for s in variants), family
    found = sorted(set(re.findall(r'\{([^{}]+)\}', ' '.join(variants))))
    assert found == expected, (family, found, expected)
forbidden = set(baseline['replaced_template_sha256s'])
assert not any(hashlib.sha256(line.encode()).hexdigest() in forbidden for variants in banks.values() for line in variants)
print('Fallback contracts passed:', len(baseline['families']), 'recording families; replaced upstream wording absent.')
