"""Ensure missing or stale release evidence cannot authorize a release."""
import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location('release_gate', Path(__file__).resolve().parents[1]/'tools/Check-Release.py')
gate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gate)


class ReleaseGateTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        (self.root/'src').mkdir()
        (self.root/'src/test.cs').write_text('source', encoding='utf-8')
        (self.root/'bin').mkdir()
        (self.root/'bin/Overwatch.dll').write_bytes(b'test fixture DLL')
        self.pin = gate.sha(self.root/'bin/Overwatch.dll')
        self.source = gate.inventory(self.root)

    def put(self, name, obj):
        path = self.root/'verification'/name
        path.parent.mkdir(exist_ok=True)
        path.write_text(json.dumps(obj), encoding='utf-8')

    def complete(self):
        self.put('results.json', {'binary_sha256': self.pin, 'game_tests_run': True, 'development_build': '1.12.0',
            'inputs_changed_during_run': False,
            'suites': [{'suite': name, 'passed': True} for name in sorted(gate.SUITES)],
            'input_files': [{'path': p, 'sha256': s} for p, s in self.source.items()]})
        self.put('provenance-release-upstream.json', {'total_files': 1, 'reference_sha256': 'reference',
            'files': [{'path': p, 'sha256': s} for p, s in self.source.items()]})
        self.put('provenance-resolution.json', {'review_complete': True, 'reference_sha256': 'reference',
            'unresolved': 0, 'source_files': self.source})
        self.put('host-authority-acceptance.json', {'binary_sha256': self.pin, 'policy': 'host_verified',
            'cases': {c: True for c in ('forged_clearance_rejected', 'fabricated_report_rejected',
                'caption_component_mismatch_rejected', 'cross_player_and_session_replay_rejected',
                'valid_host_generated_reply_delivered', 'revoked_and_expired_permit_rejected')}})
        self.put('live-acceptance.json', {'binary_sha256': self.pin, 'cases': {c: True for c in gate.LIVE_CASES}})
        self.put('content-audit.json', {'verified': True, 'archive_sha256': 'bank-fixture'})
        self.put('asset-provenance.json', {'review_complete': True, 'unresolved': 0,
            'content_archive_sha256': 'bank-fixture'})

    def test_release_summary_uses_tested_build(self):
        self.complete()
        self.assertEqual(gate.evaluate(self.root)['version'], '1.12.0')
        self.put('live-acceptance.json', {'binary_sha256': 'old', 'cases': {'two_team_radio': True}})
        self.assertFalse(gate.evaluate(self.root)['live_gameplay_tested'])

    def test_empty_provenance_cannot_pass(self):
        self.complete()
        self.put('provenance-release-upstream.json', {'total_files': 1, 'files': []})
        self.put('provenance-resolution.json', {'review_complete': True, 'unresolved': 0, 'source_files': {}})
        self.assertFalse(gate.evaluate(self.root)['release_ready'])

    def test_non_boolean_pass_cannot_authorize_release(self):
        self.complete()
        receipt=gate.read_json(self.root/'verification/results.json')
        receipt['suites'][0]['passed']='false'
        self.put('results.json',receipt)
        self.assertFalse(gate.evaluate(self.root)['release_ready'])

    def test_absent_evidence_blocks(self):
        self.assertFalse(gate.evaluate(self.root)['release_ready'])

    def test_complete_fixture_passes(self):
        self.complete()
        self.assertTrue(gate.evaluate(self.root)['release_ready'])

    def test_omitted_regression_cannot_pass(self):
        for suite in ('radio-bindings', 'tower-clearances', 'nvidia-addon', 'controller-authority'):
            self.complete()
            receipt=gate.read_json(self.root/'verification/results.json')
            receipt['suites']=[s for s in receipt['suites'] if s['suite']!=suite]
            self.put('results.json',receipt)
            self.assertFalse(gate.evaluate(self.root)['release_ready'],suite)

    def test_source_edit_invalidates_receipt(self):
        self.complete()
        (self.root/'src/test.cs').write_text('changed', encoding='utf-8')
        self.assertFalse(gate.evaluate(self.root)['release_ready'])

    def test_added_source_invalidates_receipt(self):
        self.complete()
        (self.root/'src/untested.cs').write_text('new', encoding='utf-8')
        self.assertFalse(gate.evaluate(self.root)['release_ready'])

    def test_binary_replacement_invalidates_receipt(self):
        self.complete()
        (self.root/'bin/Overwatch.dll').write_bytes(b'other binary')
        self.assertFalse(gate.evaluate(self.root)['release_ready'])

    def test_trusted_client_policy_cannot_clear_host_requirement(self):
        self.complete()
        self.put('host-authority-acceptance.json', {'binary_sha256': self.pin, 'policy': 'trusted_clients'})
        self.assertFalse(gate.evaluate(self.root)['release_ready'])

    def test_partial_live_checklist_blocks(self):
        self.complete()
        self.put('live-acceptance.json', {'binary_sha256': self.pin,
            'cases': {'clean_install': True}})
        self.assertFalse(gate.evaluate(self.root)['release_ready'])


if __name__ == '__main__':
    unittest.main()
