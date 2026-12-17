"""#670: the module matrix must distinguish measured work from reuse and preserve failing gates."""
from contextlib import redirect_stdout
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from test_module_build import FIRST_COMMIT, module
import module_build as build
import module_matrix as matrix
import module_timings as timings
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


class MatrixReportTests(unittest.TestCase):
    """#670 extends 8319eb6a across runners without changing per-module verification."""

    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.logs = Path(directory.name)

    @staticmethod
    def job(identifier, start=0, end=20, conclusion='success', check='success'):
        return {
            'id': identifier, 'name': f'BookProof.Module.M{identifier} / Cleanup, quality, tests and package',
            'run_id': 7, 'run_attempt': 1, 'head_sha': FIRST_COMMIT, 'conclusion': conclusion,
            'started_at': f'2026-12-13T05:00:{start:02}Z',
            'completed_at': f'2026-12-13T05:00:{end:02}Z' if end is not None else None,
            'steps': [
                {'name': 'Clean, inspect, build and test the module', 'conclusion': check},
                {'name': 'Verify cached package and its tested dependencies', 'conclusion': 'success'},
                {'name': 'Publish verified package for dependent modules', 'conclusion': 'success'},
            ],
        }

    def render(self, *jobs):
        return timings.report([{'total_count': len(jobs), 'jobs': jobs}], self.logs)

    # #675/#643. In build 1610 twelve dependent packages had no verification job. Use the historical
    # registry and require every package of an owner, without counting layouts or generators as owners.
    def test_inventory_uses_the_tested_commit_and_distinguishes_missing_jobs(self):
        names = [f'BookProof.Module.M{index}' for index in range(1, 7)]
        registry = {'modules': [{'id': name} for name in names],
                    'functional_owners': {'Reader': names[:2], 'Editor': names[2:4], 'Proofing': names[4:5]}}
        jobs = [self.job(1), self.job(2, check='skipped'), self.job(3), self.job(5, conclusion='failure'), self.job(6)]
        with patch('module_timings.subprocess.run') as show:
            show.return_value.returncode = 0
            show.return_value.stdout = json.dumps(registry).encode()
            result = timings.report([{'total_count': len(jobs), 'jobs': jobs}], owners=True)
            self.assertEqual(['git', 'show', FIRST_COMMIT + ':build/modules.json'], show.call_args.args[0])
            self.assertIn('**4/6** packages verified.', result)
            self.assertIn('**1/3** functional areas have all listed packages verified.', result)
            self.assertIn('All listed packages passed for Reader.', result)
            self.assertIn('No verification job reported for BookProof.Module.M4.', result)
            registry['modules'].pop()
            show.return_value.stdout = json.dumps(registry).encode()
            with self.assertRaisesRegex(ValueError, 'Unregistered module jobs'):
                timings.report([{'total_count': len(jobs), 'jobs': jobs}], owners=True)
            show.return_value.returncode = 1
            with self.assertRaisesRegex(ValueError, 'Fetch the tested revision'):
                timings.report([{'total_count': len(jobs), 'jobs': jobs}], owners=True)

    # #670. In run 1291, inspecting Core tests took much longer than running them.
    # Rank the actual job spans and keep the scope on the slowest leaf, including failed work.
    def test_per_module_durations_distinguish_the_longest_recorded_stage_and_reuse(self):
        (self.logs / '1.log').write_text(
            '2026-12-13T05:00:05Z BookProof.Module.M1: finished source Qodana in 5.00s\n'
            '2026-12-13T05:00:18Z BookProof.Module.M1: finished tests Qodana in 12.50s\n'
            '2026-12-13T05:00:19Z BookProof.Module.M1: finished test project 1 Run tests in 1.00s\n')
        (self.logs / '2.log').write_text(
            '2026-12-13T05:00:20Z BookProof.Module.M2: failed source InspectCode after 11.00s\n')
        (self.logs / '3.log').write_text(
            '2026-12-13T05:00:04Z BookProof.Module.M3: finished tests Qodana in 4.00s\n')
        result = self.render(self.job(1), self.job(2, end=30, conclusion='failure'),
                             self.job(3, end=5, check='skipped'), self.job(4, end=None, conclusion=None))
        rows = [line for line in result.splitlines() if line.startswith('| [BookProof.Module.')]
        self.assertEqual(3, len(rows))
        self.assertIn('/job/2) | failure | 30.0 | source InspectCode (failed) | 11.00 |', rows[0])
        self.assertIn('/job/1) | built | 20.0 | tests Qodana | 12.50 |', rows[1])
        self.assertIn('/job/3) | reused | 5.0 | — | — |', rows[2])
        self.assertIn('| Qodana | 17.50 | 0.292 | 0 |', result)

    # #670. Job timestamps are useful even without logs. A queued job has no duration and
    # missing phase evidence cannot be represented by a zero or a cache hit.
    def test_modules_without_logs_have_stable_job_times_but_no_phase_times(self):
        result = self.render(self.job(2), self.job(1), self.job(3, end=None, conclusion=None))
        rows = [line for line in result.splitlines() if line.startswith('| [BookProof.Module.')]
        self.assertEqual(2, len(rows))
        self.assertIn('/job/1) | built | 20.0 | — | — |', rows[0])
        self.assertIn('/job/2) | built | 20.0 | — | — |', rows[1])
        self.assertIn('Missing or partial phase data', result)
        self.assertNotIn('| Phase |', result)

    # #670. Overlapping scopes share wall time, but should be attributable to separate quality gates.
    def test_split_scopes_preserves_total_runner_time_and_identifies_the_test_project(self):
        (self.logs / '1.log').write_text(
            '2026-12-13T05:00:08Z BookProof.Module.M1: finished source Qodana in 6.00s\n'
            '2026-12-13T05:00:14Z BookProof.Module.M1: finished test project 2 Run tests in 3.00s\n')
        (self.logs / '2.log').write_text(
            '2026-12-13T05:00:12Z BookProof.Module.M2: failed tests Qodana after 6.00s\n')
        jobs = [self.job(1), self.job(2, conclusion='failure')]
        result = timings.report([{'total_count': 2, 'jobs': jobs}], self.logs, split_scopes=True)
        self.assertIn('| source Qodana | 6.00 | 0.100 | 0 |', result)
        self.assertIn('| tests Qodana | 6.00 | 0.100 | 1 |', result)
        self.assertIn('| test project 2 Run tests | 3.00 | 0.050 | 0 |', result)
        self.assertIn('20.0 seconds and used 0.67 runner minutes', result)
        self.assertIn('| Qodana | 10.00 | 0.200 | 1 |', self.render(*jobs))

    # #670: all phase names may still be present when one of two inspections is missing.
    def test_completed_job_needs_source_and_test_evidence_and_each_project_build(self):
        inspections = ('Cleanup and Debug build', 'InspectCode', 'Qodana', 'CodeQL traced build', 'CodeQL analysis')
        stages = [f'{scope} {name}' for scope in ('source', 'tests') for name in inspections]
        stages.extend(['source Release build', 'source Pack and verify'])
        for project in (1, 2):
            stages.extend([f'test project {project} Release build', f'test project {project} Run tests'])
        for omitted in (None, 'tests Qodana', 'source InspectCode', 'test project 2 Release build'):
            lines = [f'2026-12-13T05:00:{i:02}Z BookProof.Module.M1: finished {stage} in 1.00s\n'
                     for i, stage in enumerate(stages, 1) if stage != omitted]
            (self.logs / '1.log').write_text(''.join(lines))
            self.assertEqual('Missing or partial' in self.render(self.job(1)), omitted is not None, omitted)

    # #670: a waiting gap belongs to the matrix span. Overlap counts once in a phase
    # but both runners did work. Omit enclosing timers and another module's records.
    def test_elapsed_activity_and_runner_minutes_have_different_denominators(self):
        first = self.job(1)
        second = self.job(2, 5, 25, 'failure', 'failure')
        cached = self.job(3, 35, 45, check='skipped')
        (self.logs / '1.log').write_text(
            '2026-12-13T05:00:10.0000000Z BookProof.Module.M1: finished source Qodana in 10.00s\n'
            '2026-12-13T05:00:11Z BookProof.Module.M1: finished source quality in 11.00s\n'
            '2026-12-13T05:00:13Z BookProof.Module.M1: finished test project 1 Run tests in 2.00s\n'
            '2026-12-13T05:00:17Z BookProof.Module.M1: finished test project 2 Run tests in 3.00s\n'
            '2026-12-13T05:00:20Z BookProof.Module.M7: finished source Qodana in 20.00s\n')
        (self.logs / '2.log').write_text(
            '2026-12-13T05:00:15Z BookProof.Module.M2: failed source Qodana after 10.00s\n')
        result = self.render(first, second, cached)
        self.assertIn('1 built, 1 failure, 1 reused', result)
        self.assertIn('/actions/runs/7/job/2) (failure)', result)
        self.assertIn('45.0 seconds and used 0.83 runner minutes', result)
        self.assertIn('| Qodana | 15.00 | 0.333 | 1 |', result)
        self.assertIn('| Run tests | 5.00 | 0.083 | 0 |', result)
        self.assertNotIn('source quality', result)
        self.assertIn('Missing or partial phase data for BookProof.Module.M1.', result)

    # #670: a skipped analysis on its own is never evidence of a valid cache hit.
    def test_missing_evidence_and_unfinished_jobs_do_not_count_as_reuse(self):
        skipped = self.job(1, check='skipped')
        skipped['steps'].pop()
        waiting = self.job(2, end=None, conclusion=None)
        result = self.render(skipped, waiting, self.job(3, conclusion='skipped'))
        self.assertIn('1 skipped, 1 unfinished, 1 unknown', result)
        self.assertIn('Missing or partial phase data for BookProof.Module.M1.', result)
        self.assertNotIn('reused', result)
        self.assertNotIn('| Phase |', result)

    # #670: never blend partial pages, retries or different source revisions into a benchmark.
    def test_pages_must_cover_one_run_once(self):
        first = {'total_count': 2, 'jobs': [self.job(1)]}
        second = {'total_count': 2, 'jobs': [self.job(2)]}
        self.assertIn('2 built', timings.report([first, second]))
        for invalid in ([first], [first, first], [first, {'total_count': 2, 'jobs': [dict(self.job(2), run_attempt=2)]}]):
            with self.assertRaises(ValueError):
                timings.report(invalid)

    # #670: an older log with the same module name cannot contribute phase timings to a new run.
    def test_an_earlier_attempts_log_is_rejected(self):
        (self.logs / '1.log').write_text(
            '2026-12-12T05:00:10Z BookProof.Module.M1: finished source Qodana in 10.00s\n')
        with self.assertRaisesRegex(ValueError, 'M1'):
            self.render(self.job(1))

    # #670: a cancellation while queued has no measured work and cannot hide completed modules.
    def test_cancelled_job_without_timestamps_has_no_runner_minutes(self):
        cancelled = dict(self.job(1, conclusion='cancelled'), started_at=None, completed_at=None)
        result = self.render(cancelled, self.job(2, end=30, check='skipped'))
        self.assertIn('1 cancelled, 1 reused', result)
        self.assertIn('No job duration for BookProof.Module.M1.', result)
        self.assertIn('30.0 seconds and used 0.50 runner minutes', result)
