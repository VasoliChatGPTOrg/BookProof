#!/usr/bin/env python3
"""Publish the WebAssembly build as a static site and a versioned ZIP.

    python3 scripts/publish_browser.py --version 0.3.0.700 --output artifacts/browser

Writes <output>/site (what a static host serves) and <output>/BookProof-<version>-browser.zip. The site uses only
relative URLs, so it runs under any path, for example /BookProof/app/ on GitHub Pages. It needs the wasm-tools and
wasm-tools workload. To try it locally: `python3 -m http.server --directory <output>/site`.
"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import zipfile

import bundled_notices

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / 'src/BookProof.Browser'
REPOSITORY = 'https://github.com/VasoliChatGPTOrg/BookProof'
# The static host compresses on the fly; the precompressed copies would triple the upload.
PRECOMPRESSED = ('.br', '.gz')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--version', default='0.3.0', help='Four-part build version')
    parser.add_argument('--output', type=Path, default=ROOT / 'artifacts/browser')
    parser.add_argument('--commit', default=os.environ.get('GITHUB_SHA', 'unknown'), help='Source commit recorded in the site')
    parser.add_argument('--dotnet', default=os.environ.get('BOOKPROOF_DOTNET') or shutil.which('dotnet'))
    args = parser.parse_args()
    if not args.dotnet:
        raise SystemExit('Pass --dotnet or set BOOKPROOF_DOTNET to the .NET SDK executable.')

    output = args.output.resolve()
    published = output / 'publish'
    site = output / 'site'
    for directory in (published, site):
        if directory.exists():
            shutil.rmtree(directory)
    subprocess.run([args.dotnet, 'publish', str(PROJECT), '-c', 'Release', '-o', str(published), '--nologo',
                    f'-p:BuildVersion={args.version}'], cwd=ROOT, check=True)

    shutil.copytree(published / 'wwwroot', site, ignore=lambda _, names: [name for name in names if name.endswith(PRECOMPRESSED)])
    # AGPL-3.0: everyone who uses the site can find the licence, the notices and the exact corresponding source.
    shutil.copyfile(ROOT / 'LICENSE', site / 'LICENSE.txt')
    shutil.copyfile(ROOT / 'THIRD-PARTY-NOTICES.md', site / 'THIRD-PARTY-NOTICES.md')
    bundled_notices.write(site)
    (site / 'SOURCE.txt').write_text(
        f'BookProof {args.version}\nLicence: AGPL-3.0-only (LICENSE.txt)\nCorresponding source: {REPOSITORY}/tree/{args.commit}\n',
        encoding='utf-8')
    # GitHub Pages must not run Jekyll, which would drop the _framework directory.
    (site / '.nojekyll').write_text('', encoding='utf-8')

    archive = output / f'BookProof-{args.version}-browser.zip'
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED) as bundle:
        for path in sorted(site.rglob('*')):
            if path.is_file():
                bundle.write(path, path.relative_to(site))
    size = sum(path.stat().st_size for path in site.rglob('*') if path.is_file())
    print(f'Site: {site} ({size / 1_000_000:.1f} MB in {sum(1 for _ in site.rglob("*"))} entries)')
    print(f'Archive: {archive} ({archive.stat().st_size / 1_000_000:.1f} MB)')


if __name__ == '__main__':
    main()
