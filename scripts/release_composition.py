#!/usr/bin/env python3
"""Check the Full platform manifests together before release promotion (#673)."""
import argparse
import hashlib
import json
from pathlib import Path
import re

from module_build import SOURCE_COMMIT, SOURCE_REPOSITORY
from package import RUNTIMES

SHA256 = re.compile('[0-9a-f]{64}')


def release_components(manifests, version, commit):
    platforms = {rid: 'App' for rid in RUNTIMES}
    platforms.update({'Android': 'Android', 'Browser': 'Browser', 'iossimulator-arm64': 'iOS'})
    if platforms.keys() != manifests.keys():
        raise ValueError('Unexpected or missing platform manifests: ' + ', '.join(sorted(platforms.keys() ^ manifests.keys())))
    lock = None
    components = {}
    for key, platform in platforms.items():
        item = manifests[key]
        if (item['schema'] != 1 or item['edition'] != 'Full' or item['platform'] != platform
                or item['commit'] != commit or item['version'] != version):
            raise ValueError(f'Wrong product or source for {key}')
        if platform in ('App', 'iOS') and any(target.partition('/')[2] != key for target in item['targets']):
            raise ValueError(f'Wrong runtime for {key}')
        lock = lock or item['composition_sha256']
        if not SHA256.fullmatch(lock) or lock != item['composition_sha256']:
            raise ValueError(f'Inconsistent composition lock for {key}')
        selected = {name for names in item['targets'].values() for name in names}
        supplied = {pkg['id'] for pkg in item['modules']}
        if 'BookProof.Module.Core' not in selected or supplied != selected or len(supplied) != len(item['modules']):
            raise ValueError(f'Incomplete package list for {key}')
        for pkg in item['modules']:
            name = pkg['id']
            if not SOURCE_COMMIT.fullmatch(pkg['source_commit']) or not SHA256.fullmatch(pkg['sha256']):
                raise ValueError(f'Invalid provenance for {name}')
            if components.setdefault(name, pkg) != pkg:
                raise ValueError(f'Conflicting platform packages for {name}')
    return [components[name] for name in sorted(components)]


def module_inventory(packages, version, commit):
    """CycloneDX inventory of first-party NuGet modules. Platform restore manifests identify each consumer."""
    return {
        'bomFormat': 'CycloneDX', 'specVersion': '1.6', 'version': 1,
        'metadata': {'component': {
            'type': 'application', 'name': 'BookProof Full', 'version': version,
            'externalReferences': [{'type': 'vcs', 'url': f'{SOURCE_REPOSITORY}/commit/{commit}'}],
        }},
        'components': [{
            'type': 'library', 'name': entry['id'], 'version': entry['version'],
            'purl': f"pkg:nuget/{entry['id']}@{entry['version']}",
            'hashes': [{'alg': 'SHA-256', 'content': entry['sha256']}],
            'externalReferences': [{'type': 'vcs', 'url': f"{SOURCE_REPOSITORY}/commit/{entry['source_commit']}"}],
        } for entry in packages],
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--version', required=True)
    parser.add_argument('--commit', required=True)
    args = parser.parse_args()
    manifests = {file.stem.removeprefix('BookProof-Full-'): json.loads(file.read_text(encoding='utf-8'))
                 for file in args.directory.glob('BookProof-Full-*.json')}
    packages = release_components(manifests, args.version, args.commit)
    output = args.directory / f'BookProof-{args.version}-Full-modules.cdx.json'
    output.write_text(json.dumps(module_inventory(packages, args.version, args.commit), indent=2) + '\n', encoding='utf-8')
    files = sorted(args.directory.glob('*.json'))
    checksums = [hashlib.sha256(file.read_bytes()).hexdigest() + '  ' + file.name for file in files]
    (args.directory / 'SHA256SUMS').write_text('\n'.join(checksums) + '\n', encoding='utf-8')
    print(f'Validated {len(manifests)} platform manifests and {len(packages)} first-party modules')


if __name__ == '__main__':
    main()
