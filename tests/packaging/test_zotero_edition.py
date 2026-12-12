"""MOD-16 (#659): editions can omit the external provider or all reference tools."""

import json
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


class ZoteroEditionTests(unittest.TestCase):
    def test_desktop_cannot_reenable_the_provider_without_its_parent(self):
        # #659: an explicit provider switch cannot reintroduce code, catalogs or packages into a reduced desktop.
        result = subprocess.check_output([
            'dotnet', 'msbuild', 'src/BookProof.App', '-nologo', '-p:BookProofIncludeReferences=false',
            '-p:BookProofIncludeZotero=true', '-getItem:Compile,AdditionalFiles,EmbeddedResource,BookProofModuleReference',
        ], cwd=ROOT)
        items = json.loads(result)['Items']
        modules = {item['Identity'] for item in items['BookProofModuleReference']}
        self.assertIn('BookProof.Module.Core', modules)
        self.assertTrue(modules.isdisjoint({'BookProof.Module.Zotero', 'BookProof.Module.References'}))
        files = {Path(item['Identity']).as_posix() for kind in ('Compile', 'AdditionalFiles', 'EmbeddedResource')
                 for item in items[kind]}
        self.assertEqual({'References/ReferenceCommands.cs'}, {path for path in files if path.startswith('References/')})
        self.assertFalse(any(path.startswith(('Dialogs/References/', 'Dialogs/Coordinates/', 'Studio/References/'))
                             for path in files))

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
