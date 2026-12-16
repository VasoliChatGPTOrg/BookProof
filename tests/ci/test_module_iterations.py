"""MOD-23: the owner's migration workflow ends after verifying the module packages."""

import re
import unittest

from test_gui_shards import WORKFLOW, jobs


class ModuleIterationTests(unittest.TestCase):
    def test_integration_requires_an_explicit_dispatch(self):
        workflow = WORKFLOW.read_text(encoding='utf-8')
        self.assertRegex(workflow, r'(?m)^      run_integration:\n        description: .+\n        type: boolean\n        default: false$')
        pipeline = jobs()
        self.assertNotIn('inputs.run_integration', pipeline['prepare'])
        self.assertNotIn('inputs.run_integration', pipeline['module-builds'])
        self.assertNotIn('continue-on-error', pipeline['module-builds'])

    def test_source_policies_run_once_in_parallel_with_packages_only_during_integration(self):
        # #675. Package failures must not hide policy regressions. The Linux aggregate still requires both.
        pipeline = jobs()
        checks = pipeline['source-checks']
        self.assertIn('needs: prepare\n', checks)
        self.assertIn("inputs.run_integration && !inputs.full_cleanup_review && !cancelled()", checks)
        self.assertIn("needs.prepare.result == 'success'", checks)
        self.assertIn('actions/setup-dotnet@', checks)
        self.assertIn('submodules: true', checks)
        self.assertNotIn('continue-on-error', checks)
        self.assertNotIn('restore-module-composition', checks)
        for command in ('python3 -m unittest discover -s tests/ci -v', 'python3 scripts/check_clones.py'):
            with self.subTest(command=command):
                self.assertEqual(1, sum(job.count(command) for job in pipeline.values()))
                self.assertIn('if: ${{ !cancelled() }}\n        run: ' + command, checks)
        self.assertIn('needs: [linux-checks, gui-linux, source-checks]', pipeline['test'])

    def test_downstream_jobs_cannot_run_after_module_only_success_or_failure(self):
        pipeline = jobs()
        conditions = {name: re.search(r'^    if: (.+(?:\n      .+)?)', job, re.MULTILINE)[1]
                      for name, job in pipeline.items() if name not in {'prepare', 'module-builds', 'cleanup-review'}
                      and 'uses: ./.github/workflows/module.yml' not in job}
        gated = {name for name, condition in conditions.items() if 'inputs.run_integration && ' in condition}
        # A skipped prerequisite cannot satisfy a downstream job's required success condition.
        while remaining := conditions.keys() - gated:
            newly_gated = {name for name in remaining if any(
                f"needs.{parent}.result == 'success'" in conditions[name].split(' && (', 1)[0] for parent in gated)}
            self.assertTrue(newly_gated, f'Jobs can run outside full integration: {sorted(remaining)}')
            gated.update(newly_gated)
