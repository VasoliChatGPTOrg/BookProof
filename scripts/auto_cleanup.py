#!/usr/bin/env python3
"""Run the deterministic first-party C# cleanup; never push or alter inspection policy."""
import argparse
from pathlib import Path, PurePosixPath
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
SOLUTION = 'BookProof.slnx'
DIAGNOSTICS = ('IDE0001', 'IDE0002', 'IDE0004', 'IDE0005', 'IDE0047')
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


def check_changes():
    # The only changes eligible for an automatic commit are modifications to
    # tracked, first-party C# files. Never commit data, project or policy files.
    records = git('diff', '--name-status', '--no-renames', '-z', 'HEAD').decode().split('\0')
    changes = list(zip(records[0::2], records[1::2]))
    forbidden = [(status, path) for status, path in changes if status != 'M' or not eligible(path)]
    if forbidden:
        raise RuntimeError(f'Cleanup touched excluded paths: {forbidden}')
    run('git', 'diff', '--check', 'HEAD')
    return git('diff', '--binary', 'HEAD')


def cleanup(jb, paths):
    # The semantic model is supplied by the normal serial Debug build.
    # Exact tracked paths avoid generated and third-party sources.
    solution_paths = [p for p in paths if p.startswith(('src/', 'tests/'))]
    run(jb, 'cleanupcode', SOLUTION, '--profile=BookProof Safe',
        '--include=' + ';'.join(solution_paths), '--no-updates')
    run('dotnet', 'format', 'style', SOLUTION, '--no-restore',
        '--severity', 'info', '--diagnostics', *DIAGNOSTICS,
        '--include', *solution_paths)
    # This repository-specific formatter owns the final layout/brace policy.
    run(sys.executable, 'scripts/format_code.py', '--write')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--jb', required=True)
    parser.add_argument('--patch', type=Path, required=True)
    args = parser.parse_args()
    if git('status', '--porcelain', '--untracked-files=no'):
        raise RuntimeError('Automatic cleanup requires a clean tracked working tree')
    paths = [p for p in git('ls-files', '-z').decode().split('\0') if eligible(p)]
    if not paths:
        raise RuntimeError('No eligible source files found')
    try:
        run('dotnet', 'build', SOLUTION, '-c', 'Debug', '-m:1')
        cleanup(args.jb, paths)
        first = check_changes()
        if first:
            # Rebuild before the next semantic pass; a changed generator or
            # linked source must not be analyzed using stale binaries.
            run('dotnet', 'build', SOLUTION, '-c', 'Debug', '-m:1')
            cleanup(args.jb, paths)
            if check_changes() != first:
                raise RuntimeError('Cleanup did not reach a fixed point after a second pass')
            run('dotnet', 'build', SOLUTION, '-c', 'Release', '-m:1')
            run('dotnet', 'build', 'tests/BookProof.SingleView.Tests', '-c', 'Release', '-m:1')
            run(sys.executable, 'scripts/format_code.py')
            if check_changes() != first:
                raise RuntimeError('Verification changed the candidate patch')
    finally:
        # Also retain a failed candidate, but CI must never push it.
        args.patch.write_bytes(git('diff', '--binary', 'HEAD'))


if __name__ == '__main__':
    main()
