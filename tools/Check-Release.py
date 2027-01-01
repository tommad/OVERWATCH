"""Fail closed unless release evidence is complete and matches current bytes."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SUITES = {'game-build', 'settings-and-support', 'team-voice-and-ordering', 'recording-pipeline', 'shared-missions',
          'event-inbox', 'recognition-worker', 'recognition-launcher', 'installer',
          'release-gates', 'replacement-policies', 'fallback-contracts', 'runtime-grammar-wave-packet-hooks', 'command-routing',
          'assigned-cast', 'radio-bindings', 'tower-clearances', 'nvidia-addon', 'inverno-atc', 'controller-authority',
          'splash-calls', 'datalink', 'tower-strikes', 'ground-roster', 'reported-radio-requests', 'tower-routing', 'microphone-input'}
LIVE_CASES = ('clean_install', 'upgrade_and_rollback', 'single_player_support_exchange',
              'tower_readback_and_retune', 'disable_and_reenable', 'death_and_respawn',
              'two_peer_host_authority', 'two_team_radio', 'late_join_and_reconnect',
              'long_ptt_and_packet_loss', 'busy_late_game_performance')


def sha(path):
    with path.open('rb') as source:
        result = hashlib.sha256()
        for chunk in iter(lambda: source.read(1024*1024), b''):
            result.update(chunk)
        return result.hexdigest()


def read_json(path):
    return json.loads(path.read_text(encoding='utf-8-sig')) if path.is_file() else {}


def inventory(root):
    files = []
    for folder in ('src', 'services', 'setup', 'third-party', 'tests'):
        files.extend((root/folder).rglob('*'))
    files.extend(root.glob('Build*.ps1'))
    files.append(root/'tools/Check-Release.py')
    return {p.relative_to(root).as_posix(): sha(p) for p in files if p.is_file()
            and not {'bin', 'obj', '__pycache__'}.intersection(p.relative_to(root).parts)}


def evaluate(root):
    checks = []

    def check(name, passed, detail):
        checks.append({'gate': name, 'passed': bool(passed), 'detail': detail})

    receipt = read_json(root/'verification/results.json')
    built = root/'bin/Overwatch.dll'
    tested = receipt.get('binary_sha256')
    inputs = {row['path']: row['sha256'] for row in receipt.get('input_files', [])}
    suites = receipt.get('suites', [])
    check('build_and_regressions', SUITES.issubset({s.get('suite') for s in suites}) and all(s.get('passed') is True for s in suites)
          and receipt.get('game_tests_run') is True and built.is_file() and sha(built) == tested,
          'A complete local suite must identify this built DLL. Game-assembly tests are not gameplay tests.')
    check('tested_source_identity', inputs and inputs == inventory(root)
          and receipt.get('inputs_changed_during_run') is False,
          'Every source, dependency, installer and test input must match the verification receipt.')

    provenance = read_json(root/'verification/provenance-release-upstream.json')
    audit_current = all((root/row['path']).is_file() and sha(root/row['path']) == row['sha256']
                        for row in provenance.get('files', []))
    resolution = read_json(root/'verification/provenance-resolution.json')
    reviewed = provenance.get('files', [])
    check('source_provenance', bool(reviewed) and len(reviewed) == provenance.get('total_files')
          and len({row['path'] for row in reviewed}) == len(reviewed) and audit_current
          and provenance.get('reference_sha256')
          and resolution.get('review_complete') is True
          and resolution.get('reference_sha256') == provenance.get('reference_sha256')
          and resolution.get('unresolved', 1) == 0
          and resolution.get('source_files') == {r['path']: r['sha256'] for r in provenance.get('files', [])},
          'Pinned technical review must account for retained contracts/adapters and detected upstream passages; overlap scores alone cannot clear it.')

    authority = read_json(root/'verification/host-authority-acceptance.json')
    authority_cases = ('forged_clearance_rejected', 'fabricated_report_rejected',
                       'caption_component_mismatch_rejected', 'cross_player_and_session_replay_rejected',
                       'valid_host_generated_reply_delivered', 'revoked_and_expired_permit_rejected')
    check('host_controller_authority', tested and authority.get('binary_sha256') == tested
          and authority.get('policy') == 'host_verified'
          and all(authority.get('cases', {}).get(c) is True for c in authority_cases),
          'Required by Thomas: host verification of every shared clearance/report. Current client-authored reply relay is not cleared.')

    live = read_json(root/'verification/live-acceptance.json')
    check('live_acceptance', tested and live.get('binary_sha256') == tested
          and all(live.get('cases', {}).get(c) is True for c in LIVE_CASES),
          'Exact-build clean install, gameplay, two-peer transport and late-game acceptance remain unrecorded.')
    assets = read_json(root/'verification/asset-provenance.json')
    content = read_json(root/'verification/content-audit.json')
    check('content_and_redistribution', content.get('verified') is True
          and content.get('archive_sha256')
          and assets.get('content_archive_sha256') == content.get('archive_sha256')
          and assets.get('review_complete') is True and assets.get('unresolved', 1) == 0,
          'Validate catalog files and retain redistribution records for recordings, music, models and dependencies.')
    return {'version': receipt.get('development_build'), 'release_ready': all(c['passed'] for c in checks),
            'binary_sha256': tested, 'checks': checks,
            'authorship_certified': False, 'live_gameplay_tested': bool(tested and live.get('binary_sha256') == tested
                 and any(live.get('cases', {}).get(c) is True for c in LIVE_CASES if c not in ('clean_install', 'upgrade_and_rollback')))}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=ROOT)
    parser.add_argument('--out', type=Path)
    args = parser.parse_args()
    result = evaluate(args.root.resolve())
    out = args.out or args.root/'verification/release-gates.json'
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(result, indent=2)+'\n', encoding='utf-8')
    for row in result['checks']:
        print(('PASS' if row['passed'] else 'BLOCKED') + ': ' + row['gate'] + ' - ' + row['detail'])
    print('RELEASE READY:', result['release_ready'])
    raise SystemExit(0 if result['release_ready'] else 2)


if __name__ == '__main__':
    main()
