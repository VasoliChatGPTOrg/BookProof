"""Platform restore evidence for MOD-21 #664 and the single locked composition in #675."""
import base64
import hashlib
import json
from pathlib import Path
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from product_composition import resolved_modules, verify_edition


class PlatformComposition(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.feed = Path(directory.name)
        data = b'locked package bytes'
        self.archive = self.feed / 'core.nupkg'
        self.archive.write_bytes(data)
        self.entry = {'id': 'BookProof.Module.Core', 'version': '1.0.0-ci.habc', 'package': self.archive.name,
                      'source_commit': 'a' * 40, 'sha256': hashlib.sha256(data).hexdigest()}
        self.lock = {'modules': [self.entry, {'id': 'BookProof.Module.Print'}]}
        self.registry = {'modules': [{'project': 'src/BookProof.Core/BookProof.Core.csproj'}]}
        self.name = self.entry['id'] + '/' + self.entry['version']
        self.package = {'type': 'package', 'sha512': base64.b64encode(hashlib.sha512(data).digest()).decode('ascii')}
        self.assets = {
            'targets': {'net11.0': {self.name: {}}, 'net11.0/win-x64': {self.name: {}}},
            'libraries': {self.name: self.package},
        }

    def resolve(self, runtime=''):
        return resolved_modules(self.assets, self.lock, self.registry, self.feed, runtime)

    # #664. The platform uses only its own assets. A package may be shared between targets and built at an earlier SHA.
    def test_lock_is_filtered_to_the_selected_restore(self):
        targets, modules = self.resolve()
        self.assertEqual(['net11.0', 'net11.0/win-x64'], list(targets))
        self.assertEqual([{k: v for k, v in self.entry.items() if k != 'package'}], modules)
        self.assertEqual({'net11.0/win-x64': ['BookProof.Module.Core']}, self.resolve('win-x64')[0])
        with self.assertRaisesRegex(ValueError, 'No restore target'):
            self.resolve('win-arm64')

    # #664. Project references to the platform host remain valid. A source module would bypass its verified archive.
    def test_source_module_is_rejected_even_with_windows_paths(self):
        project = {'type': 'project', 'msbuildProject': '../BookProof.SingleView/BookProof.SingleView.csproj'}
        self.assets['libraries']['BookProof/1.0.0'] = project
        self.assets['targets']['net11.0']['BookProof/1.0.0'] = {}
        self.assertEqual(1, len(self.resolve()[1]))
        project['msbuildProject'] = r'..\BookProof.Core\BookProof.Core.csproj'
        with self.assertRaisesRegex(ValueError, 'restored from source'):
            self.resolve()

    # #663 and #664. Equal version labels alone cannot prove that restore consumed the tested bytes.
    def test_mismatched_versions_feed_and_restore_hashes_are_rejected(self):
        self.entry['version'] = '1.0.0-ci.hdef'
        with self.assertRaisesRegex(ValueError, 'Unverified module'):
            self.resolve()
        self.entry['version'] = '1.0.0-ci.habc'
        self.package['sha512'] = 'another-archive'
        with self.assertRaisesRegex(ValueError, 'different archive'):
            self.resolve()
        self.archive.write_bytes(b'replaced')
        with self.assertRaisesRegex(ValueError, 'archive changed'):
            self.resolve()

    # #671/#675. A single-view restore must have the print controls but neither the desktop
    # engine nor the native credential adapters. Successful restoration of another RID cannot hide gaps.
    def test_full_runtime_modules_are_checked_for_each_platform_target(self):
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        desktop = {module['id'] for module in registry['modules']} - {'BookProof.Module.Generators'}
        portable = desktop - {'BookProof.Module.Print', 'BookProof.Module.Zotero.Desktop'}
        verify_edition('App', {'net11.0/win-x64': desktop | {'BookProof.Module.Generators'}}, registry)
        for platform in ('Android', 'Browser', 'iOS'):
            with self.subTest(platform=platform):
                verify_edition(platform, {'portable': portable}, registry)
                with self.assertRaisesRegex(ValueError, 'unexpected modules.*BookProof.Module.Print'):
                    verify_edition(platform, {'portable': desktop}, registry)
        incomplete = portable - {'BookProof.Module.PrintSetup'}
        with self.assertRaisesRegex(ValueError, 'arm64: missing modules.*BookProof.Module.PrintSetup'):
            verify_edition('Android', {'x64': portable, 'arm64': incomplete}, registry)
        with self.assertRaisesRegex(ValueError, 'missing modules.*BookProof.Module.Print'):
            verify_edition('App', {'win-x64': portable}, registry)

    # #671/#672. A transitive editor package would defeat the trimmed reader even if it was verified.
    def test_reading_restore_matches_the_declared_contract(self):
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        reader = next(item for item in registry['contracts'] if item['id'] == 'reading-edition')
        packages = set(reader['dependencies'])
        verify_edition('Reading.Contracts', {'linux-x64': packages}, registry)
        with self.assertRaisesRegex(ValueError, 'unexpected modules.*EditorSurfaces'):
            verify_edition('Reading.Contracts', {'linux-x64': packages | {'BookProof.Module.EditorSurfaces'}}, registry)

    # #675. All four heads retain a manifest after their real build, including the per-RID desktop matrix.
    def test_all_platforms_record_package_evidence(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        calls = workflow.split('uses: ./.github/actions/product-composition')[1:]
        self.assertCountEqual(['App', 'Android', 'Browser', 'iOS'],
                              [block.split('platform: ', 1)[1].splitlines()[0] for block in calls])
        self.assertIn('platform: App\n          runtime: ${{ matrix.rid }}', workflow)
