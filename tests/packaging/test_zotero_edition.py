"""MOD-16 (#659): the composed application must work without shipping the optional Zotero package."""

from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


class ZoteroEditionTests(unittest.TestCase):
    def test_offline_references_in_the_edition_without_zotero(self):
        self.run_edition('BookProofIncludeZotero', '--without-zotero')

    # #659: remove the entire provider dependency chain and verify a saved citation round trip.
    def test_reference_data_in_the_edition_without_reference_tools(self):
        self.run_edition('BookProofIncludeReferences', '--without-references')

    @staticmethod
    def run_edition(feature, mode):
        project = 'tests/BookProof.SingleView.Tests'
        with tempfile.TemporaryDirectory() as artifacts:
            subprocess.run(['dotnet', 'build', project, '-c', 'Release', '-m:1',
                            '--artifacts-path', artifacts, f'-p:{feature}=false'], cwd=ROOT, check=True)
            output = Path(artifacts) / 'bin' / 'BookProof.SingleView.Tests' / 'release'
            subprocess.run(['dotnet', str(output / 'BookProof.SingleView.Tests.dll'), mode],
                           cwd=ROOT, check=True)
