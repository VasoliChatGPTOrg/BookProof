"""#670: the module matrix must distinguish measured work from reuse and preserve failing gates."""
from contextlib import redirect_stdout
import io
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from test_module_build import FIRST_COMMIT, module
import module_build as build
import module_matrix as matrix
import scoped_quality


class ModuleTimingTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.summary = self.root / 'summary.md'
        self.candidate = module('A')
        self.owner = self.candidate['id']
        (self.root / build.WORK / 'feed').mkdir(parents=True)
        self.enterContext(patch.dict(os.environ, MODULE_ID=self.owner, GITHUB_STEP_SUMMARY=str(self.summary)))
        self.enterContext(redirect_stdout(io.StringIO()))

    # #670: outer quality and packaging timers overlap their child phases and must not be added twice.
    def test_only_the_matrix_owners_leaf_phases_count_runner_time(self):
        with patch('module_build.time') as clock:
            clock.monotonic.side_effect = [0, 5, 95, 100, 101, 103]
            with build.module_stage(self.owner, 'source quality'):
                with build.module_stage(self.owner, 'InspectCode', 'source'):
                    pass
            with build.module_stage('BookProof.Module.B', 'InspectCode', 'tests'):
                pass
        self.assertEqual('| source | InspectCode | 90.00 | 1.500 | finished |\n', self.summary.read_text())

    # #670 and #667: packaging and test builds cannot be billed as test execution, even with multiple hosts.
    def test_package_and_each_binary_test_host_have_distinct_rows(self):
        self.candidate['tests'].append({'kind': 'test', 'project': 'tests/Headless/Checks.csproj'})
        package = self.root / build.WORK / 'feed' / build.package_name(self.candidate)
        package.touch()
        with (patch.object(build, 'invoke'), patch.object(build, 'inspect_projects'),
              patch.object(build, 'package_matches', return_value=True)):
            self.assertEqual(package, build.build_one(self.root, self.candidate, 'jb', self.root / 'reports',
                                                      source_commit=FIRST_COMMIT))
        rows = [row.split(' | ')[:2] for row in self.summary.read_text().splitlines()
                if row.endswith('| finished |')]
        self.assertEqual([['| source', 'Release build'], ['| source', 'Pack and verify'],
                          ['| test project 1', 'Release build'], ['| test project 1', 'Run tests'],
                          ['| test project 2', 'Release build'], ['| test project 2', 'Run tests']], rows)

    # #670: failures in the SARIF gate are part of inspection and must still prevent packaging.
    def test_inspection_failure_identifies_its_phase_and_stops_the_build(self):
        def invoke(root, *args):
            if 'scripts/auto_cleanup.py' in args:
                Path(args[args.index('--patch') + 1]).write_bytes(b'')
            if '.github/actions/verification-summary/sarif.cjs' in args:
                raise RuntimeError('inspection refused')

        with patch('module_build.invoke', side_effect=invoke) as commands:
            with self.assertRaisesRegex(RuntimeError, 'inspection refused'):
                build.build_one(self.root, self.candidate, 'jb', self.root / 'reports', 'codeql',
                                source_commit=FIRST_COMMIT)
        report = self.summary.read_text()
        self.assertIn('| source | Cleanup and Debug build |', report)
        self.assertRegex(report, r'\| source \| InspectCode \| .* \| failed \|')
        self.assertNotIn('Pack and verify', report)
        self.assertEqual(3, commands.call_count)

    # #670: the subprocess running Qodana and CodeQL contributes to the same job summary in order.
    def test_codeql_traced_build_and_analysis_have_separate_outcomes(self):
        args = ['scoped_quality.py', 'module', '--owner', self.owner, '--part', 'tests',
                '--output', str(self.root / 'reports'), '--codeql', 'codeql', '--solution', 'test.slnx']
        with (patch('sys.argv', args), patch.object(scoped_quality, 'ROOT', self.root),
              patch.object(scoped_quality, 'config', return_value='config'),
              patch.object(scoped_quality, 'run_qodana'),
              patch.object(scoped_quality, 'run', side_effect=[None, None, RuntimeError('SARIF failed')])):
            with self.assertRaisesRegex(RuntimeError, 'SARIF failed'):
                scoped_quality.main()
        rows = [line.split(' | ') for line in self.summary.read_text().splitlines()]
        self.assertEqual(['Qodana', 'CodeQL traced build', 'CodeQL analysis'], [row[1] for row in rows])
        self.assertEqual(['finished |', 'finished |', 'failed |'], [row[-1] for row in rows])
        self.assertTrue(all(row[0] == '| tests' for row in rows))

    # #670 and #666: a valid package receipt means no fresh work. A miss must never make that claim.
    def test_cache_reuse_never_invents_zero_duration_measurements(self):
        with (patch('sys.argv', ['module_matrix.py', 'status', '--module', self.owner]),
              patch.object(build, 'tracked', return_value={}),
              patch.object(build, 'plan', return_value={'modules': [self.candidate]}),
              patch.object(matrix, 'verified_upstream', return_value={}),
              patch.object(matrix, 'output') as output,
              patch.object(build, 'cached_receipt', side_effect=[None, {'sha256': 'verified'}])):
            matrix.main()
            output.assert_called_with('verified', 'false')
            self.assertFalse(self.summary.exists())
            matrix.main()
            output.assert_called_with('verified', 'true')
        self.assertIn('Reused a verified package', self.summary.read_text())
        self.assertNotIn('|', self.summary.read_text())
