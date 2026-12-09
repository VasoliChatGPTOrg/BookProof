#!/usr/bin/env python3
"""Stage verified module cleanup patches from the same immutable workflow run."""
import argparse
import json
from pathlib import Path
from auto_cleanup import ROOT, check_changes, eligible, git, owned_paths, run


def stage(directory):
    if not directory.exists():
        return
    registry = json.loads((ROOT / 'build/modules.json').read_text())
    paths = git('ls-files', '-z').decode().split('\0')
    owners = {m['id'] for m in registry['modules']}
    allowed = set()
    for marker in sorted(directory.rglob('*.ready')):
        owner = marker.parent.name
        patch = marker.with_suffix('.patch')
        if owner not in owners or marker.stem not in ('source', 'tests') or not patch.is_file():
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    stage(parser.parse_args().directory)


if __name__ == '__main__':
    main()
