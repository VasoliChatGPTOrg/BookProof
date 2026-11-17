"""Build and locate the repository's SDK-only C# metrics and style tool."""
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]


def command(dotnet=None):
    dotnet = dotnet or os.environ.get('BOOKPROOF_DOTNET') or shutil.which('dotnet')
    if not dotnet:
        raise SystemExit('Pass --dotnet or set BOOKPROOF_DOTNET to the .NET SDK executable.')
    project = ROOT / 'tools/BookProof.CodeMetrics/BookProof.CodeMetrics.csproj'
    result = subprocess.run([dotnet, 'build', str(project), '-c', 'Release', '--nologo', '-v:q'],
                            cwd=ROOT, capture_output=True, text=True)
    if result.returncode:
        sys.stderr.write(result.stdout + result.stderr)
        result.check_returncode()
    return [dotnet, str(project.parent / 'bin/Release/net11.0/BookProof.CodeMetrics.dll')]
