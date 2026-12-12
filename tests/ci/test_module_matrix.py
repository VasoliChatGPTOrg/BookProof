"""MOD-23 (#666): surface each module in Actions and publish its verified cleanup immediately."""
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zipfile

from test_module_build import FIRST_COMMIT, ROOT, inputs, module, package_repository
import auto_cleanup
import module_build as build
import module_matrix as matrix
import publish_module_cleanup as publisher


class ModuleMatrixTests(unittest.TestCase):
    def test_every_module_runs_once_and_consumers_wait_only_for_their_producers(self):
        registry = json.loads((ROOT / build.REGISTRY).read_text())
        composition = build.plan(registry, build.tracked(ROOT))
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        self.assertIn(matrix.workflow_jobs(composition), workflow)
        jobs = matrix.job_graph(composition)
        members = [name for _, _, group in jobs for name in group]
        self.assertCountEqual([m['id'] for m in composition['modules']], members)
        by_id = {m['id']: m for m in composition['modules']}
        for _, requires, group in jobs:
            upstream = [name for job, _, parents in jobs if job in requires for name in parents]
            for name in group:
                self.assertCountEqual(by_id[name]['resolved_dependencies'], upstream)
        self.assertIn('fail-fast: false', matrix.workflow_jobs(composition))
        self.assertEqual([], matrix.job_graph({'modules': []}))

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
                    archive.writestr(entry['id'] + '.nuspec', '<package><metadata><id>' + entry['id'] +
                                     '</id><version>' + entry['version'] + '</version>' +
                                     package_repository(FIRST_COMMIT) + '</metadata></package>')
                receipt = {'fingerprint': entry['fingerprint'], 'source_commit': FIRST_COMMIT,
                           'sha256': build.file_sha(package), 'tested_dependencies': hashes.copy()}
                package.with_suffix('.nupkg.json').write_text(json.dumps(receipt))
                hashes[entry['id']] = receipt['sha256']
            self.assertEqual(hashes, matrix.verified_upstream(root, composition, c))
            receipt['tested_dependencies'][a['id']] = '0' * 64
            package.with_suffix('.nupkg.json').write_text(json.dumps(receipt))
            with self.assertRaisesRegex(ValueError, b['id']):
                matrix.verified_upstream(root, composition, c)

    def test_publisher_accepts_independent_branch_updates_and_refuses_changed_module_inputs(self):
        for changed, should_push in (('B', True), ('A', False)):
            with self.subTest(changed=changed), tempfile.TemporaryDirectory() as tmp:
                root = Path(tmp) / 'repo'
                root.mkdir()

                def git(*args):
                    return subprocess.check_output(['git', *args], cwd=root, stderr=subprocess.PIPE)

                git('init', '-q', '-b', 'main')
                git('config', 'user.name', 'test')
                git('config', 'user.email', 'test@example.org')
                entries = [module('A'), module('B')]
                (root / 'build').mkdir()
                (root / build.REGISTRY).write_text(json.dumps({'schema': 1, 'modules': entries}))
                for entry in entries:
                    for project in [entry['project'], entry['tests'][0]['project']]:
                        path = root / project
                        path.parent.mkdir(parents=True)
                        path.write_text('<Project/>')
                    (root / entry['project']).with_suffix('.cs').write_text('class Original {}\n')
                git('add', '.')
                git('commit', '-qm', 'original')
                original = git('rev-parse', 'HEAD').decode().strip()
                remote = Path(tmp) / 'remote.git'
                git('clone', '-q', '--bare', '.', str(remote))
                git('remote', 'add', 'origin', str(remote))
                source = (root / entries[0]['project']).with_suffix('.cs')
                source.write_text('class Formatted {}\n')
                patches = Path(tmp) / 'patches' / entries[0]['id']
                patches.mkdir(parents=True)
                (patches / 'source.patch').write_bytes(git('diff'))
                (patches / 'source.ready').write_text('verified\n')
                git('restore', '.')
                changed_file = (root / next(m['project'] for m in entries if m['id'].endswith('.' + changed))).with_suffix('.cs')
                changed_file.write_text('class Concurrent {}\n')
                git('commit', '-qam', 'parallel edit')
                newer = git('rev-parse', 'HEAD').decode().strip()
                git('push', 'origin', 'main')
                git('checkout', '-q', '--detach', original)
                with patch.object(publisher, 'ROOT', root), patch.object(auto_cleanup, 'ROOT', root):
                    publisher.publish(patches.parent, entries[0]['id'], 'refs/heads/main', original)
                tip = git('ls-remote', 'origin', 'refs/heads/main').decode().split()[0]
                self.assertEqual(should_push, tip != newer)
                self.assertEqual(b'class Concurrent {}\n', git('show', tip + ':' + changed_file.relative_to(root).as_posix()))
                if should_push:
                    self.assertEqual(b'class Formatted {}\n', git('show', tip + ':' + source.relative_to(root).as_posix()))
