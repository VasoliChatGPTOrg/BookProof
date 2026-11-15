#!/usr/bin/env python3
"""Generate the same four-part version for filenames and .NET version metadata."""
import argparse
import os
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def build_version(base, build):
    if not re.fullmatch(r'\d+\.\d+\.\d+', base):
        raise ValueError('The base version must be major.minor.modification')
    parts = [int(part) for part in base.split('.')]
    if not isinstance(build, int) or not 0 <= build <= 65534 or any(part > 65534 for part in parts):
        raise ValueError('Each .NET version component must be between 0 and 65534')
    return '.'.join(map(str, [*parts, build]))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run-number', type=int, default=os.environ.get('GITHUB_RUN_NUMBER', '0'))
    parser.add_argument('--base-version')
    args = parser.parse_args()
    base = args.base_version or ET.parse(ROOT / 'src/BookProof.App/BookProof.App.csproj').findtext('.//Version')
    ref = os.environ.get('GITHUB_REF', '')
    if not args.base_version and ref.startswith('refs/tags/v'):
        base = ref.removeprefix('refs/tags/v')
    version = build_version(base, args.run_number)
    if output := os.environ.get('GITHUB_OUTPUT'):
        with Path(output).open('a', encoding='utf-8') as stream:
            stream.write('version=' + version + '\n')
    print(version)
