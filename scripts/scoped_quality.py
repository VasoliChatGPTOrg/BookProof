#!/usr/bin/env python3
"""Run actual narrow solution analyses; never filter the findings after a full scan."""
import argparse
import json
import os
from pathlib import Path, PurePosixPath
import shlex
import subprocess
import tempfile
from module_build import ROOT, REGISTRY, module_stage, tracked
from auto_cleanup import owned_paths


QODANA_IMAGE = 'jetbrains/qodana-dotnet:2026.3'

# These inspections require downstream callers, which are outside an isolated
# module's source solution (builds 939, 940 and 961, #670). Full-source Qodana keeps them.
DOWNSTREAM_USAGE_RULES = (
    'AutoPropertyCanBeMadeGetOnly.Global',
    'ClassNeverInstantiated.Global',
    'CollectionNeverQueried.Global',
    'CollectionNeverUpdated.Global',
    'EventNeverSubscribedTo.Global',
    'MemberCanBePrivate.Global',
    'MemberCanBeProtected.Global',
    'NotAccessedPositionalProperty.Global',
    'UnusedAutoPropertyAccessor.Global',
    'UnusedMember.Global',
    'UnusedMemberInSuper.Global',
    'UnusedMethodReturnValue.Global',
    'UnusedParameter.Global',
    'UnusedType.Global',
)


def config(root, solution, owner, part):
    registry = json.loads((root / REGISTRY).read_text())
    paths = [p for p in tracked(root) if p.startswith(('src/', 'tests/', 'tools/'))]
    owned = set(owned_paths(paths, owner, registry))
    if part != 'all':
        module = next(m for m in registry['modules'] if m['id'] == owner)
        roots = [str(PurePosixPath(p).parent) + '/' for p in
                 ([module['project']] if part == 'source' else [t['project'] for t in module['tests']])]
        owned = {p for p in owned if any(p.startswith(r) for r in roots)}
    source = (root / 'qodana.yaml').read_text()
    source = source.replace('BookProof.slnx', solution)
    properties = []
    if owner != 'integration':
        properties.append('-p:BookProofBuildingModule=' + owner)
        if part == 'tests':
            properties.append('-p:BookProofModulePackageTest=true')
    source = source.replace('-p:ShouldUnsetParentConfigurationAndPlatform=false',
                            '-p:ShouldUnsetParentConfigurationAndPlatform=false ' + ' '.join(properties))
    # Retain the existing policy, but exclude non-owned project trees. Collapse
    # directories only where all tracked files in that tree belong elsewhere.
    excluded = set(paths) - owned
    remaining = set(excluded)
    directories = sorted({str(PurePosixPath(p).parent) for p in excluded},
                         key=lambda p: (p.count('/'), p))
    entries = []
    for directory in directories:
        prefix = directory + '/'
        candidates = {p for p in remaining if p.startswith(prefix)}
        if candidates and not any(p.startswith(prefix) for p in owned):
            entries.append(directory)
            remaining -= candidates
    entries.extend(sorted(remaining))
    if owner != 'integration':
        entries.extend(['.github', 'build', 'docs', 'scripts', 'samples'])
    if part == 'source':
        project_root = json.dumps(str(PurePosixPath(module['project']).parent))
        for rule in DOWNSTREAM_USAGE_RULES:
            source += '\n  - name: ' + rule + '\n    paths:\n      - ' + project_root + '\n'
    return source + '\n  - name: All\n    paths:\n' + ''.join('      - ' + json.dumps(p) + '\n' for p in entries) if entries else source


def run(*args, **kwargs):
    subprocess.run(args, cwd=ROOT, check=True, **kwargs)


def run_qodana(config_path, out):
    # The required module gate counts every finding. An explicit empty SARIF file
    # takes precedence over the mutable baseline attached to the Cloud token.
    baseline = config_path.with_name('qodana-empty-baseline.sarif.json')
    baseline.write_text(json.dumps({'version': '2.1.0',
                                    'runs': [{'tool': {'driver': {'name': 'QDNET'}}, 'results': []}]}))
    scan = ('docker', 'run', '--rm', '-v', str(ROOT) + ':/data/project',
            '-v', str(out) + ':/data/results', '-e', 'QODANA_TOKEN',
            QODANA_IMAGE, '--config', str(config_path.relative_to(ROOT)),
            '--baseline', '/data/project/' + baseline.relative_to(ROOT).as_posix(),
            '--results-dir', '/data/results')
    try:
        try:
            run(*scan)
        except subprocess.CalledProcessError as error:
            # #666. Docker returns 125 on startup failure. Pull the public image without
            # the runner's registry credentials, then keep the original scan and SARIF gate.
            if error.returncode != 125 or os.environ.get('GITHUB_ACTIONS') != 'true':
                raise
            with tempfile.TemporaryDirectory() as clean_config:
                run('docker', '--config', clean_config, 'pull', QODANA_IMAGE)
            run(*scan)
    finally:
        if os.environ.get('GITHUB_ACTIONS') == 'true':
            run('sudo', 'chown', '-R', f'{os.getuid()}:{os.getgid()}', str(ROOT), str(out))
    run('node', '.github/actions/verification-summary/sarif.cjs', str(out / 'qodana.sarif.json'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=('config', 'module'))
    parser.add_argument('--solution', required=True)
    parser.add_argument('--owner', required=True)
    parser.add_argument('--part', default='all', choices=('all', 'source', 'tests'))
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--codeql')
    args = parser.parse_args()
    value = config(ROOT, args.solution, args.owner, args.part)
    if args.mode == 'config':
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(value)
        return
    args.output.mkdir(parents=True, exist_ok=True)
    out = args.output.resolve()
    local = ROOT / '.bookproof/modules'
    config_path = local / 'qodana-scope.yaml'
    config_path.write_text(value)
    with module_stage(args.owner, 'Qodana', args.part):
        run_qodana(config_path, out)
    # Trace only this solution's compile; prior dependencies are NuGet binaries.
    command = shlex.join(['dotnet', 'build', args.solution, '-c', 'Release', '-m:1', '-t:Rebuild'])
    with tempfile.TemporaryDirectory(prefix='bookproof-codeql-') as directory:
        database = str(Path(directory) / 'db')
        with module_stage(args.owner, 'CodeQL traced build', args.part):
            run(args.codeql, 'database', 'create', database, '--language=csharp', '--source-root=' + str(ROOT),
                '--command=' + command)
        with module_stage(args.owner, 'CodeQL analysis', args.part):
            run(args.codeql, 'database', 'analyze', database, 'codeql/csharp-queries',
                '--format=sarif-latest', '--output=' + str(out / 'codeql.sarif'), '--threads=2')
            run('node', '.github/actions/verification-summary/sarif.cjs', str(out / 'codeql.sarif'))


if __name__ == '__main__':
    main()
