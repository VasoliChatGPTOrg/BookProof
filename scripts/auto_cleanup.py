#!/usr/bin/env python3
"""Run the deterministic first-party C# cleanup; never push or alter inspection policy."""
import argparse
import json
import tempfile
from pathlib import Path, PurePosixPath
import subprocess

ROOT = Path(__file__).resolve().parents[1]
SOLUTION = 'BookProof.slnx'
DIAGNOSTICS = ('IDE0001', 'IDE0002', 'IDE0004', 'IDE0005', 'IDE0047')
MAX_CLEANUP_PASSES = 4
STYLE = ('dotnet', 'run', '--project', 'tools/BookProof.CodeMetrics', '-c', 'Release', '--', 'style', '--root', '.')
# These linked desktop sources require the explicit TopLevel qualifier for the
# single-view head, even where the desktop compilation sees it as redundant.
SHARED_EXCEPTIONS = (
    'StudioWindow.DictionaryLookup.cs', 'StudioWindow.UniformComparison.cs',
    'StudioWindow.CommandMenus.cs', 'StudioWindow.WorkspaceLayout.cs',
    'StudioWindow.CitationStyle.cs', 'GlobalUsings.cs',
)
GENERATED_SUFFIXES = ('.g.cs', '.g.i.cs', '.generated.cs', '.designer.cs')


def eligible(name):
    path = PurePosixPath(name)
    return (len(path.parts) > 1 and path.parts[0] in ('src', 'tests', 'tools')
            and path.suffix == '.cs' and not path.name.lower().endswith(GENERATED_SUFFIXES)
            and path.name not in SHARED_EXCEPTIONS
            and not set(path.parts).intersection(('external', 'bin', 'obj')))


def run(*args):
    subprocess.run(args, cwd=ROOT, check=True)


def git(*args):
    return subprocess.check_output(('git', *args), cwd=ROOT)


def check_changes(allowed=None):
    # The only changes eligible for an automatic commit are modifications to
    # tracked, first-party C# files. Never commit data, project or policy files.
    records = git('diff', '--name-status', '--no-renames', '-z', 'HEAD').decode().split('\0')
    changes = list(zip(records[0::2], records[1::2]))
    forbidden = [(status, path) for status, path in changes if status != 'M' or (not eligible(path) if allowed is None else path not in allowed)]
    if forbidden:
        raise RuntimeError(f'Cleanup touched excluded paths: {forbidden}')
    run('git', 'diff', '--check', 'HEAD')
    return git('diff', '--binary', 'HEAD')


def cleanup(jb, paths, solution=SOLUTION, formatted=None):
    # The semantic model is supplied by the normal serial Debug build.
    # Exact tracked paths avoid generated and third-party sources.
    solution_paths = [p for p in paths if p.startswith(('src/', 'tests/'))]
    if solution_paths:
        run(jb, 'cleanupcode', solution, '--profile=BookProof Safe',
            '--include=' + ';'.join('**/' + p for p in solution_paths), '--no-updates')
        run('dotnet', 'format', 'style', solution, '--no-restore',
            '--severity', 'info', '--diagnostics', *DIAGNOSTICS,
            '--include', *(str(ROOT / p) for p in solution_paths))
    # This repository-specific formatter owns the final layout/brace policy.
    run(*STYLE, '--write', *(['--files-from', formatted] if formatted else []))


def converge(jb, paths, solution, filelist, allowed):
    previous = b''
    seen = {previous: 0}
    for attempt in range(1, MAX_CLEANUP_PASSES + 1):
        print(f'Deterministic cleanup pass {attempt}/{MAX_CLEANUP_PASSES}', flush=True)
        # Each semantic pass needs binaries from the candidate it is about to inspect.
        run('dotnet', 'build', solution, '-c', 'Debug', '-m:1')
        cleanup(jb, paths, solution, filelist)
        candidate = check_changes(allowed)
        if candidate == previous:
            return candidate
        if candidate in seen:
            raise RuntimeError(f'Cleanup cycle: pass {attempt} returned to the candidate from pass {seen[candidate]}')
        seen[candidate] = attempt
        previous = candidate
    raise RuntimeError(f'Cleanup did not reach a fixed point after {MAX_CLEANUP_PASSES} passes')


def owned_paths(paths, owner, registry):
    groups = {}
    for module in registry['modules']:
        groups[module['id']] = [str(PurePosixPath(p).parent) for p in
                               [module['project'], *(t['project'] for t in module['tests'])]]
    if owner != 'integration' and owner not in groups:
        raise ValueError(f'Unknown cleanup owner: {owner}')
    def belongs(path, roots):
        return any(path.startswith(r + '/') for r in roots)
    all_roots = [p for roots in groups.values() for p in roots]
    return [p for p in paths if (not belongs(p, all_roots) if owner == 'integration'
                                  else belongs(p, groups[owner]))]


def formatter_inputs(paths):
    # The formatter also owns AXAML layout and syntax-only safe C# files.
    allowed = {p for p in paths if eligible(p) or p.endswith('.axaml') and p.startswith('src/')}
    formatted = [p for p in sorted(allowed) if not set(PurePosixPath(p).parts).intersection(('Assets', 'bin', 'obj'))]
    return allowed, formatted


def integration_format_paths(paths, registry):
    # Retain formatter-only paths even inside a module when its cleanup did not check them.
    integrated = set(owned_paths(paths, 'integration', registry))
    _, already_verified = formatter_inputs(p for p in paths if p not in integrated)
    return sorted(p for p in set(paths).difference(already_verified)
                  if p.endswith('.cs') or p.endswith('.axaml') and p.startswith('src/'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--jb', required=True)
    parser.add_argument('--patch', type=Path, required=True)
    parser.add_argument('--solution', default=SOLUTION)
    parser.add_argument('--owner', default='integration')
    parser.add_argument('--part', choices=('source', 'tests', 'all'), default='all')
    args = parser.parse_args()
    if git('status', '--porcelain', '--untracked-files=no'):
        raise RuntimeError('Automatic cleanup requires a clean tracked working tree')
    registry = json.loads((ROOT / 'build/modules.json').read_text())
    owned = owned_paths(git('ls-files', '-z').decode().split('\0'), args.owner, registry)
    if args.part != 'all':
        module = next(m for m in registry['modules'] if m['id'] == args.owner)
        roots = [str(PurePosixPath(p).parent) + '/' for p in
                 ([module['project']] if args.part == 'source' else [t['project'] for t in module['tests']])]
        owned = [p for p in owned if any(p.startswith(r) for r in roots)]
    paths = [p for p in owned if eligible(p)]
    allowed, formatted = formatter_inputs(owned)
    if not allowed:
        # A scoped inspection still needs its semantic model when there are no editable sources.
        if args.part != 'all':
            run('dotnet', 'build', args.solution, '-c', 'Debug', '-m:1')
        args.patch.write_bytes(b'')
        return
    with tempfile.NamedTemporaryFile(mode='w', encoding='utf-8', delete=False) as file:
        file.write('\n'.join(formatted))
        filelist = file.name
    try:
        candidate = converge(args.jb, paths, args.solution, filelist, allowed)
        if candidate:
            run('dotnet', 'build', args.solution, '-c', 'Release', '-m:1')
            if args.owner == 'integration':
                run('dotnet', 'build', 'tests/BookProof.SingleView.Tests', '-c', 'Release', '-m:1')
            run(*STYLE, '--check', '--files-from', filelist)
            if check_changes(allowed) != candidate:
                raise RuntimeError('Verification changed the candidate patch')
    finally:
        # Also retain a failed candidate, but CI must never push it.
        args.patch.write_bytes(git('diff', '--binary', 'HEAD'))
        Path(filelist).unlink(missing_ok=True)


if __name__ == '__main__':
    main()
