#!/usr/bin/env python3
"""Apply or verify the repository C# layout and control-flow rules."""
import argparse
import subprocess

from code_tools import ROOT, command

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--write', action='store_true', help='Apply fixes; otherwise verify without writing')
parser.add_argument('--dotnet', help='.NET SDK executable')
parser.add_argument('--files-from', help='Restrict formatting to explicit repository-relative files')
args = parser.parse_args()
raise SystemExit(subprocess.call(command(args.dotnet) + ['style', '--root', str(ROOT),
    '--write' if args.write else '--check'] + (['--files-from', args.files_from] if args.files_from else []), cwd=ROOT))
