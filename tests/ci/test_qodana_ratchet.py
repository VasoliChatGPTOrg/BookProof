"""The Qodana problem count may only fall, by a full step on every counted run, until it reaches zero.

Requirement: the owner's request of 2026-12-06 for .github/workflows/qodana.yml (no issue): the baseline lives
in a GitHub variable and only falls; every run must lower it by at least 100 problems or the build fails; a
larger fall still leaves the next run owing 100 more; this holds until the count is zero.
Superseded in part by the owner's decision of 2026-12-07 (no issue): up to 10 problems are tolerated so the build
does not fail, but each run reports them as problems that must be fixed. The step therefore stops at 10 instead
of zero, and a tolerated count never raises the recorded baseline.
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
from qodana_ratchet import describe_problems, judge, parse_baseline, problem_count  # noqa: E402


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

    # Owner decision 2026-12-07: below one step the count must reach the tolerance of 10 (formerly zero); up to
    # 10 problems pass but are owed fixes, and a tolerated count never raises the recorded baseline.
    def test_fewer_problems_than_one_step_must_fall_to_the_tolerance(self):
        self.assertFalse(judge(11, 60, 'push')[0])
        self.assertEqual((True, 10), judge(10, 60, 'push')[:2])
        self.assertEqual((True, 0), judge(0, 60, 'push')[:2])
        self.assertEqual((True, 0), judge(0, 0, 'push')[:2])
        self.assertFalse(judge(11, 0, 'push')[0])

    def test_tolerated_problems_pass_but_are_reported_as_owed_and_never_raise_the_baseline(self):
        passed, recorded, explanation = judge(4, 2, 'push')
        self.assertEqual((True, None), (passed, recorded))
        self.assertIn('must still be fixed', explanation)
        self.assertEqual((True, 1), judge(1, 2, 'push')[:2])
        self.assertNotIn('must still be fixed', judge(0, 2, 'push')[2])
        self.assertTrue(judge(10, 3, 'pull_request')[0])
        self.assertFalse(judge(11, 3, 'pull_request')[0])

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

    # #543: Qodana annotates only problems new against its previous report and the SARIF artifact is not always
    # readable, so build 808's 15 unchanged problems had no file or line anywhere a runner could read. The log
    # names each counted problem, bounded, and a result without a location or rule still gets a line.
    def test_each_counted_problem_is_named_with_its_rule_and_location(self):
        sarif = {'runs': [{'results': [
            {'ruleId': 'XPathInjection', 'message': {'text': 'Tainted\n XPath'},
             'locations': [{'physicalLocation': {'artifactLocation': {'uri': 'src/A.cs'}, 'region': {'startLine': 7}}}]},
            {}]}]}
        self.assertEqual(['XPathInjection src/A.cs:7 Tainted XPath', '(no rule) (no location)'], describe_problems(sarif))
        self.assertEqual(1, len(describe_problems(sarif, limit=1)))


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

    def test_a_tolerated_count_passes_with_a_warning_that_it_must_be_fixed(self):
        completed, output = self.run_ratchet(3, '40')
        self.assertEqual(0, completed.returncode, completed.stdout)
        self.assertIn('::warning::', completed.stdout)
        self.assertEqual('count=3\nrecord=3\n', output)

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
