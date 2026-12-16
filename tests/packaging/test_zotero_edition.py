"""MOD-16 (#659): editions can omit the external provider or all reference tools."""

import json
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


class ZoteroEditionTests(unittest.TestCase):
    @staticmethod
    def desktop_items(*properties):
        result = subprocess.check_output([
            'dotnet', 'msbuild', 'src/BookProof.App', '-nologo', *properties,
            '-getItem:Compile,AdditionalFiles,EmbeddedResource,BookProofModuleReference',
        ], cwd=ROOT)
        items = json.loads(result)['Items']
        modules = {item['Identity'] for item in items['BookProofModuleReference']}
        files = {Path(item['Identity']).as_posix() for kind in ('Compile', 'AdditionalFiles', 'EmbeddedResource')
                 for item in items[kind]}
        return modules, files

    def test_desktop_provider_dialogs_follow_the_provider(self):
        # #659: removing only the provider keeps the local import and citation dialogs in both desktop compositions.
        full, included = self.desktop_items()
        offline, omitted = self.desktop_items('-p:BookProofIncludeZotero=false')
        # #659 (769eec3c). Only the full desktop host carries the native credential provider.
        self.assertEqual({'BookProof.Module.Zotero', 'BookProof.Module.Zotero.Desktop'}, full - offline)
        self.assertIn('BookProof.Module.References', offline)
        self.assertIn('References/ReferenceDialogs.cs', included & omitted)
        # #659 with the owner direction of 2026-12-15 under #644 (a module owns its dialogs): the local import and
        # citation dialogs ship in the References binary, which both compositions install, and no host compiles them.
        self.assertTrue((ROOT / 'src/BookProof.References/Dialogs/Library/ReferenceImportDialog.cs').is_file())
        self.assertFalse(any(path.startswith(('Dialogs/References/', 'Dialogs/Coordinates/')) for path in included | omitted))
        self.assertIn('References/ZoteroDialogs.cs', included - omitted)
        # #659: provider enumeration ships in the Zotero binary and must not be compiled again by either host.
        self.assertNotIn('References/ReferenceProviders.cs', included | omitted)
        # #645 and #659. Both feature registrations ship with their packages. Only the platform adapters remain here.
        self.assertNotIn('References/ZoteroModule.cs', included | omitted)
        self.assertNotIn('References/ReferencesModule.cs', included | omitted)
        self.assertTrue((ROOT / 'src/BookProof.Zotero/ZoteroModule.cs').is_file())
        self.assertTrue((ROOT / 'src/BookProof.References/ReferencesModule.cs').is_file())
        # The provider's dialogs ship in the Zotero binary, so they leave with the package that the offline host omits.
        self.assertTrue((ROOT / 'src/BookProof.Zotero/Dialogs/ZoteroLibraryDialog.cs').is_file())
        self.assertFalse(any('Zotero' in path for path in omitted))

    def test_desktop_cannot_reenable_the_provider_without_its_parent(self):
        # #659: an explicit provider switch cannot reintroduce code, catalogs or packages into a reduced desktop.
        modules, files = self.desktop_items('-p:BookProofIncludeReferences=false', '-p:BookProofIncludeZotero=true')
        self.assertIn('BookProof.Module.Core', modules)
        self.assertTrue(modules.isdisjoint({'BookProof.Module.Zotero', 'BookProof.Module.Zotero.Desktop', 'BookProof.Module.References'}))
        # #647 and #659 (bf8cd0d6, 9a429d0c, 020c6c0d). The required Ribbon package owns the
        # shared page. A reduced host still installs it without compiling a second copy.
        self.assertIn('BookProof.Module.Ribbon', modules)
        # #645 and #647. The module is shared with Reading. Full Studio retains only its catalog adapter.
        self.assertIn('Shell/Ribbon/RibbonHost.cs', files)
        self.assertNotIn('Shell/Ribbon/RibbonModule.cs', files)
        self.assertTrue((ROOT / 'src/BookProof.Ribbon/RibbonModule.cs').is_file())
        self.assertNotIn('Shell/Ribbon/ReferencesRibbon.cs', files)
        ribbon = ROOT / 'src/BookProof.Ribbon'
        items = subprocess.check_output(['dotnet', 'msbuild', str(ribbon), '-nologo', '-getItem:Compile'], cwd=ROOT)
        self.assertIn('ReferencesRibbon.cs', {item['Identity'] for item in json.loads(items)['Items']['Compile']})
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
