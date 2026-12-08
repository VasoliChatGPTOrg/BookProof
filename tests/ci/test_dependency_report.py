"""Keep the dependency report complete: every restored package, its findings, the pins and the workflow tools.

Specification: issue #519 (parent #513), which requires a dependency freshness and security report covering direct and
transitive, outdated, deprecated and vulnerable packages plus native pins and tooling, and deterministic pins for every
tool the workflows and browser checks use.
"""
from pathlib import Path
import json
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from dependency_report import packages, pins, render, workflow_tools


def listing(*projects):
    return {'projects': [{'path': f'/repo/src/{name}/{name}.csproj', 'frameworks': [{'framework': 'net11.0', **groups}]}
                         for name, groups in projects]}


class PackageTests(unittest.TestCase):
    # Issue #519: the report lists direct and transitive, outdated, deprecated and vulnerable packages.
    def test_the_inventory_counts_every_restored_package_once_with_its_latest_version_and_findings(self):
        restored = packages({
            'inventory': listing(('BookProof.App', {'topLevelPackages': [{'id': 'Svg.Skia', 'resolvedVersion': '4.9.1'}],
                                                    'transitivePackages': [{'id': 'ExCSS', 'resolvedVersion': '4.3.1'}]}),
                                 ('BookProof.SingleView', {'topLevelPackages': [{'id': 'Svg.Skia', 'resolvedVersion': '4.9.1'}]})),
            'outdated': listing(('BookProof.App', {'topLevelPackages': [{'id': 'Svg.Skia', 'resolvedVersion': '4.9.1', 'latestVersion': '5.2.5'}]})),
            'vulnerable': listing(('BookProof.App', {'transitivePackages': [{'id': 'ExCSS', 'resolvedVersion': '4.3.1',
                                                                             'vulnerabilities': [{'severity': 'High', 'advisoryurl': 'https://example.test/1'}]}]}),
                                  ('BookProof.SingleView', {'transitivePackages': [{'id': 'ExCSS', 'resolvedVersion': '4.3.1',
                                                                                    'vulnerabilities': [{'severity': 'High', 'advisoryurl': 'https://example.test/1'}]}]})),
            'deprecated': listing(('BookProof.App', {'topLevelPackages': [{'id': 'Svg.Skia', 'resolvedVersion': '4.9.1', 'deprecationReasons': ['Legacy'],
                                                                           'alternativePackage': {'id': 'Svg.Skia.Next'}}]})),
        })
        by_id = {package.id: package for package in restored}
        self.assertEqual(sorted(by_id), ['ExCSS', 'Svg.Skia'])
        self.assertEqual(by_id['Svg.Skia'].projects, {'BookProof.App', 'BookProof.SingleView'})
        self.assertTrue(by_id['Svg.Skia'].direct and by_id['Svg.Skia'].outdated)
        self.assertEqual(by_id['Svg.Skia'].findings, ['deprecated (Legacy), use Svg.Skia.Next'])
        self.assertEqual(by_id['ExCSS'].findings, ['High https://example.test/1'])
        self.assertFalse(by_id['ExCSS'].direct or by_id['ExCSS'].outdated)

    def test_the_report_lists_findings_newer_releases_and_the_inventory_size(self):
        restored = packages({'inventory': listing(('BookProof.Core', {'topLevelPackages': [{'id': 'DiffPlex', 'resolvedVersion': '1.9.0'}]})),
                             'outdated': listing(('BookProof.Core', {'topLevelPackages': [{'id': 'DiffPlex', 'resolvedVersion': '1.9.0', 'latestVersion': '2.0.0'}]}))})
        report = render(restored, {'DiffPlexVersion': '1.9.0'}, {('actions/checkout', 'v7'): {'build.yml'}}, {'fflate': '0.8.3'},
                        {'actions/checkout': 'v7.0.1'}, {'fflate': '0.8.3'})
        self.assertIn('NuGet reports no vulnerable or deprecated package.', report)
        self.assertIn('| DiffPlex | 1.9.0 | 2.0.0 | direct | BookProof.Core |', report)
        self.assertIn('| actions/checkout | v7 | v7.0.1 | build.yml |', report)
        self.assertIn('1 restored packages, 1 with a newer release, 0 with findings.', report)


class PinTests(unittest.TestCase):
    # Issue #519: the report names the native and SDK pins the build selects.
    def test_pins_are_the_version_properties_and_the_sdk_but_not_settings(self):
        props = '<AvaloniaVersion>12.2.1</AvaloniaVersion><Version>$(BuildVersion)</Version><LangVersion>15.0</LangVersion>'
        self.assertEqual(pins(props, json.dumps({'sdk': {'version': '11.0.100'}})),
                         {'AvaloniaVersion': '12.2.1', 'LangVersion': '15.0', 'SDK (global.json)': '11.0.100'})

    def test_the_repository_pins_every_version_it_names_once(self):
        named = pins((ROOT / 'Directory.Build.props').read_text(encoding='utf-8'), (ROOT / 'global.json').read_text(encoding='utf-8'))
        for pin in ('AvaloniaVersion', 'PdfiumVersion', 'RoslynVersion', 'AngleSharpVersion', 'SDK (global.json)'):
            self.assertIn(pin, named)


class WorkflowToolTests(unittest.TestCase):
    # Issue #519: GitHub Actions and toolchains are inventoried and pinned deterministically.
    def test_actions_and_toolchains_are_listed_with_the_workflows_that_use_them(self):
        used = workflow_tools({'build.yml': "- uses: actions/setup-node@v7\n  with:\n    node-version: '26'\n",
                               'mobile.yml': '- uses: actions/setup-node@v7\n'})
        self.assertEqual(used, {('actions/setup-node', 'v7'): {'build.yml', 'mobile.yml'}, ('node toolchain', '26'): {'build.yml'}})

    def test_every_workflow_names_a_major_release_of_each_action_and_an_exact_toolchain(self):
        texts = {path.name: path.read_text(encoding='utf-8') for path in (ROOT / '.github' / 'workflows').glob('*.yml')}
        for (name, version), workflows in workflow_tools(texts).items():
            with self.subTest(tool=name, workflows=sorted(workflows)):
                self.assertNotIn('x', version, 'A toolchain floats over every release instead of naming one')
                if '/' in name:
                    # Issue #519 asks for a named release line rather than a floating reference. Most actions call
                    # theirs `vN`; JetBrains/qodana-action publishes no `vN` and names its line by calendar release
                    # (`v2026.3`, added with the owner's Qodana workflow request of 2026-12-06), which is the same pin.
                    self.assertRegex(version, r'^v(\d+|20\d\d\.\d+)$')


class BrowserCheckTests(unittest.TestCase):
    # Issue #519: browser tooling uses deterministic pins with existing supply-chain controls (a committed lockfile).
    def test_browser_checks_pin_exact_versions_in_a_committed_lockfile(self):
        manifest = json.loads((ROOT / 'tests' / 'browser' / 'package.json').read_text(encoding='utf-8'))
        lock = json.loads((ROOT / 'tests' / 'browser' / 'package-lock.json').read_text(encoding='utf-8'))
        for name, version in manifest['devDependencies'].items():
            with self.subTest(package=name):
                self.assertRegex(version, r'^\d+\.\d+\.\d+$')
                self.assertEqual(lock['packages'][f'node_modules/{name}']['version'], version)


if __name__ == '__main__':
    unittest.main()
