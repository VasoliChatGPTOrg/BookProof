#!/usr/bin/env python3
"""Explain a whole batch against the last successful package composition (#665)."""
import argparse
import json
from pathlib import PurePosixPath
import subprocess

from module_build import REGISTRY, ROOT, WORK, SOURCE_COMMIT, digest, plan, tracked

BASELINE = '.bookproof/last-composition.json'


def snapshot(registry, files, commit):
    """Use the real package and contract fingerprints, including renamed and deleted inputs."""
    composition = plan(registry, files)
    # Anything outside package and contract projects can affect integration. An unrecognized path is
    # significant, even if the package graph did not change. A declared Markdown input still affects its package.
    projects = [m['project'] for m in composition['modules']]
    projects.extend(t['project'] for m in composition['modules'] for t in m['tests'])
    projects.extend(c['project'] for c in composition['contracts'])
    directories = tuple(str(PurePosixPath(p).parent) + '/' for p in projects)
    host = {name: value for name, value in files.items() if not name.startswith(directories)
            and not (name.startswith('docs/') and name.endswith('.md'))}
    return {
        'schema': 1, 'commit': commit,
        'versions': {m['id']: m['version'] for m in composition['modules']},
        'dependencies': {m['id']: m['resolved_dependencies'] for m in composition['modules']},
        'contracts': {c['id']: c['key'] for c in composition['contracts']},
        'integration': digest(host),
    }


def impact(current, previous):
    before = previous.get('versions', {})
    versions = current['versions']
    changed = {key for key, version in versions.items() if before.get(key) != version}
    upstream = {key for key in changed if key in before and changed.intersection(current['dependencies'][key])}
    removed = set(before) - set(versions)
    contracts = {key for key, value in current['contracts'].items() if previous.get('contracts', {}).get(key) != value}
    return {
        'roots': sorted(changed - upstream),
        'downstream': sorted(upstream),
        'unchanged': sorted(set(versions) - changed),
        'removed': sorted(removed),
        'contracts': sorted(contracts),
        'integration': current['integration'] != previous.get('integration') or bool(changed or removed),
    }


def report(current, previous):
    changes = impact(current, previous)
    reference = previous.get('commit')
    yield '### Changes since the last verified package composition'
    yield ''
    yield f'Compared with `{reference}`.' if reference else 'No previous composition available. All versions are candidates.'
    yield 'The cache and tested dependency hashes determine actual reuse. This comparison never skips verification.'
    yield ''
    for field, label in [('roots', 'Changed roots'), ('downstream', 'Changed with upstream dependencies'),
                         ('removed', 'Removed'), ('contracts', 'Changed contract inputs')]:
        names = changes[field]
        if names:
            yield f'- {label} ({len(names)}) — ' + ', '.join(f'`{name}`' for name in names)
    yield f"- Unchanged package versions — {len(changes['unchanged'])}/{len(current['versions'])}"
    yield '- Product integration inputs — ' + ('changed' if changes['integration'] else 'unchanged')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('compare', 'record'))
    args = parser.parse_args()
    commit = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip()
    current = snapshot(json.loads((ROOT / REGISTRY).read_text()), tracked(ROOT), commit)
    path = ROOT / BASELINE
    if args.action == 'record':
        lock = json.loads((ROOT / WORK / 'composition.lock.json').read_text())
        if {m['id']: m['version'] for m in lock['modules']} != current['versions']:
            raise ValueError('Cannot record an incomplete module composition')
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(current, sort_keys=True) + '\n')
        return
    try:
        previous = json.loads(path.read_text())
        if previous.get('schema') != 1 or not SOURCE_COMMIT.fullmatch(previous.get('commit', '')):
            previous = {}
        print('\n'.join(report(current, previous)))
    except (OSError, ValueError, TypeError, AttributeError):
        print('\n'.join(report(current, {})))


if __name__ == '__main__':
    main()
