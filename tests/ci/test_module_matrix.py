"""MOD-23 (#666): surface each module in Actions and publish its verified cleanup immediately."""
import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from test_module_build import FIRST_COMMIT, inputs, module, package_repository, write_package
import module_build as build
import module_matrix as matrix


class ModuleMatrixTests(unittest.TestCase):
    def test_only_module_verification_policy_invalidates_the_module_cache(self):
        entry = module('A')
        files = inputs([entry])

        def version(changes):
            return build.plan({'schema': 1, 'modules': [entry]}, {**files, **changes})['modules'][0]['version']

        self.assertEqual(version({}), version({'.github/workflows/build.yml': ('100644', 'post-build')}))
        self.assertNotEqual(version({}), version({'.github/workflows/module.yml': ('100644', 'module-policy')}))

    def test_worker_rejects_an_upstream_receipt_from_a_different_dependency_build(self):
        entries = [module('A'), module('B', ['A']), module('C', ['B'])]
        composition = build.plan({'schema': 1, 'modules': entries}, inputs(entries))
        a, b, c = composition['modules']
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            upstream = root / matrix.UPSTREAM
            upstream.mkdir(parents=True)
            hashes = {}
            for entry in (a, b):
                package = upstream / build.package_name(entry)
                with zipfile.ZipFile(package, 'w') as archive:
                    write_package(archive, entry['id'], entry['version'], package_repository(FIRST_COMMIT))
                receipt = {'fingerprint': entry['fingerprint'], 'source_commit': FIRST_COMMIT,
                           'sha256': build.file_sha(package), 'tested_dependencies': hashes.copy()}
                package.with_suffix('.nupkg.json').write_text(json.dumps(receipt))
                hashes[entry['id']] = receipt['sha256']
            self.assertEqual(hashes, matrix.verified_upstream(root, composition, c))
            receipt['tested_dependencies'][a['id']] = '0' * 64
            package.with_suffix('.nupkg.json').write_text(json.dumps(receipt))
            with self.assertRaisesRegex(ValueError, b['id']):
                matrix.verified_upstream(root, composition, c)
