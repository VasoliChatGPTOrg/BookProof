#!/usr/bin/env python3
"""Build BookProof and render the real StudioWindow to PNG captures with a manifest and control reports.

    python3 scripts/capture_gui.py                     writes artifacts/gui-captures/
    python3 scripts/capture_gui.py --output DIR --no-build

Each capture has `<name>.png` and `<name>.tree.json` (bounds, state and accessible names of its named and
interactive controls). `manifest.json` lists every capture with its theme, size and the number of clipped and
unnamed interactive controls. Rendering uses Avalonia.Headless with Skia and needs no display.
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
TESTS = ROOT / 'tests/BookProof.App.Tests'
DEFAULT_OUTPUT = ROOT / 'artifacts/gui-captures'


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--output', type=Path, default=DEFAULT_OUTPUT, help='Capture directory; it is replaced')
    parser.add_argument('--no-build', action='store_true', help='Reuse the existing Release build of the GUI tests')
    parser.add_argument('--dotnet', help='.NET SDK executable')
    args = parser.parse_args()

    dotnet = args.dotnet or os.environ.get('BOOKPROOF_DOTNET') or shutil.which('dotnet')
    if not dotnet:
        raise SystemExit('Pass --dotnet or set BOOKPROOF_DOTNET to the .NET SDK executable.')
    output = args.output.resolve()
    if output.exists():
        shutil.rmtree(output)

    if not args.no_build:
        subprocess.run([dotnet, 'build', str(TESTS), '-c', 'Release', '--nologo', '-v:q'], cwd=ROOT, check=True)
    code = subprocess.call([dotnet, 'run', '--project', str(TESTS), '-c', 'Release', '--no-build', '--', '--capture-gui', str(output)], cwd=ROOT)

    manifest = output / 'manifest.json'
    if not manifest.is_file():
        raise SystemExit('The capture run wrote no manifest; see its output above.')
    captures = json.loads(manifest.read_text(encoding='utf-8'))['captures']
    print(f'{len(captures)} captures in {output}')
    for capture in captures:
        if capture['clippedControls'] or capture['unnamedInteractiveControls']:
            print(f'  {capture["name"]}: {capture["clippedControls"]} clipped, {capture["unnamedInteractiveControls"]} unnamed interactive controls')
    return code


if __name__ == '__main__':
    raise SystemExit(main())
