#!/usr/bin/env python3
"""Stage verified module cleanup patches from the same immutable workflow run."""
import argparse
import json
import subprocess
from pathlib import Path
from module_build import REGISTRY, SOURCE_COMMIT, plan
from auto_cleanup import ROOT, check_changes, eligible, git, owned_paths, run


MAX_PUSH_ATTEMPTS = 8


def stage(directory, expected_owner=None):
    if not directory.exists():
        return
    registry = json.loads((ROOT / 'build/modules.json').read_text())
    paths = git('ls-files', '-z').decode().split('\0')
    owners = {m['id'] for m in registry['modules']}
    allowed = set()
    for marker in sorted(directory.rglob('*.ready')):
        owner = marker.parent.name
        patch = marker.with_suffix('.patch')
        if owner not in owners or (expected_owner and owner != expected_owner) or marker.stem not in ('source', 'tests') or not patch.is_file():
            raise ValueError(f'Invalid module cleanup marker: {marker}')
        if marker.read_text() != 'verified\n' or not patch.stat().st_size:
            raise ValueError(f'Invalid verified patch: {patch}')
        scope = {p for p in owned_paths(paths, owner, registry)
                 if eligible(p) or (p.startswith('src/') and p.endswith('.axaml'))}
        if allowed & scope:
            raise ValueError('Overlapping module cleanup owners')
        run('git', 'apply', '--check', '--index', str(patch))
        run('git', 'apply', '--index', str(patch))
        allowed |= scope
        check_changes(allowed)


def fingerprint(revision, owner):
    records = git('ls-tree', '-rz', '--full-tree', revision).decode().split('\0')
    files = {}
    for record in filter(None, records):
        info, path = record.split('\t', 1)
        mode, _, blob = info.split()
        files[path] = (mode, blob)
    registry = json.loads(git('show', revision + ':' + REGISTRY))
    return next((m['fingerprint'] for m in plan(registry, files)['modules'] if m['id'] == owner), None)


def publish(directory, owner, ref, sha):
    if not ref.startswith('refs/heads/') or not SOURCE_COMMIT.fullmatch(sha) or git('rev-parse', 'HEAD').decode().strip() != sha:
        raise ValueError('Publishing requires the original workflow checkout and a branch ref')
    git('check-ref-format', ref)
    original = fingerprint(sha, owner)
    if not original:
        raise ValueError(f'Unknown module {owner}')
    stage(directory, owner)
    if not git('diff', '--cached', '--name-only'):
        raise ValueError(f'No verified cleanup for {owner}')
    run('git', 'config', 'user.name', 'BookProof AutoFix')
    run('git', 'config', 'user.email', '41898282+github-actions[bot]@users.noreply.github.com')
    run('git', 'commit', '-m', f'Apply verified cleanup for {owner}')
    correction = git('rev-parse', 'HEAD').decode().strip()
    # Independent modules may finish together. Reapply only if this module and
    # its transitive inputs still match the revision on which cleanup was verified.
    for _ in range(MAX_PUSH_ATTEMPTS):
        git('fetch', '--no-tags', 'origin', ref)
        tip = git('rev-parse', 'FETCH_HEAD').decode().strip()
        git('merge-base', '--is-ancestor', sha, tip)
        if fingerprint(tip, owner) != original:
            print(f'{owner} changed since verification. The newer build owns its cleanup.')
            return
        if tip != sha:
            run('git', 'checkout', '--detach', tip)
            run('git', 'cherry-pick', correction)
        try:
            run('git', 'push', 'origin', 'HEAD:' + ref)
            return
        except subprocess.CalledProcessError:
            remote = git('ls-remote', '--exit-code', 'origin', ref).decode().split()[0]
            if remote == tip:
                raise
    raise RuntimeError('Branch kept advancing during cleanup publication')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--module')
    parser.add_argument('--ref')
    parser.add_argument('--sha')
    args = parser.parse_args()
    if args.module and args.ref and args.sha:
        publish(args.directory, args.module, args.ref, args.sha)
    elif args.module or args.ref or args.sha:
        parser.error('Publication requires --module, --ref and --sha')
    else:
        stage(args.directory)


if __name__ == '__main__':
    main()
