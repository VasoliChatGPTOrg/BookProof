"""Issue #676: the GUI suite runs in parallel shards without weaker verification.

The acceptance of #676 asks for a measured reduction of the edit-to-feedback loop with no required check skipped and no
skipped scan treated as green. GuiShard (tests/BookProof.App.Tests/GuiShard.cs) runs the top-level checks whose position
leaves remainder index - 1 after division by count, so shards 1 to count partition the suite exactly. These tests keep
every sharded job on that contract and keep the Linux and macOS test results the aggregates that require all shards.
"""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = ROOT / '.github/workflows/build.yml'
SHARD_SETTING = 'BOOKPROOF_TEST_SHARD: ${{ matrix.shard }}/${{ strategy.job-total }}'


def jobs():
    """Each top-level job of the build workflow with its text and no comment lines, by job id."""
    text = re.sub(r'^\s*#.*\n', '', WORKFLOW.read_text(encoding='utf-8'), flags=re.MULTILINE)
    body = text[text.index('\njobs:\n') + len('\njobs:\n'):]
    starts = list(re.finditer(r'^  ([A-Za-z0-9_-]+):\n', body, re.MULTILINE))
    return {match.group(1): body[match.end():following.start() if following else len(body)]
            for match, following in zip(starts, starts[1:] + [None])}


class GuiShardTests(unittest.TestCase):
    def test_every_sharded_job_lists_one_to_its_job_total(self):
        sharded = {name: job for name, job in jobs().items() if 'BOOKPROOF_TEST_SHARD' in job}
        self.assertEqual({'gui-linux', 'gui-macos'}, set(sharded))
        for name, job in sharded.items():
            with self.subTest(job=name):
                self.assertIn(SHARD_SETTING, job)
                self.assertIn('fail-fast: false', job)
                shards = re.search(r'^        shard: \[([0-9, ]+)\]$', job, re.MULTILINE)
                self.assertIsNotNone(shards)
                self.assertEqual(list(range(1, len(shards.group(1).split(',')) + 1)), [int(value) for value in shards.group(1).split(',')])
                self.assertIn('dotnet run --project tests/BookProof.App.Tests -c Release --no-build', job)

    def test_the_test_results_require_their_checks_and_every_shard(self):
        workflow = jobs()
        # #675. Keep every existing shard and require the source policies that ran inside linux-checks.
        for aggregate, parts in (('test', '[linux-checks, gui-linux, source-checks]'), ('test-macos', '[macos-checks, gui-macos]')):
            with self.subTest(job=aggregate):
                job = workflow[aggregate]
                self.assertIn(f'needs: {parts}', job)
                self.assertIn("if: ${{ inputs.run_integration && !inputs.full_cleanup_review && !cancelled() }}", job)
                self.assertIn('v["result"] != "success"', job)
        self.assertIn('compiled: ${{ needs.linux-checks.outputs.compiled }}', workflow['test'])

    def test_the_gui_suite_runs_only_in_its_shards(self):
        for name, job in jobs().items():
            if name not in ('gui-linux', 'gui-macos'):
                with self.subTest(job=name):
                    self.assertNotRegex(job, r'dotnet run --project tests/BookProof\.App\.Tests -c Release --no-build\n')


if __name__ == '__main__':
    unittest.main()
