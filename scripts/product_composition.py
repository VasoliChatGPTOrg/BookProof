#!/usr/bin/env python3
"""Record the verified module packages selected by a platform restore (#664)."""
import argparse
import base64
import hashlib
import json
from pathlib import Path, PurePosixPath
import subprocess

from module_build import REGISTRY, ROOT, WORK, file_sha


def check_package(feed, entry, library):
    """NuGet records SHA-512 of the restored archive. The verified composition pins SHA-256."""
    archive = feed / entry['package']
    if file_sha(archive) != entry['sha256']:
        raise ValueError(f"Composition archive changed: {entry['id']}")
    with archive.open('rb') as stream:
        restored = base64.b64encode(hashlib.file_digest(stream, 'sha512').digest()).decode('ascii')
    if library.get('sha512') != restored:
        raise ValueError(f"Restore used a different archive: {entry['id']}")


def resolved_modules(assets, lock, registry, feed, runtime):
    """Select target-specific packages, excluding unrelated feed packages and recording build-only dependencies when selected."""
    registered = {PurePosixPath(item['project']).name.casefold() for item in registry['modules']}
    entries = {item['id'].casefold(): item for item in lock['modules']}
    selected = {}
    targets = {}
    for target, libraries in sorted(assets['targets'].items()):
        if runtime and target.partition('/')[2] != runtime:
            continue
        packages = []
        for key in libraries:
            library = assets['libraries'][key]
            name, version = key.split('/', 1)
            project = library.get('msbuildProject', library.get('path', '')).replace('\\', '/')
            if library['type'] == 'project' and PurePosixPath(project).name.casefold() in registered:
                raise ValueError(f'Module restored from source: {project}')
            if not name.casefold().startswith('bookproof.module.'):
                continue
            entry = entries.get(name.casefold())
            if library['type'] != 'package' or entry is None or version != entry['version']:
                raise ValueError(f'Unverified module reference: {key}')
            if key not in selected:
                check_package(feed, entry, library)
                selected[key] = {field: entry[field] for field in ('id', 'version', 'source_commit', 'sha256')}
            packages.append(entry['id'])
        if 'BookProof.Module.Core' not in packages:
            raise ValueError(f'Target {target} has no locked Core package')
        targets[target] = sorted(packages)
    if not targets:
        raise ValueError(f'No restore target for {runtime}')
    return targets, sorted(selected.values(), key=lambda item: item['id'])


def verify_edition(platform, targets, registry):
    """Check each restore target in isolation so another RID cannot mask an omitted feature."""
    if platform == 'Reading.Contracts':
        reader = next(item for item in registry['contracts'] if item['id'] == 'reading-edition')
        expected = set(reader['dependencies'])
    else:
        expected = set(registry['workspaces'].values())
        for packages in registry['functional_owners'].values():
            expected.update(packages)
        if platform != 'App':
            expected.difference_update(registry['desktop_only'])
    for target, names in targets.items():
        runtime = set(names) - {'BookProof.Module.Generators'}
        if runtime != expected:
            raise ValueError(f'{platform} {target}: missing modules {sorted(expected - runtime)}, '
                             f'unexpected modules {sorted(runtime - expected)}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('platform', choices=['App', 'Browser', 'Android', 'iOS', 'Reading.Contracts'])
    parser.add_argument('--runtime', default='')
    parser.add_argument('--version', required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    lock = ROOT / WORK / 'composition.lock.json'
    reading = args.platform == 'Reading.Contracts'
    assets = ROOT / ('tests' if reading else 'src') / ('BookProof.' + args.platform) / 'obj/project.assets.json'
    registry = json.loads((ROOT / REGISTRY).read_text())
    targets, packages = resolved_modules(json.loads(assets.read_text(encoding='utf-8-sig')),
                                         json.loads(lock.read_text()), registry,
                                         ROOT / WORK / 'feed', args.runtime)
    verify_edition(args.platform, targets, registry)
    manifest = {
        'schema': 1,
        'edition': 'Reading' if reading else 'Full',
        'platform': args.platform,
        'version': args.version,
        'commit': subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip(),
        'dotnet_sdk': subprocess.check_output(['dotnet', '--version'], cwd=ROOT, text=True).strip(),
        'composition_sha256': file_sha(lock),
        'targets': targets,
        'modules': packages,
    }
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
    print(f"Verified {len(packages)} packages for {', '.join(targets)}")


if __name__ == '__main__':
    main()
