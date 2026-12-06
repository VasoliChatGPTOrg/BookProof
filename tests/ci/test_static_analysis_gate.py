"""Owner request of 2026-12-06 and #543: all analyzers gate the build; InspectCode permits no warning.

A later owner request of the same day (#543) moves InspectCode to the hint level: a warning stays forbidden, and a
suggestion or hint is permitted up to its rule's count in a baseline that may only shrink.
"""
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from check_sarif import findings, ratchet


def sarif(results):
    return {'version': '2.1.0', 'runs': [{'tool': {'driver': {'name': 'test'}}, 'results': results}]}


class SarifGateTests(unittest.TestCase):
    def test_zero_findings_pass(self):
        self.assertEqual(0, findings(sarif([])))

    def test_warnings_errors_and_findings_count_across_runs(self):
        report = sarif([{'level': 'warning'}, {'level': 'error'}])
        report['runs'].extend(sarif([{'ruleId': 'security'}])['runs'])
        self.assertEqual(3, findings(report))

    def test_missing_or_failed_analysis_is_not_clean(self):
        for report in ({}, {'version': '2.1.0', 'runs': []}, {'version': '2.1.0', 'runs': [{}]}):
            with self.subTest(report=report), self.assertRaises(ValueError):
                findings(report)
        report = sarif([])
        report['runs'][0]['invocations'] = [{'executionSuccessful': False}]
        with self.assertRaises(ValueError):
            findings(report)


class InspectionRatchetTests(unittest.TestCase):
    """#543, owner request of 2026-12-06: hints are counted per rule against a baseline that cannot grow."""

    def test_counts_within_the_baseline_pass_and_a_reduction_is_reported(self):
        problems, reductions = ratchet([{'ruleId': 'A', 'level': 'note'}], {'A': 2, 'B': 1})
        self.assertEqual([], problems)
        self.assertEqual(['A: 2 -> 1', 'B: 1 -> 0'], reductions)

    def test_a_larger_count_or_a_new_rule_fails(self):
        found = [{'ruleId': 'A', 'level': 'note'}, {'ruleId': 'A', 'level': 'note'}, {'ruleId': 'C', 'level': 'note'}]
        problems, _ = ratchet(found, {'A': 1})
        self.assertEqual(2, len(problems))

    def test_a_warning_fails_even_when_its_rule_is_in_the_baseline(self):
        problems, _ = ratchet([{'ruleId': 'A', 'level': 'warning'}], {'A': 5})
        self.assertEqual(1, len(problems))

    def test_the_committed_baseline_holds_positive_counts_per_rule(self):
        baseline = json.loads((ROOT / 'scripts/inspectcode-baseline.json').read_text(encoding='utf-8'))
        self.assertTrue(all(isinstance(rule, str) and isinstance(count, int) and count > 0 for rule, count in baseline.items()))


class WorkflowGateTests(unittest.TestCase):
    def test_required_checks_and_publication_dependencies(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text(encoding='utf-8')
        self.assertIn('needs: [prepare, test, test-macos, browser, qodana, inspectcode, codeql]', workflow)
        self.assertIn('needs: [checks, desktop, prepare-release]', workflow)
        self.assertIn('needs: [prepare, prepare-release, desktop, quality-gate]', workflow)
        self.assertIn('needs: [prepare, quality-gate]', workflow)
        self.assertIn('PACKAGES_RESULT: ${{ needs.quality-gate.result }}', workflow)
        # The owner raised the inspection from WARNING to HINT with a shrinking baseline on 2026-12-06 (#543).
        self.assertIn('--severity=HINT', workflow)
        self.assertIn('scripts/check_sarif.py --baseline scripts/inspectcode-baseline.json artifacts/inspectcode/inspectcode.sarif', workflow)
        self.assertIn('scripts/check_sarif.py artifacts/codeql/*.sarif', workflow)
        self.assertIn('uses: ./.github/workflows/qodana.yml', workflow)
        qodana = (ROOT / '.github/workflows/qodana.yml').read_text(encoding='utf-8')
        self.assertIn('  workflow_call:', qodana)
        self.assertNotIn('  workflow_dispatch:', qodana)


if __name__ == '__main__':
    unittest.main()
