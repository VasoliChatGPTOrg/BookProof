#!/usr/bin/env python3
"""Apply or verify the repository C# layout and control-flow rules."""
import argparse
import json
from pathlib import Path
import subprocess
import tempfile

from auto_cleanup import git, integration_format_paths
from code_tools import ROOT, command

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--write', action='store_true', help='Apply fixes; otherwise verify without writing')
parser.add_argument('--dotnet', help='.NET SDK executable')
scope = parser.add_mutually_exclusive_group()
scope.add_argument('--files-from', help='Restrict formatting to explicit repository-relative files')
scope.add_argument('--integration', action='store_true', help='Skip paths already checked by verified module cleanup')
args = parser.parse_args()
style = command(args.dotnet) + ['style', '--root', str(ROOT), '--write' if args.write else '--check']
if args.integration:
    registry = json.loads((ROOT / 'build/modules.json').read_text())
    tracked = git('ls-files', '-z', '--', 'src', 'tests', 'tools').decode().split('\0')
    with tempfile.TemporaryDirectory() as temporary:
        filelist = Path(temporary) / 'integration-format.txt'
        filelist.write_text('\n'.join(integration_format_paths(tracked, registry)), encoding='utf-8')
        raise SystemExit(subprocess.call(style + ['--files-from', str(filelist)], cwd=ROOT))
if args.files_from:
    style.extend(['--files-from', args.files_from])
raise SystemExit(subprocess.call(style, cwd=ROOT))
