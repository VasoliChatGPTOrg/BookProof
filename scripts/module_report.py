#!/usr/bin/env python3
"""Describe the registered C# owners and the exact packages selected by the module workflow."""
import argparse
import json
from pathlib import Path

from auto_cleanup import git, integration_format_paths, owned_paths
from module_build import REGISTRY, ROOT, SOURCE_REPOSITORY, WORK


def scope_report(root, paths, registry):
    """Measure each tracked C# file once, including sources linked by multiple platform heads."""
    sizes = {path: sum(bool(line.strip()) for line in (root / path).read_text(encoding='utf-8-sig').splitlines())
             for path in set(paths) if path.endswith('.cs')}
    integration = set(owned_paths(sizes, 'integration', registry))
    formatted = set(integration_format_paths(sizes, registry))
    application = {path for path in sizes if path.startswith('src/')}
    total = sum(sizes[path] for path in application)
    extracted = sum(sizes[path] for path in application - integration)
    share = f'{extracted / total:.1%}' if total else 'n/a'
    rows = ['### C# ownership', '',
            f'{len(registry["modules"])} registered packages own **{extracted:,} of {total:,} application lines ({share})**.',
            'This measures the source split. Feature acceptance is tracked separately.', '',
            '| Owner | Application | Tests | Tools |', '| --- | ---: | ---: | ---: |']
    for module in registry['modules']:
        rows.append(owner_row(module['id'], owned_paths(sizes, module['id'], registry), sizes))
    rows.append(owner_row('Integration', integration, sizes))
    rows.extend(['', f'The integration formatter covers **{sum(sizes[path] for path in formatted):,}** nonblank C# lines '
                 f'in {len(formatted):,} files, including {len(formatted - integration):,} files retained for formatting only.',
                 'Counts include comments and exclude generated build output.'])
    return '\n'.join(rows)


def owner_row(owner, paths, sizes):
    values = [sum(sizes[path] for path in paths if path.startswith(folder)) for folder in ('src/', 'tests/', 'tools/')]
    return f'| {owner} | ' + ' | '.join(f'{value:,}' for value in values) + ' |'


def package_report(entries, commit):
    """The verified lock records a package's source SHA even when a retry reuses the very same commit."""
    reused = sum(entry['source_commit'] != commit for entry in entries)
    rows = [f'### Verified packages ({len(entries)})', '',
            f'Reused **{reused} of {len(entries)}** packages from other commits. The source SHA identifies the tested binary.',
            'A cleanup commit appears only when verified corrections change files.', '',
            '| Package | Source commit | Origin |', '| --- | --- | --- |']
    for entry in entries:
        source = entry['source_commit']
        origin = 'Current commit' if source == commit else 'Reused'
        rows.append(f"| {entry['id']} | [`{source[:8]}`]({SOURCE_REPOSITORY}/commit/{source}) | {origin} |")
    return '\n'.join(rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('report', choices=('scope', 'packages'))
    args = parser.parse_args()
    if args.report == 'scope':
        paths = git('ls-files', '-z', '--', 'src', 'tests', 'tools').decode().split('\0')
        print(scope_report(ROOT, paths, json.loads((ROOT / REGISTRY).read_text())))
    else:
        lock = json.loads((ROOT / WORK / 'composition.lock.json').read_text())
        print(package_report(lock['modules'], git('rev-parse', 'HEAD').decode().strip()))


if __name__ == '__main__':
    main()
