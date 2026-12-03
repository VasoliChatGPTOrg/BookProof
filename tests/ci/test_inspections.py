"""The inspection baseline fails for new findings and may only shrink.

Specification: issue #489 (TD-43), which requires the repository to state which ReSharper inspections count, CI to run
them with a pinned tool, and a recorded count that fails on growth so the number of findings cannot increase.
"""
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / 'scripts' / 'check_inspections.py'
sys.path.insert(0, str(ROOT / 'scripts'))
import check_inspections


def result(rule, uri):
    return {'ruleId': rule, 'locations': [{'physicalLocation': {'artifactLocation': {'uri': uri, 'uriBaseId': 'solutionDir'}}}]}


def report(*results):
    return {'runs': [{'results': list(results)}]}


class InspectionBaselineTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.directory = Path(temporary.name)
        self.baseline = self.directory / 'baseline.json'

    def run_check(self, sarif, baseline, *arguments):
        path = self.directory / 'report.sarif'
        path.write_text(json.dumps(sarif), encoding='utf-8')
        self.baseline.write_text(json.dumps(baseline), encoding='utf-8')
        return subprocess.run([sys.executable, str(SCRIPT), '--report', str(path), '--baseline', str(self.baseline), *arguments],
                              capture_output=True, text=True)

    def test_findings_are_counted_per_project_and_inspection_without_build_output(self):
        counted = check_inspections.counts(report(
            result('UnusedMember.Global', 'src/BookProof.Core/Books/Book.cs'),
            result('UnusedMember.Global', 'src/BookProof.Core/Editing/BookStyles.cs'),
            result('RedundantCast', 'tests/BookProof.Tests/CoreSuite.cs'),
            result('RedundantCast', 'src/BookProof.App/obj/Release/Generated.g.cs'),
            result('InvalidXmlDocComment', 'src/BookProof.App/My%20File.cs')))
        self.assertEqual({'src/BookProof.App': {'InvalidXmlDocComment': 1},
                          'src/BookProof.Core': {'UnusedMember.Global': 2},
                          'tests/BookProof.Tests': {'RedundantCast': 1}}, counted)

    def test_a_new_inspection_or_a_larger_count_fails_and_is_never_recorded(self):
        sarif = report(result('RedundantCast', 'src/BookProof.Core/A.cs'), result('RedundantCast', 'src/BookProof.Core/B.cs'),
                       result('UnusedVariable', 'src/BookProof.Core/A.cs'))
        baseline = {'src/BookProof.Core': {'RedundantCast': 1}}
        for arguments in ((), ('--write',)):
            with self.subTest(arguments=arguments):
                completed = self.run_check(sarif, baseline, *arguments)
                self.assertEqual(1, completed.returncode, completed.stdout)
                self.assertIn('RedundantCast reports 2, the baseline allows 1', completed.stdout)
                self.assertIn('UnusedVariable reports 1, the baseline allows 0', completed.stdout)
                self.assertEqual(baseline, json.loads(self.baseline.read_text(encoding='utf-8')))

    def test_a_reduction_passes_with_a_notice_and_writing_only_lowers_entries(self):
        sarif = report(result('RedundantCast', 'src/BookProof.Core/A.cs'))
        baseline = {'src/BookProof.Core': {'RedundantCast': 3, 'UnusedVariable': 2}, 'tests/BookProof.Tests': {'RedundantCast': 1}}
        completed = self.run_check(sarif, baseline)
        self.assertEqual(0, completed.returncode, completed.stdout)
        self.assertIn('RedundantCast reports 1, the baseline lists 3', completed.stdout)
        self.assertIn('--write', completed.stdout)
        self.assertEqual(baseline, json.loads(self.baseline.read_text(encoding='utf-8')))
        completed = self.run_check(sarif, baseline, '--write')
        self.assertEqual(0, completed.returncode, completed.stdout)
        self.assertEqual({'src/BookProof.Core': {'RedundantCast': 1}}, json.loads(self.baseline.read_text(encoding='utf-8')))
        self.assertEqual(0, self.run_check(sarif, {'src/BookProof.Core': {'RedundantCast': 1}}).returncode)

    def test_an_empty_baseline_requires_zero_findings(self):
        self.assertEqual(0, self.run_check(report(), {}).returncode)
        self.assertEqual(1, self.run_check(report(result('RedundantCast', 'src/BookProof.Core/A.cs')), {}).returncode)

    def test_the_committed_baseline_is_sorted_and_lists_only_positive_counts(self):
        baseline = json.loads(check_inspections.BASELINE.read_text(encoding='utf-8'))
        self.assertEqual(list(baseline), sorted(baseline))
        for project, rules in baseline.items():
            with self.subTest(project):
                self.assertEqual(list(rules), sorted(rules))
                self.assertTrue(all(isinstance(count, int) and count > 0 for count in rules.values()))

    def test_the_tool_is_pinned_and_the_test_workflow_runs_the_gate_at_the_hint_level(self):
        tools = json.loads((ROOT / '.config/dotnet-tools.json').read_text(encoding='utf-8'))['tools']
        pinned = tools['jetbrains.resharper.globaltools']
        self.assertRegex(pinned['version'], r'^\d+\.\d+(\.\d+)+$')
        self.assertEqual('HINT', check_inspections.SEVERITY)
        workflow = (ROOT / '.github/workflows/build.yml').read_text(encoding='utf-8')
        self.assertIn('python3 scripts/check_inspections.py', workflow)
