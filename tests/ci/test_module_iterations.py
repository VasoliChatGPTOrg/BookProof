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
