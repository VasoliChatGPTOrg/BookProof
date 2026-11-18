#!/usr/bin/env python3
"""Compare syntax tokens and line density; byte counts are secondary measurements."""
import argparse
import json
from pathlib import Path
import subprocess

from code_tools import command

ROOT = Path(__file__).resolve().parents[1]


def scope(path):
    parts = path.parts
    if set(parts) & {'Assets', 'bin', 'obj', '__pycache__'}:
        return None
    if parts[0] == 'src' and path.suffix in {'.cs', '.axaml', '.resx', '.json'}:
        return 'application'
    if parts[0] == 'docs' and path.suffix == '.md':
        return 'documentation'
    if parts[0] == 'tests' and path.suffix in {'.cs', '.py', '.ps1'}:
        return 'tests'
    return None


def measure(baseline=None):
    if baseline:
        names = subprocess.check_output(['git', 'ls-tree', '-rz', '--name-only', baseline, '--', 'src', 'docs', 'tests'], cwd=ROOT).decode().split('\0')
        paths = [Path(name) for name in names if name]
    else:
        paths = [path.relative_to(ROOT) for folder in ('src', 'docs', 'tests') for path in (ROOT / folder).rglob('*') if path.is_file()]
    result = {name: dict(files=0, bytes=0, nonblank_lines=0, nonwhitespace_characters=0) for name in ('application', 'documentation', 'tests')}
    for path in paths:
        group = scope(path)
        if not group:
            continue
        data = subprocess.check_output(['git', 'show', f'{baseline}:{path.as_posix()}'], cwd=ROOT) if baseline else (ROOT / path).read_bytes()
        values = result[group]
        values['files'] += 1
        values['bytes'] += len(data)
        text = data.decode('utf-8')
        values['nonblank_lines'] += sum(bool(line.strip()) for line in text.splitlines())
        values['nonwhitespace_characters'] += sum(not char.isspace() for char in text)
    return result


def reduction(before, after):
    return round(100 * (1 - after / before), 2) if before else None


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True, help='Commit before the refactor')
    parser.add_argument('--dotnet', help='.NET SDK executable')
    parser.add_argument('--line-limit', type=int, default=40, help='Soft syntax-token limit per code line')
    args = parser.parse_args()
    tokens = json.loads(subprocess.check_output(command(args.dotnet) + ['--root', str(ROOT),
        '--baseline', args.baseline, '--line-limit', str(args.line_limit)]))
    before, after = measure(args.baseline), measure()
    for group in ('application', 'tests'):
        before[group].update(tokens['before'][group])
        after[group].update(tokens['after'][group])
    print(json.dumps({name: {'before': before[name], 'after': after[name],
        **({'token_reduction_percent': reduction(before[name]['syntax_tokens'], after[name]['syntax_tokens'])}
            if name != 'documentation' else {}),
        'byte_reduction_percent': reduction(before[name]['bytes'], after[name]['bytes'])}
        for name in before}, indent=2))
