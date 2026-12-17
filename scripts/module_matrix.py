#!/usr/bin/env python3
"""Run one module with its verified upstream packages."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess

import module_build as modules

UPSTREAM = '.bookproof/module-upstream'


def verified_upstream(root, composition, module):
    by_id = {m['id']: m for m in composition['modules']}
    required = modules.dependency_closure(module, by_id)
    hashes = {}
    for upstream in composition['modules']:
        name = upstream['id']
        if name not in required:
            continue
        package = root / UPSTREAM / modules.package_name(upstream)
        tested = {dep: hashes[dep] for dep in modules.dependency_closure(upstream, by_id)}
        receipt = modules.verified_receipt(package, package.with_suffix('.nupkg.json'), upstream, tested)
        if not receipt:
            raise ValueError(f'Missing or invalid upstream package for {name}')
        hashes[name] = receipt['sha256']
    return hashes


def output(name, value):
    print(f'{name}={value}', flush=True)
    if path := os.environ.get('GITHUB_OUTPUT'):
        with open(path, 'a') as stream:
            print(f'{name}={value}', file=stream)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('command', choices=('key', 'status', 'build'))
    parser.add_argument('--module')
    parser.add_argument('--jb')
    parser.add_argument('--codeql')
    args = parser.parse_args()
    root = modules.ROOT
    composition = modules.plan(json.loads((root / modules.REGISTRY).read_text()), modules.tracked(root))
    module = next((m for m in composition['modules'] if m['id'] == args.module), None)
    if module is None:
        parser.error('Expected a registered --module')
    hashes = verified_upstream(root, composition, module)
    if args.command == 'key':
        output('filename', modules.package_name(module))
        output('key', modules.digest({'fingerprint': module['fingerprint'], 'upstream': hashes}))
        return
    if args.command == 'status':
        verified = modules.cached_receipt(root, module, hashes)
        if verified:
            modules.module_summary(module['id'], f"### {module['id']} timings\n\n"
                                   "Reused a verified package. No fresh inspections, builds or tests ran.")
        output('verified', 'true' if verified else 'false')
        return
    if not args.jb or not args.codeql:
        parser.error('Building a module requires both analysis tools')
    modules.write_references(root, composition)
    feed = root / modules.WORK / 'feed'
    feed.mkdir(parents=True, exist_ok=True)
    for upstream in composition['modules']:
        if upstream['id'] in hashes:
            package = modules.package_name(upstream)
            shutil.copy2(root / UPSTREAM / package, feed / package)
    modules.checkout_submodules(root, module['submodules'])
    sha = subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=root, text=True).strip()
    package = modules.build_one(root, module, args.jb, root / modules.REPORTS / module['id'], args.codeql, source_commit=sha)
    modules.cache_tested_package(root, module, package, sha, hashes)


if __name__ == '__main__':
    main()
