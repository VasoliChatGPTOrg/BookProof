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

LEXICON = 'Vipl.BookProof.App.Lexicon.DictionaryModule'
REFERENCES = 'Vipl.BookProof.App.References.ReferencesModule'
ZOTERO = 'Vipl.BookProof.App.References.ZoteroModule'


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
        for host in ('BookProof.App', 'BookProof.SingleView'):
            with self.subTest(host=host), tempfile.TemporaryDirectory() as directory:
                full = self.manifest(host, directory)
                self.assertEqual([LEXICON, REFERENCES, ZOTERO], full)
                # #646: the offline matrix must see the exact same registrations in the same order as MSBuild.
                self.assertEqual(full, list(studio_modules()))
                self.assertEqual([LEXICON, REFERENCES], self.manifest(host, directory, 'Zotero'))
                self.assertEqual([LEXICON], self.manifest(host, directory, 'References'))
                self.assertEqual([], self.manifest(host, directory, 'References', 'Lexicon'))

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
        return types
