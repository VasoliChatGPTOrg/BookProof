"""MOD-29 #673. All Full packages must have the same verified identity before promotion."""
import unittest

from test_module_build import FIRST_COMMIT, SECOND_COMMIT
from package import RUNTIMES
from release_composition import release_components, module_inventory


class ReleaseComposition(unittest.TestCase):
    def setUp(self):
        self.core = {'id': 'BookProof.Module.Core', 'version': '1.0.0-ci.haa', 'sha256': 'a' * 64, 'source_commit': FIRST_COMMIT}
        self.entries = {}
        for key in [*RUNTIMES, 'Android', 'Browser', 'iossimulator-arm64']:
            platform = 'App' if key in RUNTIMES else 'iOS' if key == 'iossimulator-arm64' else key
            self.entries[key] = {
                'schema': 1, 'edition': 'Full', 'platform': platform, 'version': '1.2.3.4', 'commit': SECOND_COMMIT,
                'targets': {'net11.0/' + key: [self.core['id']]}, 'modules': [self.core.copy()], 'composition_sha256': 'c' * 64,
            }

    def resolve(self):
        return release_components(self.entries, '1.2.3.4', SECOND_COMMIT)

    # #673 and #664. Desktop-only modules may be absent on mobile. Reused modules keep their own source provenance.
    def test_platform_specific_module_and_shared_package(self):
        desktop = self.entries['win-x64']
        engine = dict(self.core, id='BookProof.Module.Print', source_commit=SECOND_COMMIT)
        desktop['modules'].append(engine)
        desktop['targets']['net11.0/win-x64'].append(engine['id'])
        self.assertEqual([self.core, engine], self.resolve())
        inventory = module_inventory(self.resolve(), '1.2.3.4', SECOND_COMMIT)
        self.assertEqual(2, len(inventory['components']))
        self.assertTrue(inventory['components'][0]['externalReferences'][0]['url'].endswith(FIRST_COMMIT))

    # #673. A draft cannot promote an incomplete set or mix unrelated build outputs, even with the same product version.
    def test_failed_promotion_for_mixed_evidence(self):
        entry = self.entries['Android']
        for field, value in [('composition_sha256', 'e' * 64), ('commit', FIRST_COMMIT), ('edition', 'Reading'),
                             ('modules', [dict(self.core, sha256='b' * 64)]), ('targets', {})]:
            with self.subTest(field=field):
                self.entries['Android'] = {**entry, field: value}
                with self.assertRaises(ValueError):
                    self.resolve()
        del self.entries['Android']
        with self.assertRaisesRegex(ValueError, 'missing platform'):
            self.resolve()
