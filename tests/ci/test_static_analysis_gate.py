"""Owner request of 2026-12-06 and #543: all analyzers gate the build; InspectCode permits no warning."""
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from check_sarif import findings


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


class WorkflowGateTests(unittest.TestCase):
    def test_required_checks_and_publication_dependencies(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text(encoding='utf-8')
        self.assertIn('needs: [prepare, test, test-macos, browser, qodana, inspectcode, codeql]', workflow)
        self.assertIn('needs: [checks, desktop, prepare-release]', workflow)
        self.assertIn('needs: [prepare, prepare-release, desktop, quality-gate]', workflow)
        self.assertIn('needs: [prepare, quality-gate]', workflow)
        self.assertIn('PACKAGES_RESULT: ${{ needs.quality-gate.result }}', workflow)
        self.assertIn('--severity=WARNING', workflow)
        self.assertIn('scripts/check_sarif.py artifacts/inspectcode/inspectcode.sarif', workflow)
        self.assertIn('scripts/check_sarif.py artifacts/codeql/*.sarif', workflow)
        self.assertIn('uses: ./.github/workflows/qodana.yml', workflow)
        qodana = (ROOT / '.github/workflows/qodana.yml').read_text(encoding='utf-8')
        self.assertIn('  workflow_call:', qodana)
        self.assertNotIn('  workflow_dispatch:', qodana)


if __name__ == '__main__':
    unittest.main()
