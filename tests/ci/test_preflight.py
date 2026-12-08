"""A new agent workspace learns what it can do and which missing tools it must request from the user."""
import json
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
PREFLIGHT = ROOT / 'scripts/preflight.py'
MANIFEST = json.loads((ROOT / '.agents/capabilities.json').read_text(encoding='utf-8'))
SCOPES = {'baseline', 'gui', 'browser', 'android', 'ios'}
PINNED_SDK = json.loads((ROOT / 'global.json').read_text(encoding='utf-8'))['sdk']['version']


class FakeToolchain(unittest.TestCase):
    """A scratch PATH of fake tools and one preflight run against it; the script under test is replaceable."""
    script = PREFLIGHT

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.directory = Path(self.temporary.name)
        self.tools = self.directory / 'bin'
        self.tools.mkdir()
        self.report = self.directory / 'report.json'

    def tool(self, name, script):
        path = self.tools / name
        path.write_text('#!/bin/sh\n' + script + '\n', encoding='utf-8')
        path.chmod(path.stat().st_mode | stat.S_IXUSR)

    def dotnet(self, sdk=PINNED_SDK, runtime='11.0.0'):
        self.tool('dotnet', 'case "$1" in\n'
                  f'--list-sdks) echo "{sdk} [/opt/dotnet/sdk]";;\n'
                  f'--list-runtimes) echo "Microsoft.NETCore.App {runtime} [/opt/dotnet/shared]";;\n'
                  '*) exit 1;;\nesac')

    def preflight(self, *arguments):
        environment = {'PATH': str(self.tools), 'HOME': str(self.directory)}
        result = subprocess.run([sys.executable, str(self.script), '--offline', '--report', str(self.report), *arguments],
                                capture_output=True, text=True, env=environment)
        return result, json.loads(self.report.read_text(encoding='utf-8'))

    def statuses(self, report):
        return {item['id']: item['status'] for item in report['capabilities']}


@unittest.skipUnless(os.name == 'posix', 'The fake toolchains are shell scripts.')
class PreflightTests(FakeToolchain):
    def test_a_fresh_workspace_without_tools_requests_each_required_one_from_the_user(self):
        result, report = self.preflight('--task', 'gui')
        self.assertEqual(1, result.returncode)
        self.assertIn('USER ACTION REQUIRED', result.stdout)
        self.assertEqual(['git', 'dotnet-sdk', 'dotnet-runtime', 'build', 'headless-rendering'], report['userActions'])
        for capability in MANIFEST['capabilities']:
            if capability['id'] in report['userActions']:
                self.assertIn('Request: ' + capability['request'], result.stdout)

    def test_available_tools_pass_without_a_redundant_request(self):
        self.tool('git', 'echo "git version 2.43.0"')
        self.dotnet()
        result, report = self.preflight('--task', 'gui')
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertNotIn('USER ACTION REQUIRED', result.stdout)
        self.assertIn('No user action is required', result.stdout)
        self.assertEqual([], report['userActions'])
        statuses = self.statuses(report)
        self.assertEqual('working', statuses['dotnet-sdk'])
        self.assertEqual('working', statuses['dotnet-runtime'])
        # Locating a tool is not proof that it builds or renders.
        self.assertEqual('unverified', statuses['build'])
        self.assertEqual('unverified', statuses['headless-rendering'])

    def test_a_wrong_sdk_or_runtime_is_misconfigured_rather_than_missing(self):
        self.tool('git', 'echo "git version 2.43.0"')
        self.dotnet(sdk='9.0.100', runtime='9.0.0')
        result, report = self.preflight()
        statuses = self.statuses(report)
        self.assertEqual(1, result.returncode)
        self.assertEqual('misconfigured', statuses['dotnet-sdk'])
        self.assertEqual('misconfigured', statuses['dotnet-runtime'])
        self.assertIn(PINNED_SDK, result.stdout)

    def test_optional_and_unrelated_capabilities_never_block_or_prompt(self):
        self.tool('git', 'echo "git version 2.43.0"')
        self.dotnet()
        result, report = self.preflight()
        ids = set(self.statuses(report))
        self.assertEqual(0, result.returncode)
        self.assertFalse(ids & {'headless-rendering', 'avalonia-devtools-mcp', 'wasm-workload', 'android-workload', 'ios-toolchain'})

        result, report = self.preflight('--task', 'gui')
        self.assertEqual('unavailable', self.statuses(report)['avalonia-devtools-mcp'])
        self.assertEqual(0, result.returncode)
        self.assertIn('Optional capabilities that are missing', result.stdout)

    def test_platform_toolchains_are_requested_only_for_their_task(self):
        self.tool('git', 'echo "git version 2.43.0"')
        self.dotnet()
        result, report = self.preflight('--task', 'android')
        self.assertEqual(1, result.returncode)
        self.assertEqual(['android-workload', 'android-sdk'], report['userActions'])
        self.assertNotIn('ios-toolchain', self.statuses(report))


@unittest.skipUnless(os.name == 'posix', 'The fake toolchains are shell scripts.')
class SubmodulePreflightTests(FakeToolchain):
    """#582 (TD, epic #200): preflight detects a declared submodule that was never initialized, reports the
    initialization command before any build, and downloads nothing itself. The checks run a copy of the script
    in a scratch workspace, so they hold whatever the state of this checkout's own submodules."""

    def setUp(self):
        super().setUp()
        self.workspace = self.directory / 'workspace'
        (self.workspace / 'scripts').mkdir(parents=True)
        (self.workspace / '.agents').mkdir()
        shutil.copy(PREFLIGHT, self.workspace / 'scripts/preflight.py')
        shutil.copy(ROOT / '.agents/capabilities.json', self.workspace / '.agents/capabilities.json')
        shutil.copy(ROOT / 'global.json', self.workspace / 'global.json')
        (self.workspace / '.gitmodules').write_text('[submodule "external/Library"]\n\tpath = external/Library\n'
                                                    '\turl = https://example.invalid/library.git\n', encoding='utf-8')
        self.script = self.workspace / 'scripts/preflight.py'
        # Any attempt to fetch the sources would go through git and leave this marker.
        self.tool('git', f'[ "$1" = --version ] || echo "$@" >> "{self.directory}/git-calls"; echo "git version 2.43.0"')
        self.dotnet()

    def details(self, report):
        return {item['id']: item['detail'] for item in report['capabilities']}

    def assert_initialization_is_requested(self):
        result, report = self.preflight()
        self.assertEqual(1, result.returncode, result.stdout)
        self.assertEqual(['submodules', 'build'], report['userActions'])
        self.assertEqual('misconfigured', self.statuses(report)['submodules'])
        self.assertIn('external/Library', self.details(report)['submodules'])
        self.assertIn('git submodule update --init --recursive', self.details(report)['submodules'])
        self.assertIn('Request: Run `git submodule update --init --recursive`', result.stdout)
        # The build is reported as blocked by the sources rather than attempted.
        self.assertEqual('unavailable', self.statuses(report)['build'])
        self.assertIn('external/Library', self.details(report)['build'])
        self.assertFalse((self.directory / 'git-calls').exists(), 'The preflight must not fetch the submodule itself.')

    def test_a_submodule_directory_that_was_never_created_is_reported_with_the_command(self):
        self.assert_initialization_is_requested()

    def test_an_empty_submodule_directory_is_reported_with_the_command(self):
        (self.workspace / 'external/Library').mkdir(parents=True)
        self.assert_initialization_is_requested()

    def test_an_initialized_submodule_needs_no_action(self):
        (self.workspace / 'external/Library').mkdir(parents=True)
        (self.workspace / 'external/Library/Library.csproj').write_text('<Project />\n', encoding='utf-8')
        result, report = self.preflight()
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertEqual([], report['userActions'])
        self.assertEqual('working', self.statuses(report)['submodules'])
        self.assertEqual('unverified', self.statuses(report)['build'])

    def test_a_repository_without_submodules_needs_no_action(self):
        (self.workspace / '.gitmodules').unlink()
        result, report = self.preflight()
        self.assertEqual(0, result.returncode, result.stdout)
        self.assertEqual('working', self.statuses(report)['submodules'])


class CapabilityManifestTests(unittest.TestCase):
    def test_every_capability_states_its_purpose_request_and_a_known_probe(self):
        sys.path.insert(0, str(ROOT / 'scripts'))
        import preflight
        ids = [capability['id'] for capability in MANIFEST['capabilities']]
        self.assertEqual(len(ids), len(set(ids)))
        for capability in MANIFEST['capabilities']:
            with self.subTest(capability['id']):
                self.assertIn(capability['scope'], SCOPES)
                self.assertIsInstance(capability['required'], bool)
                self.assertTrue(capability['purpose'].strip() and capability['request'].strip())
                kind = capability['probe'].partition(':')[0].replace('-', '_')
                self.assertTrue(hasattr(preflight.Probes, 'probe_' + kind), capability['probe'])

    def test_paid_tooling_is_optional_and_states_its_cost(self):
        devtools = next(item for item in MANIFEST['capabilities'] if item['id'] == 'avalonia-devtools-mcp')
        self.assertFalse(devtools['required'])
        self.assertIn('Paid', devtools['cost'])
        self.assertIn('approval', devtools['request'])

    def test_root_instructions_mandate_the_preflight_and_the_gui_loop(self):
        instructions = (ROOT / 'AGENTS.md').read_text(encoding='utf-8')
        self.assertIn('python3 scripts/preflight.py', instructions)
        self.assertIn('USER ACTION REQUIRED', instructions)
        self.assertIn('python3 scripts/capture_gui.py', instructions)
        self.assertTrue((ROOT / '.agents/skills/bookproof-gui-workflow/SKILL.md').is_file())
        self.assertTrue((ROOT / 'docs/downloads/coding-skills/bookproof-gui-workflow.zip').is_file())

    def test_the_repository_declares_only_the_free_documentation_server(self):
        servers = json.loads((ROOT / '.mcp.json').read_text(encoding='utf-8'))['mcpServers']
        self.assertEqual({'avalonia-docs'}, set(servers))
        self.assertNotIn('env', servers['avalonia-docs'])


if __name__ == '__main__':
    unittest.main()
