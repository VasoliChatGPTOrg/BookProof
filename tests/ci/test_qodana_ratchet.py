"""The Qodana problem count may only fall, by a full step on every counted run, until it reaches zero.

Requirement: the owner's request of 2026-12-06 for .github/workflows/qodana.yml (no issue): the baseline lives
in a GitHub variable and only falls; every run must lower it by at least 100 problems or the build fails; a
larger fall still leaves the next run owing 100 more; this holds until the count is zero.
"""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from qodana_ratchet import judge, parse_baseline, problem_count  # noqa: E402


class RatchetTests(unittest.TestCase):
    def test_a_run_must_fall_by_at_least_one_step(self):
        self.assertEqual((True, 900), judge(900, 1000, 'push')[:2])
        self.assertEqual((False, None), judge(901, 1000, 'push')[:2])
        self.assertEqual((False, None), judge(1000, 1000, 'push')[:2])
        self.assertEqual((False, None), judge(1200, 1000, 'workflow_dispatch')[:2])

    def test_a_larger_fall_still_leaves_the_next_run_owing_a_full_step(self):
        passed, recorded, _ = judge(800, 1000, 'push')
        self.assertEqual((True, 800), (passed, recorded))
        self.assertFalse(judge(750, recorded, 'push')[0])
        self.assertTrue(judge(700, recorded, 'push')[0])

    def test_fewer_problems_than_one_step_must_all_go_and_zero_must_stay_zero(self):
        self.assertFalse(judge(1, 60, 'push')[0])
        self.assertEqual((True, 0), judge(0, 60, 'push')[:2])
        self.assertEqual((True, 0), judge(0, 0, 'push')[:2])
        self.assertFalse(judge(1, 0, 'push')[0])

    def test_the_first_run_only_records_its_count(self):
        self.assertEqual((True, 33503), judge(33503, None, 'push')[:2])

    def test_a_pull_request_never_moves_the_baseline_and_may_not_exceed_it(self):
        self.assertEqual((True, None), judge(1000, 1000, 'pull_request')[:2])
        self.assertEqual((True, None), judge(400, 1000, 'pull_request')[:2])
        self.assertEqual((False, None), judge(1001, 1000, 'pull_request')[:2])
        self.assertEqual((True, None), judge(5, None, 'pull_request')[:2])

    def test_the_recorded_baseline_is_a_count_or_absent(self):
        self.assertIsNone(parse_baseline(''))
        self.assertIsNone(parse_baseline(None))
        self.assertEqual(120, parse_baseline(' 120\n'))
        with self.assertRaises(ValueError):
            parse_baseline('-5')
        with self.assertRaises(ValueError):
            parse_baseline('many')

    def test_every_result_of_the_report_counts(self):
        self.assertEqual(3, problem_count({'runs': [{'results': [{}, {}]}, {'results': [{}]}, {}]}))
        self.assertEqual(0, problem_count({'runs': [{'results': []}]}))


class RatchetCommandTests(unittest.TestCase):
    def run_ratchet(self, results, baseline, event='push'):
        with tempfile.TemporaryDirectory() as directory:
            sarif = Path(directory) / 'qodana.sarif.json'
            sarif.write_text(json.dumps({'runs': [{'results': [{}] * results}]}), encoding='utf-8')
            output = Path(directory) / 'output'
            completed = subprocess.run([sys.executable, str(ROOT / 'scripts/qodana_ratchet.py'), '--sarif', str(sarif),
                                        '--baseline', baseline, '--event', event], capture_output=True, text=True,
                                       env={**os.environ, 'GITHUB_OUTPUT': str(output), 'GITHUB_STEP_SUMMARY': ''})
            return completed, output.read_text(encoding='utf-8')

    def test_a_sufficient_fall_passes_and_names_the_count_to_record(self):
        completed, output = self.run_ratchet(150, '300')
        self.assertEqual(0, completed.returncode, completed.stdout)
        self.assertEqual('count=150\nrecord=150\n', output)

    def test_an_insufficient_fall_fails_the_job_and_records_nothing(self):
        completed, output = self.run_ratchet(250, '300')
        self.assertEqual(1, completed.returncode)
        self.assertIn('::error::', completed.stdout)
        self.assertEqual('count=250\nrecord=\n', output)


class WorkflowTests(unittest.TestCase):
    def test_the_workflow_reads_and_records_the_baseline_variable_and_runs_one_at_a_time(self):
        workflow = (ROOT / '.github/workflows/qodana.yml').read_text(encoding='utf-8')
        self.assertIn('scripts/qodana_ratchet.py', workflow)
        self.assertIn('${{ vars.QODANA_BASELINE }}', workflow)
        self.assertIn('gh variable set QODANA_BASELINE', workflow)
        # Two runs judged against the same baseline would both record, and the count could rise between them.
        self.assertIn('cancel-in-progress: false', workflow)


if __name__ == '__main__':
    unittest.main()
