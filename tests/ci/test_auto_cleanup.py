"""Regression tests for deterministic cleanup scope and immutable CI verification."""
import json
from pathlib import Path
import re
import sys
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from auto_cleanup import (
    DIAGNOSTICS, MAX_CLEANUP_PASSES, check_changes, converge, eligible, integration_format_paths, main, owned_paths,
)


class AutoCleanupTests(unittest.TestCase):
    def test_only_first_party_non_generated_csharp_is_eligible(self):
        for path in ('src/BookProof.Core/Model.cs', 'tests/BookProof.Tests/Test.cs',
                     'tools/BookProof.CodeMetrics/Program.cs'):
            self.assertTrue(eligible(path), path)
        for path in ('external/PeachPDF/A.cs', 'samples/A.cs', 'docs/A.cs',
                     'src/A/obj/X.cs', 'src/A/bin/X.cs', 'src/A/X.g.cs',
                     'src/A/X.g.i.cs', 'src/A/X.Generated.cs', 'src/A/X.Designer.cs',
                     'src/A/GlobalUsings.cs', 'src/A/StudioWindow.CommandMenus.cs',
                     'src/A.csproj', '.editorconfig', 'BookProof.slnx.DotSettings'):
            self.assertFalse(eligible(path), path)

    @patch('auto_cleanup.run')
    @patch('auto_cleanup.git')
    def test_scope_guard_rejects_non_csharp_and_deleted_files(self, git, run):
        for diff in (b'M\0.editorconfig\0', b'D\0src/A.cs\0',
                     b'M\0external/PeachPDF\0', b'A\0src/A.cs\0'):
            git.return_value = diff
            with self.assertRaises(RuntimeError):
                check_changes()
        run.assert_not_called()

    @patch('auto_cleanup.run')
    @patch('auto_cleanup.git')
    def test_scope_guard_returns_patch_for_eligible_modification(self, git, run):
        git.side_effect = [b'M\0src/A.cs\0', b'patch']
        self.assertEqual(b'patch', check_changes())
        run.assert_called_once_with('git', 'diff', '--check', 'HEAD')

    def test_roslyn_allowlist_does_not_auto_fix_naming_or_unused_members(self):
        self.assertEqual(('IDE0001', 'IDE0002', 'IDE0004', 'IDE0005', 'IDE0047'), DIAGNOSTICS)

    def test_shared_profile_does_not_reorder_or_change_member_shape(self):
        settings = ET.parse(ROOT / 'BookProof.slnx.DotSettings').getroot()
        profile = next(ET.fromstring(node.text) for node in settings
                       if 'BookProof_0020Safe' in node.attrib.get(
                           '{http://schemas.microsoft.com/winfx/2006/xaml}Key', ''))
        self.assertEqual('BookProof Safe', profile.attrib['name'])
        for name in ('CSUseAutoProperty', 'CSMakeFieldReadonly',
                     'CSMakeAutoPropertyGetOnly', 'CSReorderTypeMembers'):
            self.assertEqual('False', profile.findtext(name))

    def test_source_ownership_excludes_modules_from_integration_cleanup(self):
        registry = {'modules': [{'id': 'BookProof.Module.A', 'project': 'src/A/A.csproj',
                                 'tests': [{'project': 'tests/A/Tests.csproj'}]}]}
        paths = ['src/A/A.cs', 'tests/A/Test.cs', 'src/App/B.cs', 'tests/Integration/Test.cs']
        self.assertEqual(paths[:2], owned_paths(paths, 'BookProof.Module.A', registry))
        self.assertEqual(paths[2:], owned_paths(paths, 'integration', registry))

    # Issue #667: the integration formatter reuses verified module cleanup without losing formatter-only coverage.
    def test_integration_format_retains_paths_not_checked_by_module_cleanup(self):
        registry = {'modules': [{'id': 'BookProof.Module.A', 'project': 'src/A/A.csproj',
                                 'tests': [{'project': 'tests/A/Tests.csproj'}]}]}
        module = ['src/A/A.cs', 'tests/A/Test.cs', 'src/A/Main.axaml']
        remaining = ['src/A/GlobalUsings.cs', 'src/A/Assets/Template.axaml', 'src/A/Generated.g.cs',
                     'src/App/B.cs', 'tests/Integration/Test.cs', 'tools/BookProof.CodeMetrics/Program.cs']
        paths = module + remaining + ['src/A/A.csproj']
        self.assertEqual(sorted(remaining), integration_format_paths(paths, registry))
        self.assertEqual(sorted(module + remaining), integration_format_paths(paths, {'modules': []}))

    # #670: Even a scope containing only generated files prepares the model InspectCode consumes.
    def test_scoped_cleanup_builds_the_inspection_model_without_editable_files(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            registry = root / 'build' / 'modules.json'
            registry.parent.mkdir()
            registry.write_text(json.dumps({'modules': [{'id': 'BookProof.Module.A', 'project': 'src/A/A.csproj', 'tests': []}]}))
            solution = 'Scoped.slnx'
            output = root / 'cleanup.patch'
            argv = ['auto_cleanup.py', '--jb', 'jb', '--patch', str(output), '--solution', solution,
                    '--owner', 'BookProof.Module.A', '--part', 'source']
            with patch('auto_cleanup.ROOT', root), patch('sys.argv', argv), \
                    patch('auto_cleanup.git', side_effect=[b'', b'src/A/A.g.cs\0']), patch('auto_cleanup.run') as run:
                main()
            run.assert_called_once_with('dotnet', 'build', solution, '-c', 'Debug', '-m:1')
            self.assertEqual(b'', output.read_bytes())

    # Issue #695: a second edit is valid if a further semantic pass verifies it.
    @patch('auto_cleanup.check_changes', side_effect=[b'first', b'second', b'second'])
    @patch('auto_cleanup.cleanup')
    @patch('auto_cleanup.run')
    def test_cleanup_accepts_a_candidate_only_after_an_unchanged_pass(self, run, cleanup, changes):
        paths = ['src/A/A.cs']
        allowed = set(paths)
        self.assertEqual(b'second', converge('jb', paths, 'BookProof.slnx', 'files', allowed))
        self.assertEqual((3, 3, 3), (run.call_count, cleanup.call_count, changes.call_count))
        run.assert_called_with('dotnet', 'build', 'BookProof.slnx', '-c', 'Debug', '-m:1')
        changes.assert_called_with(allowed)

    # Issue #695: a cycle or successive changes throughout the pass budget cannot be promoted.
    @patch('auto_cleanup.cleanup')
    @patch('auto_cleanup.run')
    def test_cleanup_rejects_cycles_and_a_candidate_that_keeps_changing(self, run, cleanup):
        cases = (([b'first', b'second', b'first'], 'pass 3 returned to the candidate from pass 1'),
                 ([str(i).encode() for i in range(MAX_CLEANUP_PASSES)], 'did not reach a fixed point'))
        for snapshots, message in cases:
            with self.subTest(message=message), patch('auto_cleanup.check_changes', side_effect=snapshots) as changes:
                with self.assertRaisesRegex(RuntimeError, message):
                    converge('jb', ['src/A/A.cs'], 'BookProof.slnx', 'files', {'src/A/A.cs'})
                self.assertEqual(len(snapshots), changes.call_count)

    def test_old_sha_cannot_pass_required_checks_after_bot_push(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        self.assertIn("needs.autofix.outputs.pushed != 'true'", workflow)
        self.assertIn("needs.autofix.result == 'success'", workflow)
        for name in ('qodana', 'inspectcode', 'codeql'):
            self.assertIn(f'  {name}:\n    needs: [prepare, autofix]', workflow)
        self.assertNotIn('steps.enabled.outputs.enabled', workflow)
        self.assertIn('needs: [prepare, module-builds, intermodule-tests]', workflow)
        self.assertIn('git push origin "HEAD:$GITHUB_REF"', workflow)
        self.assertNotIn('pull_request_target:', workflow)
        self.assertIn('secrets.AUTOFIX_TOKEN', workflow)

    def test_broad_cleanup_is_read_only_and_does_not_move_baseline(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text().split('  cleanup-review:\n', 1)[1].split('  prepare:\n', 1)[0]
        self.assertIn('inputs.full_cleanup_review', workflow)
        self.assertIn('Built-in: Full Cleanup', workflow)
        self.assertNotIn('JetBrains/qodana-action', workflow)
        self.assertNotIn('QODANA_BASELINE_TOKEN', workflow)
        self.assertNotIn('git push', workflow)

    def test_required_analyzers_can_run_when_optional_cleanup_ancestors_are_skipped(self):
        # #696: build 924 skipped all analyzers through the implicit success() check.
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        for name in ('qodana', 'inspectcode', 'codeql'):
            with self.subTest(job=name):
                job = workflow.split(f'\n  {name}:\n', 1)[1]
                self.assertIn(
                    "    if: ${{ !cancelled() && needs.prepare.result == 'success' && "
                    "needs.autofix.result == 'success' && needs.autofix.outputs.pushed != 'true' }}",
                    job.splitlines()[1],
                )

    def test_verification_and_publication_check_direct_dependencies_after_optional_skips(self):
        # #696: a successful gate must let its consumers start even with skipped optional ancestors.
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        for name, gates in (
            ('linux-checks', ('prebuild-quality',)),
            ('gui-linux', ('prebuild-quality',)),
            ('macos-checks', ('prebuild-quality',)),
            ('gui-macos', ('prebuild-quality',)),
            ('browser', ('prebuild-quality', 'integration-tests')),
            ('android', ('prebuild-quality', 'integration-tests')),
            ('ios', ('prebuild-quality', 'integration-tests')),
            ('prepare-release', ('checks',)),
            ('publish-pages', ('quality-gate',)),
        ):
            with self.subTest(job=name):
                condition = re.search(rf'^  {name}:\n(?:    [^\n]*\n)*?    if: (.+)$', workflow, re.MULTILINE)
                self.assertIsNotNone(condition)
                expression = condition.group(1)
                self.assertTrue(expression.startswith('${{ !cancelled() && '), expression)
                for gate in ('prepare', *gates):
                    self.assertIn(f"needs.{gate}.result == 'success'", expression)


if __name__ == '__main__':
    unittest.main()
