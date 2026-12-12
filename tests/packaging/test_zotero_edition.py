"""MOD-16 (#659): the composed application must work without shipping the optional Zotero package."""

from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


class ZoteroEditionTests(unittest.TestCase):
    def test_offline_references_in_the_edition_without_zotero(self):
        project = 'tests/BookProof.SingleView.Tests'
        with tempfile.TemporaryDirectory() as artifacts:
            subprocess.run(['dotnet', 'build', project, '-c', 'Release', '-m:1',
                            '--artifacts-path', artifacts, '-p:BookProofIncludeZotero=false'], cwd=ROOT, check=True)
            output = Path(artifacts) / 'bin' / 'BookProof.SingleView.Tests' / 'release'
            subprocess.run(['dotnet', str(output / 'BookProof.SingleView.Tests.dll'), '--without-zotero'],
                           cwd=ROOT, check=True)
