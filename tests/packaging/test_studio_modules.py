"""MOD-02 (#645) keeps the desktop and single-view composition tied to the enabled packages."""
import json
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from command_matrix import studio_modules

RIBBON = 'Vipl.BookProof.Ribbon.RibbonModule'
# #645, #647 and #648. Keep the exact required session order independent of the MSBuild implementation.
SERVICES = ('Automation', 'Navigation', 'Proofing', 'RichContent', 'Review', 'Synchronization', 'EpubStructure',
            'PdfEvidence', 'PrintSetup', 'Publishing', 'DocumentSurfaces', 'SourceEditing', 'Shell', 'Formatting',
            'Reading', 'Findings')
REQUIRED = [RIBBON, *(f'Vipl.BookProof.{name}.{name}Module' for name in SERVICES)]
WORKSPACES = ('Edit', 'Compare', 'Reading', 'Print', 'Structure', 'Review', 'Publishing', 'Styles',
              'References', 'Accessibility', 'Automation', 'Designer')
# #647: Structure is a reserved namespace in Visual Basic (CA1716). Keep the stable workspace ID.
NAMESPACES = {'Structure': 'BookStructure'}
LAYOUTS = [f'Vipl.BookProof.Workspaces.{NAMESPACES.get(name, name)}.{name}WorkspaceModule' for name in WORKSPACES]
LEXICON = 'Vipl.BookProof.Lexicon.DictionaryModule'
REFERENCES = 'Vipl.BookProof.References.ReferencesModule'
ZOTERO = 'Vipl.BookProof.Zotero.ZoteroModule'


class StudioModuleTests(unittest.TestCase):
    def test_startup_depends_on_the_module_contract(self):
        # #645: a feature must not require another constructor or conditional in handwritten startup code.
        startup = ROOT / 'src/BookProof.App/Startup'
        names = [re.escape(name.rsplit('.', 1)[1]) for name in studio_modules()]
        concrete = re.compile(r'\b(?:' + '|'.join(names) + r')\b')
        for source in startup.rglob('*.cs'):
            self.assertNotRegex(source.read_text(encoding='utf-8'), concrete, source.name)

    def test_both_hosts_compose_exactly_the_enabled_modules(self):
        # #645/#659: switching editions in the same output folder must remove stale registrations.
        # bc41a137 added mandatory Findings to d914872f's host list. #647 adds a layout for
        # each workspace. Edit and Compare are required for mode fallback. Preserve fe54f9f4's exact checks for each removal.
        # #647 adds the shared Ribbon service to both manifests. All optional layout checks from 44dd63a6 still apply.
        for host in ('BookProof.App', 'BookProof.SingleView'):
            with self.subTest(host=host), tempfile.TemporaryDirectory() as directory:
                full = self.manifest(host, directory)
                self.assertEqual([*REQUIRED, *LAYOUTS, LEXICON, REFERENCES, ZOTERO], full)
                # #646: the offline matrix must see the exact same registrations in the same order as MSBuild.
                self.assertEqual(full, list(studio_modules()))
                # #662/#683. Removing the dashboard also removes its layout on either host.
                publishing = {'Vipl.BookProof.Publishing.PublishingModule',
                              'Vipl.BookProof.Workspaces.Publishing.PublishingWorkspaceModule'}
                self.assertEqual([name for name in full if name not in publishing],
                                 self.manifest(host, directory, 'Publishing'))
                self.assertEqual([*REQUIRED, *LAYOUTS, LEXICON, REFERENCES], self.manifest(host, directory, 'Zotero'))
                self.assertEqual([*REQUIRED, *LAYOUTS, LEXICON], self.manifest(host, directory, 'References'))
                self.assertEqual([*REQUIRED, *LAYOUTS], self.manifest(host, directory, 'References', 'Lexicon'))
                switches = [name + 'Workspace' for name in WORKSPACES]
                self.assertEqual([*REQUIRED, *LAYOUTS[:2]], self.manifest(host, directory, 'References', 'Lexicon', *switches))
                for switch, excluded in zip(switches, LAYOUTS, strict=True):
                    with self.subTest(disabled=switch):
                        expected = full if excluded in LAYOUTS[:2] else [name for name in full if name != excluded]
                        self.assertEqual(expected, self.manifest(host, directory, switch))
                self.assertEqual(full, self.manifest(host, directory))

    def manifest(self, host, directory, *disabled):
        output = subprocess.check_output([
            'dotnet', 'msbuild', 'src/' + host, '-nologo', '-p:TargetFramework=net11.0',
            f'-p:IntermediateOutputPath={directory}/', '-t:GenerateStudioModules',
            '-getItem:Compile,BookProofModuleReference', *[f'-p:BookProofInclude{name}=false' for name in disabled],
        ], cwd=ROOT)
        items = json.loads(output)['Items']
        manifest = Path(directory) / 'FullStudioModules.g.cs'
        self.assertEqual(1, sum(Path(item['FullPath']) == manifest for item in items['Compile']))
        types = re.findall(r'new global::([\w.]+)\(\)', manifest.read_text(encoding='utf-8-sig'))
        self.assertEqual([item['StudioModule'] for item in items['BookProofModuleReference'] if 'StudioModule' in item], types)
        # #659. The same switches exclude both the native adapters and the feature constructors on either host.
        expected = ['Vipl.BookProof.App.Shell.Ribbon.RibbonHost']
        if REFERENCES in types:
            expected.append('Vipl.BookProof.App.References.ReferenceDialogs')
        if ZOTERO in types:
            expected.append('Vipl.BookProof.App.References.ZoteroDialogs')
        self.assertEqual(expected, re.findall(r'global::([\w.]+)\.Register', manifest.read_text(encoding='utf-8-sig')))
        return types
