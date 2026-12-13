"""MOD-01 and MOD-23 (#644, #666) expose current verification ownership and tested package provenance in Actions."""
import json
import re
import tempfile
import unittest
from pathlib import Path

from test_module_build import FIRST_COMMIT, SECOND_COMMIT, ROOT, inputs, module
from module_build import plan
from module_report import package_report, scope_report


class ModuleReportTests(unittest.TestCase):
    def assert_pending(self, report, heading, names):
        entries = '\n'.join(f'- {name}' for name in names)
        self.assertIn(f'<details><summary>{heading} without packaged application code</summary>\n\n{entries}\n\n</details>', report)

    def test_version_impact_matches_planning_with_shared_transitive_dependencies(self):
        # #644 and #666. Changing A reaches D through B and C. Count D once,
        # preserve case-insensitive package resolution and exclude unrelated E.
        modules = [module('E'), module('D', ['B', 'C']), module('B', ['a']), module('C', ['A']), module('A')]
        registry = {'schema': 1, 'modules': modules}
        files = inputs(modules)

        def versions(source):
            return {m['id']: m['version'] for m in plan(registry, source)['modules']}

        report = scope_report(ROOT, [], registry)
        before = versions(files)
        self.assertIn('**2 of 5** packages have no downstream package consumers.', report)
        for entry in modules:
            after = versions(files | {entry['project']: ('100644', 'changed')})
            affected = sum(before[name] != after[name] for name in before)
            row = f"| {entry['id']} | {affected} |"
            self.assertEqual(1 if affected > 1 else 0, report.splitlines().count(row), entry['id'])
        self.assertLess(report.index('| BookProof.Module.A | 4 |'), report.index('| BookProof.Module.B | 2 |'))
        self.assertLess(report.index('| BookProof.Module.B | 2 |'), report.index('| BookProof.Module.C | 2 |'))

    def test_registered_packages_match_the_functional_inventory(self):
        # #644 section 5: an owner can have several packages. Platform heads and
        # the build-time generator must never inflate functional coverage.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        inventory = (ROOT / 'docs/design/MODULE-INVENTORY-644.md').read_text()
        section = inventory.split('## 5. Proposed module owners', 1)[1].split('```mermaid', 1)[0]
        owners = re.findall(r'^\| \*\*([^*]+)\*\*', section, re.MULTILINE)
        owners.remove('Heads')
        self.assertCountEqual(owners, registry['functional_owners'])
        packages = [package for group in registry['functional_owners'].values() for package in group]
        # #647 supersedes the single-layer plan in 88f21189. Keep the exact coverage
        # check and account for each workspace package separately from its shared features.
        kinds = (ROOT / 'src/BookProof.Core/Workspace/Surfaces/WorkspaceCatalog.cs').read_text()
        # #647 keeps the persisted identities in Core and moves live defaults to individual packages.
        members = kinds.split('public enum WorkspaceKind', 1)[1].split('{', 1)[1].split('}', 1)[0]
        names = [member.strip() for member in members.split(',') if member.strip()]
        self.assertTrue(all(registry['workspaces'].values()))
        self.assertEqual(names, list(registry['workspaces']))
        packages.extend(package for package in registry['workspaces'].values() if package)
        self.assertCountEqual(packages, [m['id'] for m in registry['modules'] if m['id'] != 'BookProof.Module.Generators'])

    def test_workspace_packages_are_measured_independently_from_shared_features(self):
        # #647 and #644: a workspace using validation commands cannot count as a second Findings module.
        registry = {'modules': [module('Findings'), module('Accessibility')],
                    'functional_owners': {'Findings': ['BookProof.Module.Findings']},
                    'workspaces': {'Accessibility': 'BookProof.Module.Accessibility', 'Review': None}}
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            sources = ['src/Findings/Check.cs', 'src/Accessibility/Layout.cs']
            for name in sources:
                (root / name).parent.mkdir(parents=True)
                (root / name).write_text('class Example {}\n')
            self.assertIn('**0 of 2 built-in workspaces (0.0%)**', scope_report(root, sources[:1], registry))
            report = scope_report(root, sources, registry)
            self.assertIn('**1 of 1 functional owners (100.0%)**', report)
            self.assertIn('**1 of 2 built-in workspaces (50.0%)**', report)
            self.assertIn('Workspace packages cover Accessibility.', report)
            # #644 and #647 (fe54f9f4). Report absent layouts separately, even when all feature owners are present.
            self.assert_pending(report, '1 workspace', ['Review'])
            self.assertNotIn('functional areas without packaged', report)

    def test_coverage_requires_production_source_and_counts_each_owner_once(self):
        # #644 and #643: two Print producers represent a single owner. Shared
        # fixtures, test-only or blank projects and build tools cannot count as extraction.
        registry = {'modules': [module(name) for name in ('Generators', 'Print', 'PrintUi', 'Search', 'Reading')],
                    'functional_owners': {'Print': ['BookProof.Module.Print', 'BookProof.Module.PrintUi'],
                                          'Search': ['BookProof.Module.Search'], 'Reading': ['BookProof.Module.Reading'],
                                          'Shared UI': []}}
        files = ['src/Generators/Build.cs', 'src/Print/Page.cs', 'src/PrintUi/Dialog.cs',
                 'src/Host/App.cs', 'tests/Search/SearchTest.cs', 'src/Reading/Empty.cs']
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name in files:
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text('  \n' if name.endswith('Empty.cs') else 'class Example {}\n')
            report = scope_report(root, [*files, files[1]], registry)
            self.assertIn('**1 of 4 functional owners (25.0%)** have packaged application code', report)
            self.assertIn('Packaged code belongs to Print.', report)
            self.assertIn('**25.0% of application code**', report)
            self.assertIn('**0 of 4 functional owners (0.0%)**', scope_report(root, [], registry))
            # #644 (88f21189). Include test-only, empty and unregistered areas in inventory order.
            self.assert_pending(report, '3 functional areas', ['Search', 'Reading', 'Shared UI'])
            self.assert_pending(scope_report(root, [], registry), '4 functional areas', list(registry['functional_owners']))

    def test_one_feature_package_can_start_without_a_workspace_and_vice_versa(self):
        # #644 and #647 (44dd63a6). Reading's layout can ship before its reader, and a shared
        # command can be packaged before its own workspace. Report each missing side independently.
        registry = {'modules': [module('Reader'), module('Layout'), module('Findings')],
                    'functional_owners': {'Reading': ['BookProof.Module.Reader'], 'Review': ['BookProof.Module.Findings']},
                    'workspaces': {'Reading': 'BookProof.Module.Layout', 'Review': None}}
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            paths = ['src/Layout/Layout.cs', 'src/Findings/Check.cs', 'src/Reader/Reader.cs']
            for source in paths:
                path = root / source
                path.parent.mkdir(parents=True)
                path.write_text('class Example {}')
            report = scope_report(root, paths[:2], registry)
            self.assert_pending(report, '1 functional area', ['Reading'])
            self.assert_pending(report, '1 workspace', ['Review'])
            self.assert_pending(scope_report(root, [], registry), '2 workspaces', ['Reading', 'Review'])
            registry['workspaces'] = {'Reading': 'BookProof.Module.Layout'}
            self.assertNotIn('without packaged application code', scope_report(root, paths, registry))

    def test_ownership_is_distinct_from_the_integration_formatter_scope(self):
        # #644: linked files count once, shared fixtures stay central and formatter-only exceptions remain visible.
        registry = {'modules': [module('A')]}
        sources = {'src/A/Component.cs': '\ufeff\nclass Component\n{\n}\n',
                   'src/A/GlobalUsings.cs': 'global using System;',
                   'src/App/Host.cs': 'class Host {}\n  \n',
                   'tests/A/Test.cs': 'class Test {}',
                   'tests/Fixtures/Shared.cs': 'class Shared {}',
                   'tools/Scan/Tool.cs': '// comment\nclass Tool {}',
                   'src/App/Theme.axaml': '<Styles />'}
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name, contents in sources.items():
                path = root / name
                path.parent.mkdir(exist_ok=True, parents=True)
                path.write_text(contents, encoding='utf-8')
            report = scope_report(root, [*sources, 'src/App/Host.cs'], registry)
        self.assertIn('4 of 5 application lines (80.0%)', report)
        self.assertIn('| BookProof.Module.A | 4 | 1 | 0 |', report)
        self.assertIn('| Integration | 1 | 1 | 2 |', report)
        self.assertIn('**5** nonblank C# lines in 4 files', report)

    def test_host_breakdown_only_counts_application_files_still_owned_by_integration(self):
        # #644: keep the startup and platform reference point distinct from Studio and dialog
        # feature code. A linked file has one owner and a newly packaged folder drops out.
        sources = ['src/BookProof.App/Program.cs', 'src/BookProof.App/Startup/Credentials/Store.cs',
                   'src/BookProof.SingleView/Startup/Browser.cs', 'src/BookProof.Android/Activity.cs',
                   'src/BookProof.iOS/Delegate.cs', 'src/BookProof.Browser/Program.cs',
                   'src/BookProof.App/Studio/Editing/Editor.cs', 'src/BookProof.App/Dialogs/Picker.cs',
                   'src/BookProof.App/Lexicon/Lookup.cs', 'src/BookProof.App/StudioTools/Tool.cs',
                   'src/NewProject/Feature.cs', 'src/Shared.cs', 'tests/Desktop/Fixture.cs', 'tools/Helpers/Example.cs']
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for source in sources:
                path = root / source
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text('class Example {}\n \n// tracked\n', encoding='utf-8')
            report = scope_report(root, [*sources, sources[0]], {'modules': []})
            self.assertIn('**24** nonblank application lines in 12 files', report)
            self.assertIn('| Desktop root, Startup and platform heads | 6 | 12 |', report)
            self.assertIn('| Studio | 1 | 2 |', report)
            self.assertIn('| Dialogs | 1 | 2 |', report)
            self.assertIn('| Other desktop folders | 2 | 4 |', report)
            self.assertIn('| Other projects | 2 | 4 |', report)

            feature = module('Lexicon')
            feature['project'] = 'src/BookProof.App/Lexicon/Feature.csproj'
            packaged = scope_report(root, sources, {'modules': [feature]})
            self.assertIn('**22** nonblank application lines in 11 files', packaged)
            self.assertIn('| Other desktop folders | 1 | 2 |', packaged)

    def test_studio_window_breakdown_is_a_subset_of_current_integration(self):
        # #644: locate the largest StudioWindow areas while counting linked platform sources once.
        # Similar names, helpers and a packaged subfolder must not inflate the remaining window size.
        studio = 'src/BookProof.App/Studio/'
        files = {studio + 'Editing/Code/StudioWindow.Selection.cs': 4,
                 studio + 'Editing/StudioWindow.Edit.cs': 1,
                 studio + 'Shell/StudioWindow.cs': 5,
                 studio + 'StudioWindow.Start.cs': 2,
                 studio + 'Shell/StudioWindowHelper.cs': 3,
                 'src/BookProof.App/StudioTools/StudioWindow.Fake.cs': 1,
                 'tests/Desktop/StudioWindow.Fake.cs': 9}
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name, count in files.items():
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text('// fixture\n\n' * count, encoding='utf-8')
            report = scope_report(root, [*files, studio + 'Shell/StudioWindow.cs'], {'modules': []})
            self.assertIn('**16** nonblank application lines in 6 files', report)
            self.assertIn('**12** lines in 4 StudioWindow files (75.0% of integration)', report)
            self.assertIn('| Editing | 2 | 5 |', report)
            self.assertIn('| Studio root | 1 | 2 |', report)
            self.assertLess(report.index('| Editing |'), report.index('| Shell |'))

            feature = module('Editing')
            feature['project'] = studio + 'Editing/Editor.csproj'
            packaged = scope_report(root, files, {'modules': [feature]})
            self.assertIn('**7** lines in 2 StudioWindow files (63.6% of integration)', packaged)
            self.assertNotIn('| Editing |', packaged)
            only_tests = scope_report(root, ['tests/Desktop/StudioWindow.Fake.cs'], {'modules': []})
            self.assertNotIn('StudioWindow', only_tests)

    def test_report_distinguishes_feature_extraction_from_core_and_build_tools(self):
        # #644: the large mandatory Core and the generator can mask how much of the shell is still integrated.
        # Resolve the package roots from the manifest, including a relocated Core and a shared linked source.
        core = module('Core')
        core['project'] = 'src/Domain/BookProof.Core.csproj'
        registry = {'modules': [core, module('Generators'), module('Lexicon')]}
        base = ['src/Domain/Engine.cs', 'src/Generators/Catalog.cs']
        sources = [*base, 'src/Lexicon/Lookup.cs', 'src/App/Studio.cs', 'tests/Domain/EngineTest.cs']
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for index, source in enumerate(sources, start=1):
                path = root / source
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text('// example\n' * index, encoding='utf-8')
            report = scope_report(root, [*sources, sources[2]], registry)
            self.assertIn('6 of 10 application lines (60.0%)', report)
            self.assertIn('Outside Core and Generators, packages own **3 of 7 application lines (42.9%)**.', report)
            self.assertIn('0 of 0 application lines (n/a)', scope_report(root, base, registry))
            self.assertNotIn('Outside Core', scope_report(root, sources, {'modules': [module('Lexicon')]}))

    def test_empty_registry_can_still_report_the_source_scope(self):
        # #666 supports a host with no registered producers.
        report = scope_report(ROOT, [], {'modules': []})
        self.assertIn('0 of 0 application lines (n/a)', report)
        self.assertIn('| Integration | 0 | 0 | 0 |', report)
        self.assertIn('**0** nonblank application lines in 0 files', report)
        self.assertNotIn('| Source location |', report)

    def test_only_other_commits_are_identified_as_reused(self):
        # #666: the lock proves provenance but cannot distinguish a same-commit retry from a fresh build.
        report = package_report([{'id': 'BookProof.Module.A', 'source_commit': FIRST_COMMIT},
                                 {'id': 'BookProof.Module.B', 'source_commit': SECOND_COMMIT}], SECOND_COMMIT)
        self.assertIn('Reused **1 of 2** packages from other commits', report)
        self.assertIn(f'/commit/{FIRST_COMMIT}) | Reused |', report)
        self.assertIn(f'/commit/{SECOND_COMMIT}) | Current commit |', report)

    def test_only_the_completed_composition_reports_verified_packages(self):
        # #666: a prepared plan alone must never claim that the package tests ran.
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        self.assertLess(workflow.index('module_report.py scope'), workflow.index('# Generated module jobs'))
        composition = workflow.split('  module-builds:\n', 1)[1].split('  intermodule-tests:\n', 1)[0]
        self.assertLess(composition.index('module_build.py build --cache-only'), composition.index('module_report.py packages'))
