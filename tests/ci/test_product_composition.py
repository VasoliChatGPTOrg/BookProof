"""Platform restore evidence for MOD-21 #664 and the single locked composition in #675."""
import base64
import hashlib
from pathlib import Path
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from product_composition import resolved_modules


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

    # #675. All four heads retain a manifest after their real build, including the per-RID desktop matrix.
    def test_all_platforms_record_package_evidence(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        calls = workflow.split('uses: ./.github/actions/product-composition')[1:]
        self.assertCountEqual(['App', 'Android', 'Browser', 'iOS'],
                              [block.split('platform: ', 1)[1].splitlines()[0] for block in calls])
        self.assertIn('platform: App\n          runtime: ${{ matrix.rid }}', workflow)
