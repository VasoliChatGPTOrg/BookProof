"""Module orchestration regression tests (MOD-22/23)."""
from contextlib import redirect_stdout
import io
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from threading import Event
import unittest
from unittest.mock import patch
import zipfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from module_build import InputIndex, plan, tracked, write_references, verified_receipt, cached_modules, materialize, verify, build_one, build_isolated, inspect_projects, run_contract, native_test_matrix, package_name, file_sha, WORK, CACHE, PACKAGE_DOCUMENTS, SOURCE_REPOSITORY
from scoped_quality import config, run_qodana, DOWNSTREAM_USAGE_RULES

FIRST_COMMIT = 'a' * 40
SECOND_COMMIT = 'b' * 40


def module(name, dependencies=()):
    return {'id': 'BookProof.Module.' + name, 'version': '1.0.0',
            'project': 'src/' + name + '/' + name + '.csproj',
            'dependencies': ['BookProof.Module.' + x for x in dependencies],
            'inputs': [], 'tests': [{'project': 'tests/' + name + '/Tests.csproj', 'kind': 'test'}]}


def inputs(modules):
    return {p: ('100644', 'a') for m in modules
            for p in [m['project'], m['tests'][0]['project']]}


def package_repository(commit, url=SOURCE_REPOSITORY):
    return f'<repository type="git" url="{url}" commit="{commit}"/>'


# #663, eb410589. Give the existing analyzer, origin, dependency and matrix fixtures
# the same package documents as dotnet pack. Keep each test's own manifest evidence.
NOTICE_METADATA = '<readme>README.md</readme><license type="expression">AGPL-3.0-only</license>'


def package_documents():
    return {Path(source).name: (ROOT / source).read_bytes() for source in PACKAGE_DOCUMENTS}


def write_package(archive, package_id, version, repository, *, name=None, dependencies='',
                  documents=None, notices=NOTICE_METADATA):
    contents = package_documents() if documents is None else documents
    for filename, data in contents.items():
        archive.writestr(filename, data)
    namespace = ' xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"' if dependencies else ''
    archive.writestr((name or package_id) + '.nuspec',
                     f'<package{namespace}><metadata><id>{package_id}</id><version>{version}</version>'
                     f'{repository}{notices}{dependencies}</metadata></package>')


# #647 covers Edit (d61c4aa8, 941f04da), Compare (8891740c), Reading (#441) and all five Print pages (#442).
RIBBON_WORKSPACES = {'Edit', 'Compare', 'Reading', 'Print', 'Publishing', 'Automation'}


class ModuleBuildTests(unittest.TestCase):
    # #665. Indexing must preserve exact files, literal directories, glob matches and
    # submodule pins without pulling sibling packages into a module's version.
    def test_input_index_keeps_package_boundaries_and_gitlinks(self):
        files = {p: ('100644', FIRST_COMMIT) for p in (
            'src/A/X.cs', 'src/A/Parts/Y.cs', 'src/A.Tests/Z.cs', 'Directory.Build.props', 'LICENSE')}
        files['external/Engine'] = ('160000', SECOND_COMMIT)
        index = InputIndex(files)
        patterns = ['src/A', 'Directory.Build.*', 'external/Engine/src', 'LICENSE']
        expected = sorted(set(files) - {'src/A.Tests/Z.cs'})
        self.assertEqual(expected, list(index.select(patterns)))
        self.assertEqual(expected, list(index.select(reversed(patterns))))
        self.assertEqual(['src/A/X.cs'], list(index.select(['src/A/?.cs'])))
        self.assertEqual({}, index.select(['src/Missing']))
        self.assertEqual(['src/A.Tests/Z.cs'], list(index.select(['src/A.Tests/'])))

    def test_ribbon_contract_changes_reach_only_the_renderer_and_contributors(self):
        # #647: a layout change stays in the renderer. A description change reaches its actual consumers.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        before = {m['id']: m['version'] for m in plan(registry, files)['modules']}
        path = 'src/BookProof.Ribbon.Contracts/RibbonItem.cs'
        changed = {**files, path: (files[path][0], 'a' * 40)}
        after = plan(registry, changed)['modules']
        consumers = {registry['workspaces'][name] for name in RIBBON_WORKSPACES}
        # #647 (0a615f82, c0bf84be). Book providers use the portable search contract without the renderer.
        consumers.add('BookProof.Module.Navigation')
        # #651: the shared status contribution contract is portable, independent of the ribbon renderer.
        consumers.add('BookProof.Module.Shell')
        # #653: the dictionary module contributes its own command placements.
        consumers.add('BookProof.Module.Lexicon')
        # #655. Reading owns the fields selected by the portable ribbon descriptors.
        consumers.add('BookProof.Module.Reading')
        # #647. Panel owners describe their actions in the portable contract without importing the renderer.
        consumers.update('BookProof.Module.' + name for name in ('Automation', 'Formatting', 'Proofing', 'Publishing', 'SourceEditing'))
        self.assertEqual({'BookProof.Module.Ribbon.Contracts', 'BookProof.Module.Ribbon', *consumers},
                         {m['id'] for m in after if m['version'] != before[m['id']]})

    def test_zero_modules_is_supported(self):
        self.assertEqual([], plan({'schema': 1, 'modules': []}, {})['modules'])

    def test_partial_registry_only_skips_print_sources_when_print_is_packaged(self):
        # #667: an unrelated packaged module still leaves Print in the integrated source build.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        self.assertTrue(plan(registry, files)['has_prebuilt_print'])
        registry['modules'] = [m for m in registry['modules'] if m['id'] != 'BookProof.Module.Print']
        registry['contracts'] = []
        partial = plan(registry, files)
        self.assertTrue(partial['modules'])
        self.assertFalse(partial['has_prebuilt_print'])

    def test_scripted_zotero_response_only_invalidates_its_provider_package(self):
        # #667: the provider and Studio share this response, but a changed header
        # must not rebuild Core, References, Print or their unrelated contracts.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        fixture, = (name for name in files if name.endswith('/ZoteroTestResponse.cs'))
        before = plan(registry, files)
        after = plan(registry, files | {fixture: ('100644', 'changed')})
        previous = {item['id']: item['fingerprint'] for item in before['modules']}
        changed = [item['id'] for item in after['modules'] if item['fingerprint'] != previous[item['id']]]
        # #659: only the desktop adapter consumes the optional provider's credential contract.
        self.assertEqual(['BookProof.Module.Zotero', 'BookProof.Module.Zotero.Desktop'], changed)
        self.assertEqual(before['contracts'], after['contracts'])

    def test_dependency_change_propagates_without_rebuilding_unrelated_module(self):
        modules = [module('B', ['A']), module('C'), module('A')]
        files = inputs(modules)
        registry = {'schema': 1, 'modules': modules}
        first = plan(registry, files)
        files['src/A/extra.cs'] = ('100644', 'changed')
        second = plan(registry, files)
        old, new = ({m['id']: m for m in p['modules']} for p in (first, second))
        self.assertNotEqual(old['BookProof.Module.A']['version'], new['BookProof.Module.A']['version'])
        self.assertNotEqual(old['BookProof.Module.B']['version'], new['BookProof.Module.B']['version'])
        self.assertEqual(old['BookProof.Module.C']['version'], new['BookProof.Module.C']['version'])
        self.assertEqual(new['BookProof.Module.A']['version'],
                         new['BookProof.Module.B']['resolved_dependencies']['BookProof.Module.A'])
        self.assertLess([m['id'] for m in second['modules']].index('BookProof.Module.A'),
                        [m['id'] for m in second['modules']].index('BookProof.Module.B'))

    def test_contract_fingerprint_depends_only_on_declared_modules(self):
        modules = [module('A'), module('B'), module('C')]
        registry = {'schema': 1, 'modules': modules, 'contracts': [
            {'id': 'AB', 'project': 'tests/Contracts/AB.csproj', 'kind': 'test',
             'dependencies': ['BookProof.Module.A', 'BookProof.Module.B']}]}
        files = inputs(modules)
        files['tests/Contracts/AB.csproj'] = ('100644', 'a')
        first = plan(registry, files)['contracts'][0]['key']
        files['src/C/C.csproj'] = ('100644', 'changed')
        self.assertEqual(first, plan(registry, files)['contracts'][0]['key'])
        files['src/A/A.csproj'] = ('100644', 'changed')
        self.assertNotEqual(first, plan(registry, files)['contracts'][0]['key'])

    def test_global_input_change_invalidates_all(self):
        modules = [module('A'), module('B')]
        files = inputs(modules)
        registry = {'schema': 1, 'modules': modules}
        first = plan(registry, files)
        files['Directory.Build.props'] = ('100644', 'changed')
        second = plan(registry, files)
        self.assertTrue(all(a['version'] != b['version'] for a, b in zip(first['modules'], second['modules'])))

    def test_contract_checks_out_only_declared_submodules_on_a_cache_miss(self):
        # #667: contract evidence covers the exact direct and transitive dependency bytes.
        # Only an evidence miss requires fetching the contract's declared fixtures.
        module_a, module_b, module_c = module('A', ['B']), module('B'), module('C')
        contract = {'id': 'AB', 'project': 'tests/Contracts/AB.csproj', 'kind': 'run',
                    'dependencies': [module_a['id']], 'inputs': ['external/Fixtures/assets']}
        modules = [module_a, module_b, module_c]
        files = inputs(modules)
        files[contract['project']] = ('100644', 'a')
        files['external/Fixtures'] = ('160000', 'fixtures')
        files['external/PeachPDF'] = ('160000', 'source')
        composition = plan({'schema': 1, 'modules': modules, 'contracts': [contract]}, files)
        planned = composition['contracts'][0]
        with tempfile.TemporaryDirectory() as tmp, patch('module_build.invoke') as invoke:
            root = Path(tmp)
            lock = root / WORK / 'composition.lock.json'
            lock.parent.mkdir(parents=True)
            packages = [{'id': m['id'], 'sha256': 'a' * 64, 'dependencies': m['resolved_dependencies']}
                        for m in composition['modules']]

            def lock_packages():
                lock.write_text(json.dumps({'modules': packages}))

            lock_packages()
            run_contract(root, planned)
            first, *_ = invoke.call_args_list
            self.assertEqual((root, 'git', 'submodule', 'update', '--init', '--recursive', '--', 'external/Fixtures'), first.args)
            self.assertEqual(3, invoke.call_count)
            invoke.reset_mock()
            next(p for p in packages if p['id'] == module_c['id'])['sha256'] = 'b' * 64
            lock_packages()
            run_contract(root, planned)
            invoke.assert_not_called()
            next(p for p in packages if p['id'] == module_b['id'])['sha256'] = 'c' * 64
            lock_packages()
            run_contract(root, planned)
            self.assertEqual(3, invoke.call_count)

    def test_module_and_contract_fingerprints_track_normalized_shared_inputs(self):
        # #667: changing a declared fixture invalidates its module or contract
        # evidence, including paths written with a leading ./.
        modules = [module('A'), module('B')]
        modules[0]['inputs'] = ['./tests/Fixtures/Module']
        contract = {'id': 'AB', 'project': 'tests/Contracts/AB.csproj', 'kind': 'run',
                    'dependencies': ['BookProof.Module.A', 'BookProof.Module.B'],
                    'inputs': ['./tests/Fixtures/Contract']}
        registry = {'schema': 1, 'modules': modules, 'contracts': [contract]}
        files = inputs(modules)
        files['tests/Contracts/AB.csproj'] = ('100644', 'test')
        files['tests/Fixtures/Module/input.txt'] = ('100644', 'old')
        files['tests/Fixtures/Contract/input.txt'] = ('100644', 'old')
        first = plan(registry, files)
        files['tests/Fixtures/Contract/input.txt'] = ('100644', 'new')
        changed_contract = plan(registry, files)
        self.assertEqual(first['key'], changed_contract['key'])
        self.assertNotEqual(first['contracts'][0]['key'], changed_contract['contracts'][0]['key'])
        files['tests/Fixtures/Module/input.txt'] = ('100644', 'new')
        changed_module = plan(registry, files)
        self.assertNotEqual(first['modules'][0]['version'], changed_module['modules'][0]['version'])
        self.assertEqual(first['modules'][1]['version'], changed_module['modules'][1]['version'])
        contract['inputs'] = ['../fixtures']
        with self.assertRaisesRegex(ValueError, 'Unsafe repository-relative path'):
            plan(registry, files)

    def test_module_tests_must_be_projects(self):
        # #667: declaring a tracked fixture as the test host cannot satisfy module test ownership.
        candidate = module('A')
        candidate['tests'][0]['project'] = 'tests/A/fixture.txt'
        with self.assertRaisesRegex(ValueError, 'Invalid or shared test project'):
            plan({'schema': 1, 'modules': [candidate]}, inputs([candidate]))

    def test_isolated_builds_checkout_only_owned_submodules(self):
        # #667: a dependent consumes its verified package without fetching the
        # package owner's external sources. A declared subtree tracks its gitlink.
        owner, consumer = module('A'), module('B', ['A'])
        owner['inputs'] = ['external/PrintEngine/src']
        registry = {'schema': 1, 'modules': [owner, consumer]}
        files = inputs([owner, consumer])
        files['external/PrintEngine'] = ('160000', 'old')
        files['external/Unrelated'] = ('160000', 'unrelated')
        first = plan(registry, files)
        files['external/PrintEngine'] = ('160000', 'new')
        composition = plan(registry, files)
        first_owner, first_consumer = first['modules']
        planned_owner, planned_consumer = composition['modules']
        self.assertNotEqual(first_owner['version'], planned_owner['version'])
        self.assertNotEqual(first_consumer['version'], planned_consumer['version'])
        self.assertEqual(['external/PrintEngine'], planned_owner['submodules'])
        self.assertEqual([], planned_consumer['submodules'])

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / WORK / 'feed').mkdir(parents=True)

            def fake_build(checkout, m, *args, source_commit):
                self.assertEqual(FIRST_COMMIT, source_commit)
                package = checkout / WORK / 'feed' / (m['id'] + '.' + m['version'] + '.nupkg')
                package.write_bytes(b'candidate')
                return package

            with patch('module_build.invoke') as invoke, patch('module_build.write_references'), \
                    patch('module_build.build_one', side_effect=fake_build):
                for m in composition['modules']:
                    build_isolated(root, composition, m, 'jb', root, source_commit=FIRST_COMMIT)
            checkouts = [call.args[1:] for call in invoke.call_args_list if call.args[1:3] == ('git', 'checkout')]
            self.assertEqual([('git', 'checkout', '--detach', FIRST_COMMIT)] * len(composition['modules']), checkouts)
            submodules = [call.args[1:] for call in invoke.call_args_list if call.args[1:3] == ('git', 'submodule')]
            self.assertEqual([('git', 'submodule', 'update', '--init', '--recursive', '--', 'external/PrintEngine')], submodules)

    def test_missing_dependency_and_cycle_fail(self):
        for modules in ([module('A', ['B'])], [module('A', ['B']), module('B', ['A'])]):
            with self.assertRaises(ValueError):
                plan({'schema': 1, 'modules': modules}, inputs(modules))

    def test_integration_solution_excludes_module_and_test_source(self):
        modules = [module('A')]
        composition = plan({'schema': 1, 'modules': modules}, inputs(modules))
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / 'BookProof.slnx').write_text('<Solution><Project Path="src/A/A.csproj"/>'
                '<Project Path="tests/A/Tests.csproj"/><Project Path="src/App/App.csproj"/></Solution>')
            write_references(root, composition)
            solution = ET.parse(root / WORK / 'BookProof.Integrated.slnx')
            self.assertEqual(['../../src/App/App.csproj'], [p.get('Path') for p in solution.findall('Project')])
            targets = (root / WORK / 'ModuleReferences.targets').read_text()
            self.assertIn('[' + composition['modules'][0]['version'] + ']', targets)
            self.assertIn('Use BookProofModuleReference instead of ProjectReference', targets)
            self.assertIn('Undeclared module dependency', targets)
            self.assertIn('BookProofResolvedModule', targets)

    def test_registered_modules_have_separate_owned_and_integrated_analysis(self):
        # #667, #670 and #653: registered source and tests are inspected in each
        # module job and omitted from the integrated solution and Qodana scope.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        composition = plan(registry, tracked(ROOT))
        modules = composition['modules']
        self.assertLessEqual({'BookProof.Module.Composition', 'BookProof.Module.Lexicon',
                              'BookProof.Module.Generators', 'BookProof.Module.Core', 'BookProof.Module.Print',
                              'BookProof.Module.Findings'}, {m['id'] for m in modules})

        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / 'BookProof.slnx').write_bytes((ROOT / 'BookProof.slnx').read_bytes())
            write_references(root, composition)
            solution = WORK + '/BookProof.Integrated.slnx'
            projects = {p.get('Path') for p in ET.parse(root / solution).iter('Project')}
            self.assertIn('../../src/BookProof.App/BookProof.App.csproj', projects)
            # #667: the dedicated Core/Print contract runs in its own matrix,
            # with both binary references allowed and its source absent here.
            contract = next(t for t in composition['contracts'] if t['id'] == 'core-print')
            self.assertNotIn('../../' + contract['project'], projects)
            references = ET.parse(root / WORK / 'ModuleReferences.targets')
            for dependency in contract['dependencies']:
                item = references.find(f".//BookProofModuleReference[@Update='{dependency}']")
                self.assertIn("'contract.core-print'", item.find('BookProofAllowedDependency').get('Condition'))
        integrated = config(ROOT, solution, 'integration', 'all')
        for module in modules:
            with self.subTest(module=module['id']):
                source = config(ROOT, WORK + '/Inspect.source.slnx', module['id'], 'source')
                tests = config(ROOT, WORK + '/Inspect.tests.slnx', module['id'], 'tests')
                source_project = module['project']
                source_root = json.dumps(str(Path(source_project).parent))
                self.assertNotIn('../../' + source_project, projects)
                self.assertIn(source_root, integrated)
                self.assertNotIn(source_root, source.rsplit('  - name: All\n', 1)[1])
                self.assertIn(source_root, tests)
                for test in module['tests']:
                    test_root = json.dumps(str(Path(test['project']).parent))
                    self.assertNotIn('../../' + test['project'], projects)
                    self.assertIn(test_root, integrated)
                    self.assertIn(test_root, source)
                    self.assertNotIn(test_root, tests)

    def test_findings_registry_changes_are_isolated_from_core_and_other_consumers(self):
        # #602: editing the registry or its tests must leave the mandatory save validator and its consumers reusable.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        owner = 'BookProof.Module.Findings'
        modules = {m['id']: m for m in plan(registry, files)['modules']}
        # #645: since the package now registers its own services it also consumes the composition contract.
        # #649: Findings owns the Problems panel, its text and the validation dialogs, so it consumes the accessor
        # generator and the shared UI package as well.
        self.assertEqual(['BookProof.Module.Composition', 'BookProof.Module.Core', 'BookProof.Module.ReviewEngine', 'BookProof.Module.Generators', 'BookProof.Module.UI'],
                         modules[owner]['dependencies'])
        self.assertEqual(['tests/BookProof.Findings.Tests/BookProof.Findings.Tests.csproj'],
                         [test['project'] for test in modules[owner]['tests']])
        for path in ('src/BookProof.Findings/FindingsRegistry.cs', 'src/BookProof.Findings/FindingsModule.cs',
                     'tests/BookProof.Findings.Tests/FindingsSuite.cs'):
            with self.subTest(path=path):
                changed = {**files, path: (files[path][0], 'a' * 40)}
                updated = plan(registry, changed)['modules']
                # #649: the proofing issues panel shows its rows in the findings table, so Proofing states a dependency
                # on Findings and is rebuilt with it. Core and every other consumer stay reusable, as #602 requires.
                self.assertEqual([owner, 'BookProof.Module.Proofing'],
                                 [m['id'] for m in updated if m['version'] != modules[m['id']]['version']])

    def test_reading_edition_uses_only_the_reader_graph(self):
        # #671 and #672. Check the packaged closure, including any dependency added below a reader component.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        manifest = ET.parse(ROOT / 'build/editions/Reading.targets')
        declared = {item.get('Include'): item for item in manifest.iter('BookProofModuleReference')}
        contract = next(test for test in registry['contracts'] if test['id'] == 'reading-edition')
        self.assertEqual(set(contract['dependencies']), set(declared))
        modules = {item['id']: item for item in registry['modules']}
        permitted = {'BookProof.Module.' + name for name in (
            'Core', 'Composition', 'UI', 'Ribbon.Contracts', 'Ribbon', 'DocumentNavigation',
            'EpubNavigation', 'DocumentSurfaces', 'Preferences', 'Shell', 'Reading', 'Workspaces.Reading')}
        self.assertEqual(permitted, set(declared))
        for name, item in declared.items():
            with self.subTest(module=name):
                self.assertEqual('$(MSBuildThisFileDirectory)../../' + modules[name]['project'], item.get('ProjectPath'))
                self.assertLessEqual(set(modules[name].get('dependencies', [])), permitted | {'BookProof.Module.Generators'})
        # The feature and the workspace must both be present and registered by direct constructor calls.
        full = ET.parse(ROOT / 'src/BookProof.App/Startup/StudioModules.targets')
        registrations = {item.get('Include'): item.get('StudioModule') for item in full.iter('BookProofModuleReference')}
        for name in ('Reading', 'Workspaces.Reading', 'Shell', 'DocumentSurfaces', 'Ribbon'):
            package = 'BookProof.Module.' + name
            self.assertTrue(registrations[package])
            self.assertEqual(registrations[package], declared[package].get('StudioModule'))

    def test_findings_registration_belongs_to_the_shared_studio_manifest(self):
        # #645: both hosts must get the same typed descriptor even in a build without optional feature imports.
        manifest = ET.parse(ROOT / 'src/BookProof.App/Startup/StudioModules.targets')
        package = 'BookProof.Module.Findings'
        self.assertEqual(['Vipl.BookProof.Findings.FindingsModule'],
                         [item.get('StudioModule') for item in manifest.iter('BookProofModuleReference')
                          if item.get('Include') == package])
        for host in ('BookProof.App', 'BookProof.SingleView'):
            with self.subTest(host=host):
                project = ET.parse(ROOT / 'src' / host / (host + '.csproj'))
                self.assertTrue(any(item.get('Project', '').endswith('Startup/StudioModules.targets')
                                    for item in project.iter('Import')))
                self.assertFalse(any(item.get('Include') == package for item in project.iter('BookProofModuleReference')))

    def test_findings_uses_the_current_composition_contract(self):
        # #645: an edit to the descriptor must rebuild its implementing package and leave Core and Print reusable.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        path = 'src/BookProof.Modules/ModuleDescriptor.cs'
        before = {m['id']: m['version'] for m in plan(registry, files)['modules']}
        changed = {**files, path: (files[path][0], 'b' * 40)}
        after = plan(registry, changed)['modules']
        # #647 extends bc41a137's exact consumer set with each independently built workspace.
        layouts = {owner for owner in registry['workspaces'].values() if owner}
        self.assertTrue({'BookProof.Module.Workspaces.Accessibility', 'BookProof.Module.Workspaces.Review'} <= layouts)
        # #648 adds the scoped plan participant to the exact consumers from 8d6e2187.
        # #647 contributes search providers and #648 adds per-view bookmarks through the same contract.
        # #659 and #649 with the owner direction of 2026-12-15 under #644 (a module owns its dialogs): References and
        # Zotero own their dialogs, whose latest-request work is the contract's, so both consume it as well.
        # #700: both hosts discover PrintSetup through the composition contract, including without the Print layout.
        self.assertEqual({'BookProof.Module.Composition', 'BookProof.Module.Ribbon', 'BookProof.Module.Findings', 'BookProof.Module.Automation',
                          'BookProof.Module.References', 'BookProof.Module.Zotero', 'BookProof.Module.Zotero.Desktop',
                          'BookProof.Module.Navigation', 'BookProof.Module.Reading', 'BookProof.Module.Formatting',
                          'BookProof.Module.Proofing', 'BookProof.Module.RichContent', 'BookProof.Module.Shell', 'BookProof.Module.Lexicon', 'BookProof.Module.SourceEditing', 'BookProof.Module.DocumentSurfaces', 'BookProof.Module.EditorSurfaces', 'BookProof.Module.PdfEvidence', 'BookProof.Module.PrintSetup', 'BookProof.Module.Publishing', 'BookProof.Module.EpubStructure', 'BookProof.Module.Synchronization', 'BookProof.Module.Review', *layouts},
                         {m['id'] for m in after if m['version'] != before[m['id']]})

    def test_navigation_providers_change_independently_of_shell_and_layouts(self):
        # #647 and #667 (0a615f82). Both Studio hosts use the same provider module. Neither owns the book scans.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        owner = 'BookProof.Module.Navigation'
        self.assertEqual([owner, 'BookProof.Module.DocumentNavigation'], registry['functional_owners']['Navigation and search providers'])
        manifest = ET.parse(ROOT / 'src/BookProof.App/Startup/StudioModules.targets')
        self.assertEqual(['Vipl.BookProof.Navigation.NavigationModule'],
                         [item.get('StudioModule') for item in manifest.iter('BookProofModuleReference')
                          if item.get('Include') == owner])
        before = {m['id']: m for m in plan(registry, files)['modules']}
        # #649: Navigation owns the Find panel and its text, so it consumes the accessor generator and the shared UI
        # package as well.
        self.assertEqual(['BookProof.Module.Composition', 'BookProof.Module.Core', 'BookProof.Module.DocumentNavigation', 'BookProof.Module.EpubNavigation', 'BookProof.Module.ReviewEngine', 'BookProof.Module.Ribbon.Contracts',
                          'BookProof.Module.Generators', 'BookProof.Module.UI'],
                         before[owner]['dependencies'])
        self.assertEqual(['tests/BookProof.Navigation.Tests/BookProof.Navigation.Tests.csproj'],
                         [test['project'] for test in before[owner]['tests']])
        for path in ('src/BookProof.Navigation/BookPlaces.cs', 'src/BookProof.Navigation/SearchInputCapture.cs',
                     'tests/BookProof.Navigation.Tests/NavigationSuite.cs'):
            with self.subTest(path=path):
                changed = {**files, path: (files[path][0], 'b' * 40)}
                after = plan(registry, changed)['modules']
                self.assertEqual([owner], [m['id'] for m in after if m['version'] != before[m['id']]['version']])

    def test_automation_session_is_independent_of_its_workspace_and_editor(self):
        # #648 and #667. Both hosts use the same participant. Plan lifecycle edits must not
        # rebuild the layout, Print or the document engine, even when the workspace is omitted.
        # #649 with the owner direction of 2026-12-15 under #644: Automation owns its dialogs and their text, so it
        # consumes the accessor generator and the shared UI package as well.
        # #649 with the same direction (a module owns its whole domain, and a specialized module ranks before a core one): the
        # rules, heuristics and plans that Automation runs left Core for the headless Preparation package, so the functional
        # area lists both packages and Automation consumes that domain. Preparation is neither a layout nor the editor.
        self.check_session_package('Automation', 'AutomationSession', 'Automation and preparation', owns_catalog=True, owns_dialogs=True,
                                   domain=('BookProof.Module.Preparation',), uses=('BookProof.Module.PrintModel', 'BookProof.Module.Typography', 'BookProof.Module.ReviewEngine', 'BookProof.Module.Preferences', 'BookProof.Module.Ribbon.Contracts'))

    def test_bookmark_session_is_independent_of_the_reading_layout(self):
        # #648 (58d71cb6) and #667. Both Studio hosts provide bookmarks even with the Reading layout removed.
        # #649: Reading owns its dialogs and their text, so it consumes the accessor
        # generator and the shared UI package as well.
        self.check_session_package('Reading', 'BookmarkSession', 'Reading and annotations', owns_catalog=True, owns_dialogs=True,
                                   uses=('BookProof.Module.EpubNavigation', 'BookProof.Module.DocumentSurfaces', 'BookProof.Module.Ribbon.Contracts', 'BookProof.Module.Preferences'))

    def test_typography_is_a_headless_domain_shared_by_text_consumers(self):
        # #677 and #667. Editing a text transformation rebuilds its actual consumers without rebuilding Core or UI.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        before = {m['id']: m for m in plan(registry, files)['modules']}
        owner = 'BookProof.Module.Typography'
        self.assertEqual(['BookProof.Module.Core'], before[owner]['dependencies'])
        self.assertEqual(['tests/BookProof.Typography.Tests/BookProof.Typography.Tests.csproj'],
                         [test['project'] for test in before[owner]['tests']])
        path = 'src/BookProof.Typography/SourceTextTransform.cs'
        changed = {**files, path: (files[path][0], 'c' * 40)}
        after = plan(registry, changed)['modules']
        self.assertEqual({owner, 'BookProof.Module.Preparation', 'BookProof.Module.Automation', 'BookProof.Module.Proofing',
                          'BookProof.Module.SourceEditing', 'BookProof.Module.Formatting', 'BookProof.Module.Print', 'BookProof.Module.Lexicon'},
                         {m['id'] for m in after if m['version'] != before[m['id']]['version']})

    def test_style_worker_is_independent_of_layout_and_editor(self):
        # #648 (c30f79b4) and #667. Draft cleanup belongs to Formatting even without the Styles workspace.
        # #649 and #677. Formatting owns its catalog, so it also consumes the accessor generator at build time.
        # #677 (owner direction of 2026-12-15, a module owns its whole domain): Formatting owns its dialogs, so it also
        # consumes the shared UI package. That package is neither a layout nor the editor, so the independence this
        # check protects is unchanged, and the exact dependency list still refuses any other package.
        # #649: the style dialogs preview with the presentation rules the document views own.
        self.check_session_package('Formatting', 'DraftStyleOptimizer', 'Formatting, typography and styles', owns_catalog=True, owns_dialogs=True,
                                   domain=('BookProof.Module.Typography',), uses=('BookProof.Module.DocumentSurfaces', 'BookProof.Module.EditorSurfaces', 'BookProof.Module.SourceEditing', 'BookProof.Module.EpubNavigation', 'BookProof.Module.Ribbon.Contracts'))

    def test_proofing_commands_and_filters_are_independent_of_the_review_layout(self):
        # #646 and #602 (827e427b). The findings registry and the toolbar remain reusable when filters change.
        # #649 with the owner direction of 2026-12-15 under #644: Proofing owns its dialogs and their text, so it
        # consumes the accessor generator and the shared UI package as well.
        # #649: the proofing issues panel moved here and shows its rows in the findings table, which Findings owns.
        self.check_session_package('Proofing', 'ProofingSession', 'Spelling and live proofing', owns_catalog=True, owns_dialogs=True,
                                   uses=('BookProof.Module.Findings', 'BookProof.Module.Typography', 'BookProof.Module.Preferences', 'BookProof.Module.Ribbon.Contracts'))

    def test_structural_edits_have_headless_owners(self):
        # #678 and #667. Design breaks and list commands share one list engine. Print shares notes with the editor.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        modules = {m['id']: m for m in plan(registry, files)['modules']}
        for name, sources, dependents in [
            # #654 and #678: paste and table import now share the headless clipboard sanitizer.
            # #671: the reader displays a selection without bringing in any block-edit implementation.
            # #679 and #659: preparation, notes and citations share the structural XHTML operations.
            # #650 and #678. A linked ID edit or wrapper change must leave the document kernel reusable.
            ('BlockEditing', ('SourceLists', 'ElementAttributes', 'ElementEdits', 'SourceTags'), {'Automation', 'Formatting', 'Notes', 'Preparation', 'Print',
                                             'References', 'RichContent', 'SourceEditing', 'Zotero', 'Zotero.Desktop'}),
            ('Notes', ('SourceIndex',), {'Print', 'RichContent'}),
        ]:
            with self.subTest(name=name):
                owner = f'BookProof.Module.{name}'
                dependencies = ['BookProof.Module.Core']
                if name == 'Notes':
                    dependencies.append('BookProof.Module.BlockEditing')
                self.assertEqual(dependencies, modules[owner]['dependencies'])
                self.assertEqual([f'tests/BookProof.{name}.Tests/BookProof.{name}.Tests.csproj'],
                                 [test['project'] for test in modules[owner]['tests']])
                for source in sources:
                    path = f'src/BookProof.{name}/{source}.cs'
                    changed = {**files, path: (files[path][0], 'd' * 40)}
                    after = plan(registry, changed)['modules']
                    self.assertEqual({f'BookProof.Module.{module}' for module in dependents | {name}},
                                     {m['id'] for m in after if m['version'] != modules[m['id']]['version']})

    def test_table_commands_are_independent_of_the_edit_layout(self):
        # #646 and #471 (3b1c0de4). Table actions leave the editor layout and the shared router reusable.
        # #649: RichContent owns its dialogs and their text, so it consumes the accessor
        # generator and the shared UI package as well.
        self.check_session_package('RichContent', 'RichContentSession', 'Rich content', owns_catalog=True, owns_dialogs=True,
                                   domain=('BookProof.Module.Notes', 'BookProof.Module.BlockEditing'), uses=('BookProof.Module.DocumentNavigation', 'BookProof.Module.EpubNavigation'))

    def test_preferences_have_no_window_dependency(self):
        # #651, #667 and #671. A store change affects its consumers, independently of the docking implementation.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        owner = 'BookProof.Module.Preferences'
        modules = {m['id']: m for m in plan(registry, files)['modules']}
        self.assertEqual(['BookProof.Module.Core'], modules[owner]['dependencies'])
        self.assertEqual(['tests/BookProof.Preferences.Tests/BookProof.Preferences.Tests.csproj'],
                         [test['project'] for test in modules[owner]['tests']])
        path = 'src/BookProof.Preferences/PreferenceStore.cs'
        changed = {**files, path: (files[path][0], 'b' * 40)}
        after = plan(registry, changed)['modules']
        # #659, #680 and #682. Each domain registers its own file in the active profile.
        self.assertEqual({owner, 'BookProof.Module.Lexicon', 'BookProof.Module.Shell',
                          'BookProof.Module.Proofing', 'BookProof.Module.Automation',
                          'BookProof.Module.PrintSetup', 'BookProof.Module.Reading',
                          'BookProof.Module.References', 'BookProof.Module.Zotero', 'BookProof.Module.Zotero.Desktop'},
                         {m['id'] for m in after if m['version'] != modules[m['id']]['version']})

    def test_workspace_picker_does_not_rebuild_any_individual_workspace(self):
        # #646, #647 and #667. The shell chooses from the installed layouts and consumes none of their packages.
        # #651: the shell hosts its own panels and status fields, still without concrete feature dependencies.
        # #651 and #671. Only Lexicon needs shell routing. Storage has its own headless owner.
        self.check_session_package('Shell', 'Sessions/ShellSession', 'Shell', owns_catalog=True, owns_dialogs=True,
                                   domain=('BookProof.Module.Preferences',), uses=('BookProof.Module.Ribbon.Contracts',), dependents=('BookProof.Module.Lexicon',))

    def test_source_navigation_does_not_rebuild_the_edit_layout(self):
        # #646 and #667. Source commands are shared by every workspace that opens a Code editor.
        # #644 with the owner direction of 2026-12-15 (a module owns its localization): the package owns the captions of
        # source completion and folding, so it builds its catalog accessors with the generator package.
        # #649: SourceEditing owns its dialogs as well, so it consumes the shared UI package.
        # #677. Typography previews apply through the same guarded editor as the other content commands.
        self.check_session_package('SourceEditing', 'SourceEditingSession', 'Edit workspace and source editor', owns_catalog=True, owns_dialogs=True,
                                   uses=('BookProof.Module.DocumentNavigation', 'BookProof.Module.Typography', 'BookProof.Module.BlockEditing', 'BookProof.Module.Ribbon.Contracts'), dependents=('BookProof.Module.Formatting',))

    def test_linked_editor_changes_do_not_rebuild_the_reader(self):
        # #654 and #671. A split view needs AvaloniaEdit. Neither the EPUB renderer nor Reading ships that adapter.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        modules = {item['id']: item for item in plan(registry, files)['modules']}
        owner = 'BookProof.Module.EditorSurfaces'
        reader = next(item for item in registry['contracts'] if item['id'] == 'reading-edition')
        self.assertNotIn(owner, reader['dependencies'])
        editor = "PackageReference[@Include='Avalonia.AvaloniaEdit']"
        self.assertIsNotNone(ET.parse(ROOT / modules[owner]['project']).find('.//' + editor))
        for module in reader['dependencies']:
            self.assertIsNone(ET.parse(ROOT / modules[module]['project']).find('.//' + editor), module)
        path = 'src/BookProof.EditorSurfaces/Views/Linking/LinkedEditors.cs'
        changed = {**files, path: (files[path][0], 'd' * 40)}
        self.assertEqual({owner, 'BookProof.Module.Formatting'},
                         {item['id'] for item in plan(registry, changed)['modules'] if item['version'] != modules[item['id']]['version']})

    def test_document_tabs_do_not_rebuild_editors_or_layouts(self):
        # #646 and #667. A tab change needs neither the Edit layout nor the source editor.
        # #649: DocumentSurfaces owns the document views and their text, so it consumes the accessor
        # generator and the shared UI package as well.
        # #655 and #671. Only the interactive adapter needs Code. The source-command package and layouts stay reusable.
        self.check_session_package('DocumentSurfaces', 'DocumentSurfacesSession', 'Book document surfaces', owns_catalog=True, owns_dialogs=True,
                                   uses=('BookProof.Module.DocumentNavigation',), dependents=('BookProof.Module.EditorSurfaces', 'BookProof.Module.Formatting', 'BookProof.Module.Reading'))

    def test_publishing_has_no_dependency_on_a_layout_or_output_engine(self):
        # #683, #600 and #667. The dashboard and the workspace layout change independently.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        owner = 'BookProof.Module.Publishing'
        self.assertEqual([owner], registry['functional_owners']['Publishing'])
        manifest = ET.parse(ROOT / 'src/BookProof.App/Startup/StudioModules.targets')
        # #662 and #683. Full includes the readiness package by default. Omitting it must omit its layout as well.
        enabled = "'$(BookProofIncludePublishing)' != 'false'"
        self.assertEqual([enabled + " And '$(BookProofIncludePublishingWorkspace)' != 'false'"],
                         [item.get('Condition') for item in manifest.iter('BookProofModuleReference')
                          if item.get('Include') == 'BookProof.Module.Workspaces.Publishing'])
        self.assertEqual([('Vipl.BookProof.Publishing.PublishingModule', enabled)],
                         [(item.get('StudioModule'), item.get('Condition')) for item in manifest.iter('BookProofModuleReference')
                          if item.get('Include') == owner])
        files = tracked(ROOT)
        before = {m['id']: m for m in plan(registry, files)['modules']}
        self.assertEqual(['BookProof.Module.Composition', 'BookProof.Module.Core', 'BookProof.Module.EpubNavigation', 'BookProof.Module.Ribbon.Contracts',
                          'BookProof.Module.Generators', 'BookProof.Module.UI'], before[owner]['dependencies'])
        self.assertEqual(['tests/BookProof.Publishing.Tests/BookProof.Publishing.Tests.csproj'],
                         [test['project'] for test in before[owner]['tests']])
        for path in ('src/BookProof.Publishing/PublicationReadiness.cs', 'src/BookProof.Publishing/PublicationPanel.cs',
                     'src/BookProof.Publishing/Themes/PublishingLayout.axaml', 'tests/BookProof.Publishing.Tests/PublishingSuite.cs'):
            with self.subTest(path=path):
                changed = {**files, path: (files[path][0], 'b' * 40)}
                after = plan(registry, changed)['modules']
                self.assertEqual([owner], [m['id'] for m in after if m['version'] != before[m['id']]['version']])

    def test_print_setup_is_independent_of_the_print_workspace_and_engine(self):
        # #700 and #658. Both editions need the inspector, including a single-view host without the Print layout.
        # A change to its controls must leave the layout, headless model and desktop engine reusable (#667).
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        owner = 'BookProof.Module.PrintSetup'
        self.assertEqual(['BookProof.Module.Print', 'BookProof.Module.PrintModel', owner], registry['functional_owners']['Print'])
        manifest = ET.parse(ROOT / 'src/BookProof.App/Startup/StudioModules.targets')
        self.assertEqual([('Vipl.BookProof.PrintSetup.PrintSetupModule', None)],
                         [(item.get('StudioModule'), item.get('Condition')) for item in manifest.iter('BookProofModuleReference')
                          if item.get('Include') == owner])
        files = tracked(ROOT)
        before = {m['id']: m for m in plan(registry, files)['modules']}
        self.assertEqual(['BookProof.Module.Composition', 'BookProof.Module.Core', 'BookProof.Module.PrintModel',
                          'BookProof.Module.PdfEvidence', 'BookProof.Module.Preferences', 'BookProof.Module.Generators', 'BookProof.Module.UI'],
                         before[owner]['dependencies'])
        self.assertEqual(['tests/BookProof.PrintSetup.Tests/BookProof.PrintSetup.Tests.csproj'],
                         [test['project'] for test in before[owner]['tests']])
        for path in ('src/BookProof.PrintSetup/Settings/PrintProfileStore.cs', 'src/BookProof.PrintSetup/Settings/PaperFavorites.cs',
                     'src/BookProof.PrintSetup/Settings/PrintSettingsPanel.cs', 'src/BookProof.PrintSetup/Preview/PrintPreviewPanel.cs',
                     'src/BookProof.PrintSetup/Themes/PrintSetupLayout.axaml', 'tests/BookProof.PrintSetup.Tests/Program.cs'):
            with self.subTest(path=path):
                changed = {**files, path: (files[path][0], 'a' * 40)}
                after = plan(registry, changed)['modules']
                self.assertEqual([owner], [m['id'] for m in after if m['version'] != before[m['id']]['version']])

    def test_scan_commands_do_not_rebuild_compare_or_synchronization(self):
        # #646 and #667. Navigation and scan evidence have no dependency on the Compare ribbon or native rasterizer.
        # #649: PdfEvidence owns the PDF display and its text, so it consumes the accessor
        # generator and the shared UI package as well.
        # #700: the print preview reuses the bounded PDF image cache. The Compare workspace remains independent.
        # #684: align the PDF with printed XHTML landmarks from the shared outline reader.
        self.check_session_package('PdfEvidence', 'PdfEvidenceSession', 'PDF evidence', owns_catalog=True, owns_dialogs=True,
                                   uses=('BookProof.Module.DocumentNavigation',), dependents=('BookProof.Module.PrintSetup',))

    def test_epub_files_do_not_rebuild_the_structure_workspace(self):
        # #646 and #667. Changing the spine command policy leaves both Edit and Structure layouts unchanged.
        # #649: EpubStructure owns its dialogs and their text, so it consumes the accessor
        # generator and the shared UI package as well.
        self.check_session_package('EpubStructure', 'EpubStructureSession', 'EPUB structure', owns_catalog=True, owns_dialogs=True,
                                   domain=('BookProof.Module.EpubNavigation',))

    def test_synchronization_does_not_rebuild_the_compare_workspace(self):
        # #646 and #667. Cross-source alignment is independent of the Compare layout and PDF rendering.
        self.check_session_package('Synchronization', 'SynchronizationSession', 'Compare / OCR proofing',
                                   uses=('BookProof.Module.DocumentNavigation',), dependents=('BookProof.Module.Review',))

    def test_review_decisions_do_not_rebuild_synchronization_or_the_compare_workspace(self):
        # #646 and #667. Approving decisions has no effect on the Compare layout or cross-source alignment.
        # #649: Review owns its dialogs and their text, so it consumes the accessor
        # generator and the shared UI package as well.
        self.check_session_package('Review', 'ReviewSession', 'Compare / OCR proofing', owns_catalog=True, owns_dialogs=True,
                                   domain=('BookProof.Module.ReviewEngine', 'BookProof.Module.Synchronization'))

    def check_session_package(self, module, participant, function, owns_catalog=False, owns_dialogs=False, domain=(), uses=(), dependents=()):
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        owner = f'BookProof.Module.{module}'
        # #646 and #667. Exercise the entire Compare boundary on both isolation tests.
        expected = ['BookProof.Module.Synchronization', 'BookProof.Module.Review', 'BookProof.Module.ReviewEngine'] if function == 'Compare / OCR proofing' else [owner, *domain]
        if function == 'Book document surfaces':
            expected.append('BookProof.Module.EditorSurfaces')
        self.assertIn(owner, expected)
        self.assertEqual(expected, registry['functional_owners'][function])
        manifest = ET.parse(ROOT / 'src/BookProof.App/Startup/StudioModules.targets')
        self.assertEqual([(f'Vipl.BookProof.{module}.{module}Module', None)],
                         [(item.get('StudioModule'), item.get('Condition')) for item in manifest.iter('BookProofModuleReference')
                          if item.get('Include') == owner])
        before = {m['id']: m for m in plan(registry, files)['modules']}
        generators = ['BookProof.Module.Generators'] if owns_catalog else []
        shared_ui = ['BookProof.Module.UI'] if owns_dialogs else []
        # #649: `uses` names a lower package a module builds on without sharing its functional area.
        self.assertEqual(['BookProof.Module.Composition', 'BookProof.Module.Core', *domain, *uses, *generators, *shared_ui], before[owner]['dependencies'])
        self.assertEqual([f'tests/BookProof.{module}.Tests/BookProof.{module}.Tests.csproj'],
                         [test['project'] for test in before[owner]['tests']])
        for path in (f'src/BookProof.{module}/{participant}.cs', f'src/BookProof.{module}/{module}Module.cs',
                     f'tests/BookProof.{module}.Tests/{module}Suite.cs'):
            with self.subTest(path=path):
                changed = {**files, path: (files[path][0], 'a' * 40)}
                after = plan(registry, changed)['modules']
                # #649: `dependents` names the packages that state a dependency on this one; nothing else may follow.
                self.assertEqual([owner, *dependents], [m['id'] for m in after if m['version'] != before[m['id']]['version']])

    def test_ribbon_layout_edits_do_not_rebuild_workspaces_or_feature_packages(self):
        # #647: contextual and compact layout decisions are shared by both hosts. No workspace owns the renderer.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        before = {m['id']: m for m in plan(registry, files)['modules']}
        owner = 'BookProof.Module.Ribbon'
        # #647 extends e00c5fb0 with the portable descriptions. The layout still has no workspace consumers.
        # #649: validation places preflight by command ID. A reader can render the ribbon without PrintModel.
        # #645 and #647. The renderer registers itself in both editions through the common composition contract.
        self.assertEqual(['BookProof.Module.Composition', 'BookProof.Module.Core', 'BookProof.Module.Ribbon.Contracts', 'BookProof.Module.UI'],
                         before[owner]['dependencies'])
        for path in ('src/BookProof.Ribbon/RibbonLayout.cs', 'src/BookProof.Ribbon/RibbonContext.cs',
                     'src/BookProof.Ribbon/Rendering/RibbonStrip.cs', 'tests/BookProof.Ribbon.Tests/Program.cs'):
            with self.subTest(path=path):
                changed = {**files, path: (files[path][0], 'b' * 40)}
                after = plan(registry, changed)['modules']
                self.assertEqual([owner], [m['id'] for m in after if m['version'] != before[m['id']]['version']])

    def test_workspace_edits_rebuild_only_the_owning_layout(self):
        # #647 and #643: extend fe54f9f4's Accessibility isolation check to every layout.
        # Each production and test edit must leave the shared handlers and other workspaces reusable.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)
        before = {m['id']: m for m in plan(registry, files)['modules']}
        for name, owner in registry['workspaces'].items():
            if not owner:
                continue
            # #647 extends fe54f9f4's exact dependency check to a workspace with a portable page.
            dependencies = ['BookProof.Module.Composition', 'BookProof.Module.Core']
            paths = [f'src/BookProof.Workspaces.{name}/{name}WorkspaceModule.cs',
                     f'tests/BookProof.Workspaces.{name}.Tests/Program.cs']
            if name == 'Print':
                # #649: the Print layout reads the print ribbon tables, which left Core for the headless PrintModel package.
                dependencies.append('BookProof.Module.PrintModel')
            if name in RIBBON_WORKSPACES:
                dependencies.append('BookProof.Module.Ribbon.Contracts')
                paths.append(f'src/BookProof.Workspaces.{name}/{name}Ribbon.cs')
            self.assertEqual(dependencies, before[owner]['dependencies'])
            for path in paths:
                with self.subTest(path=path):
                    changed = {**files, path: (files[path][0], 'c' * 40)}
                    after = plan(registry, changed)['modules']
                    self.assertEqual([owner], [m['id'] for m in after if m['version'] != before[m['id']]['version']])

    def test_desktop_credential_stores_follow_the_optional_zotero_provider(self):
        # #659 and #385. Only the desktop provider can ship the native adapters.
        package = 'BookProof.Module.Zotero.Desktop'
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        self.assertEqual(['BookProof.Module.Zotero', package], registry['functional_owners']['Zotero provider'])
        desktop = ET.parse(ROOT / 'src/BookProof.App/BookProof.App.csproj')
        store = desktop.find(f".//BookProofModuleReference[@Include='{package}']")
        provider = ET.parse(ROOT / 'src/BookProof.App/References/ZoteroFeature.targets').find('ItemGroup')
        self.assertEqual(provider.get('Condition'), store.get('Condition'))
        for path in ('src/BookProof.SingleView/BookProof.SingleView.csproj',
                     'src/BookProof.App/Startup/StudioModules.targets', 'build/editions/Reading.targets'):
            self.assertNotIn(package, (ROOT / path).read_text())

    def test_reference_edits_rebuild_only_the_owner_and_its_consumers(self):
        # MOD-16 (#659): an import or reader change invalidates the optional provider,
        # while a Zotero-only change keeps offline imports, Core and Print reusable.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        files = tracked(ROOT)

        def versions(source):
            return {m['id']: m['version'] for m in plan(registry, source)['modules']}

        before = versions(files)
        provider = {'BookProof.Module.Zotero', 'BookProof.Module.Zotero.Desktop'}
        references = provider | {'BookProof.Module.References'}
        cases = {
            # #667. Shared satellite coverage belongs to the test hosts of the packages that own a catalog.
            # #649 and #677 add Formatting to the three, and the shared UI package with its own catalog (ControlsText);
            # no other package is rebuilt.
            # #649 with the owner direction of 2026-12-15 under #644: Automation and Proofing own their dialogs, so
            # they consume the shared UI package, whose version covers these fixtures; the list stays exact.
            'tests/BookProof.Catalog.TestFixtures/SerbianCatalogChecks.cs':
                references | {'BookProof.Module.Lexicon', 'BookProof.Module.Formatting', 'BookProof.Module.UI',
                              'BookProof.Module.Automation', 'BookProof.Module.Proofing',
                              # #649: these four own their dialogs too and consume the shared UI package.
                              'BookProof.Module.EpubStructure', 'BookProof.Module.RichContent',
                              'BookProof.Module.Reading', 'BookProof.Module.SourceEditing',
                              # #649: the document views and the PDF display consume the shared UI package as well.
                              'BookProof.Module.DocumentSurfaces', 'BookProof.Module.EditorSurfaces', 'BookProof.Module.PdfEvidence',
                              # #700: the hosted print controls have their own catalog and satellite checks.
                              'BookProof.Module.PrintSetup',
                              # #683: Publishing consumes the common UI controls.
                              'BookProof.Module.Publishing',
                              # #647: the ribbon renders the shared UI controls.
                              'BookProof.Module.Ribbon',
                              # #651: the shell's permanent controls consume the UI package too.
                              'BookProof.Module.Shell',
                              # #649: the review, findings and find panels consume the shared UI package as well.
                              'BookProof.Module.Review', 'BookProof.Module.Findings', 'BookProof.Module.Navigation'},
            'src/BookProof.Zotero/Web/ZoteroWebProvider.cs': provider,
            'src/BookProof.Zotero/ZoteroPreferenceJson.cs': provider,
            # #659 and #603. The credential contract and its isolation tests travel with the optional provider.
            'src/BookProof.Zotero/CredentialStore.cs': provider,
            'src/BookProof.Zotero.Desktop/SecretServiceCredentialStore.cs': {'BookProof.Module.Zotero.Desktop'},
            'tests/BookProof.Zotero.Desktop.Tests/DesktopStoreSuite.cs': {'BookProof.Module.Zotero.Desktop'},
            'tests/BookProof.Zotero.Tests/ZoteroSuite.CredentialStore.cs': provider,
            'tests/BookProof.Zotero.Tests/ZoteroSuite.Preferences.cs': provider,
            'tests/BookProof.Zotero.Tests/ZoteroSuite.Local.cs': provider,
            'src/BookProof.Zotero/ReferenceProviders.cs': provider,
            'tests/BookProof.Zotero.Tests/ZoteroSuite.Connections.cs': provider,
            'src/BookProof.References/Import/BibTeXImport.cs': references,
            'src/BookProof.References/Import/ReferencePreferenceFile.cs': references,
            'tests/BookProof.References.Tests/ReferenceSuite.LocalFile.cs': references,
            'src/BookProof.References/Providers/ReferenceLibraryReader.cs': references,
            'tests/BookProof.References.Tests/ReferenceSuite.cs': references,
            'src/BookProof.References/ReferenceUsage.cs': references,
            'tests/BookProof.References.Tests/ReferenceSuite.Usage.cs': references,
            'src/BookProof.References/Citations/CitationEditing.cs': references,
            'src/BookProof.References/Citations/CitationUnlinking.cs': references,
            'tests/BookProof.References.Tests/ReferenceSuite.CitationEditing.cs': references,
            'tests/BookProof.References.Tests/ReferenceSuite.CitationStyles.cs': references,
            'src/BookProof.References/Citations/Styles/CitationStylePreview.cs': references,
        }
        for path, expected in cases.items():
            with self.subTest(path=path):
                mode, _ = files[path]
                after = versions({**files, path: (mode, 'a' * 40)})
                self.assertEqual(expected, {m for m in before if before[m] != after[m]})

    def test_qodana_checks_package_api_usage_only_with_downstream_callers(self):
        # #670, builds 939, 940 and 961: keep global usage rules out of the isolated
        # producer scope only. The periodic full-source configuration retains them.
        module_id = 'BookProof.Module.Core'
        source = config(ROOT, WORK + '/Inspect.source.slnx', module_id, 'source')
        tests = config(ROOT, WORK + '/Inspect.tests.slnx', module_id, 'tests')
        integrated = config(ROOT, WORK + '/BookProof.Integrated.slnx', 'integration', 'all')
        full = (ROOT / 'qodana.yaml').read_text()
        for rule in DOWNSTREAM_USAGE_RULES:
            with self.subTest(rule=rule):
                exclusion = '  - name: ' + rule
                self.assertIn(exclusion + '\n    paths:\n      - "src/BookProof.Core"', source)
                for other in tests, integrated, full:
                    self.assertNotIn(exclusion, other)
        self.assertNotIn('  - name: LocalizableElement', source)

    def test_core_checks_only_consume_the_core_package(self):
        # #663 and #667: unit checks must resolve Core from the composition;
        # print engine scenarios use the separate Print package host.
        path = ROOT / 'tests/BookProof.Core.Tests/BookProof.Core.Tests.csproj'
        project = ET.parse(path).getroot()
        self.assertEqual(['BookProof.Module.Core'],
                         [item.get('Include') for item in project.iter('BookProofModuleReference')])
        self.assertEqual(['../BookProof.TestFixtures/BookProof.TestFixtures.csproj'],
                         [item.get('Include') for item in project.iter('ProjectReference')])
        print_project = ET.parse(ROOT / 'tests/BookProof.Print.Tests/BookProof.Print.Tests.csproj')
        self.assertEqual({'BookProof.Module.Core', 'BookProof.Module.Print'},
                         {item.get('Include') for item in print_project.iter('BookProofModuleReference')})
        integrated = ET.parse(ROOT / 'tests/BookProof.Tests/BookProof.Tests.csproj')
        self.assertEqual(['BookProof.Module.Core'],
                         [item.get('Include') for item in integrated.iter('BookProofModuleReference')])

    @unittest.skipUnless(shutil.which('dotnet'), 'MSBuild requires the repository SDK')
    def test_module_package_metadata_does_not_leak_to_project_references(self):
        # #663: the Print module compiles the pinned PeachPDF fork. Its package
        # metadata must apply to Print alone when NuGet evaluates both projects.
        pilot = module('A')
        composition = plan({'schema': 1, 'modules': [pilot]}, inputs([pilot]))
        with tempfile.TemporaryDirectory(prefix='module metadata ') as tmp:
            root = Path(tmp)
            for name in ('Directory.Build.props', 'Directory.Build.targets', 'global.json'):
                shutil.copy2(ROOT / name, root / name)
            (root / 'BookProof.slnx').write_text('<Solution/>')
            write_references(root, composition)
            for project, expected in ((pilot['project'], pilot['id']), ('external/Fork/Fork.csproj', 'Fork')):
                path = root / project
                path.parent.mkdir(parents=True)
                path.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                                '<TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>')
                result = subprocess.check_output(['dotnet', 'msbuild', str(path), '-getProperty:PackageId',
                                                  '-p:BookProofBuildingModule=' + pilot['id']], cwd=root, text=True)
                self.assertEqual(expected, result.strip())

    @unittest.skipUnless(shutil.which('dotnet'), 'NuGet pack requires the repository SDK')
    def test_module_package_carries_reproducible_readme_license_and_notices(self):
        # #663: the root package metadata links the readme and preserves the exact license and notices.
        pilot = module('A')
        registry = {'schema': 1, 'modules': [pilot]}
        files = inputs([pilot])
        composition = plan(registry, files)
        with self.subTest('notice changes alter the package fingerprint'):
            changed = plan(registry, {**files, 'THIRD-PARTY-NOTICES.md': ('100644', 'b')})
            self.assertNotEqual(composition['modules'][0]['fingerprint'], changed['modules'][0]['fingerprint'])
        with tempfile.TemporaryDirectory(prefix='module documents ') as tmp:
            root = Path(tmp)
            for name in ('Directory.Build.props', 'Directory.Build.targets', 'global.json', *PACKAGE_DOCUMENTS):
                target = root / name
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(ROOT / name, target)
            (root / 'BookProof.slnx').write_text('<Solution/>')
            write_references(root, composition)
            project = root / pilot['project']
            project.parent.mkdir(parents=True)
            project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                               '<TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>')
            output = root / 'packages'
            result = subprocess.run(['dotnet', 'pack', str(project), '-o', str(output),
                                     '-p:BookProofBuildingModule=' + pilot['id'],
                                     '-p:IsTrimmable=false', '-p:EnableTrimAnalyzer=false',
                                     '-p:EnableSingleFileAnalyzer=false', '-p:EnableAotAnalyzer=false'],
                                    cwd=root, capture_output=True, text=True, check=False)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            with zipfile.ZipFile(output / package_name(composition['modules'][0])) as package:
                for document in PACKAGE_DOCUMENTS:
                    self.assertEqual((root / document).read_bytes(), package.read(Path(document).name))
                metadata = ET.fromstring(package.read(pilot['id'] + '.nuspec')).find('{*}metadata')
                self.assertEqual('README.md', metadata.findtext('{*}readme'))
                self.assertEqual('AGPL-3.0-only', metadata.findtext('{*}license'))

    @unittest.skipUnless(shutil.which('dotnet'), 'MSBuild requires the repository SDK')
    def test_binary_mode_msbuild_rejects_direct_references_to_registered_modules(self):
        # #664 and #667: in binary mode direct references must fail through the
        # generated guard, including when the checkout path has spaces.
        pilot = module('A')
        composition = plan({'schema': 1, 'modules': [pilot]}, inputs([pilot]))
        with tempfile.TemporaryDirectory(prefix='module guard ') as tmp:
            root = Path(tmp)
            for name in ('Directory.Build.props', 'Directory.Build.targets', 'global.json'):
                shutil.copy2(ROOT / name, root / name)
            (root / 'BookProof.slnx').write_text('<Solution/>')
            write_references(root, composition)
            consumer = root / 'Consumer.csproj'
            for reference, message in (
                ('<ProjectReference Include="src/A/A.csproj" />', 'instead of ProjectReference'),
                ('<PackageReference Include="BookProof.Module.A" Version="1.0.0" />', 'Use the locked BookProofModuleReference'),
            ):
                with self.subTest(reference=reference):
                    consumer.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0'
                                        '</TargetFramework></PropertyGroup><ItemGroup>' + reference + '</ItemGroup></Project>')
                    result = subprocess.run(['dotnet', 'msbuild', str(consumer), '-t:BookProofValidateModuleReferences'],
                                            cwd=root, capture_output=True, text=True, check=False)
                    self.assertNotEqual(0, result.returncode)
                    self.assertIn(message, result.stdout)

    def test_cache_miss_never_counts_as_verified(self):
        m = plan({'schema': 1, 'modules': [module('A')]}, inputs([module('A')]))['modules'][0]
        with tempfile.TemporaryDirectory() as tmp:
            self.assertIsNone(verified_receipt(Path(tmp) / 'missing.nupkg', Path(tmp) / 'missing.json', m, {}))

    def test_receipt_requires_the_exact_package_documents_and_license(self):
        # #663 extends eb410589. A valid digest cannot compensate for missing or changed
        # notices, colliding archive entries, or a nuspec that points to a different license.
        entry = module('Example')
        planned = plan({'schema': 1, 'modules': [entry]}, inputs([entry]))['modules'][0]
        documents = package_documents()
        with tempfile.TemporaryDirectory() as tmp:
            package = Path(tmp) / package_name(planned)
            receipt = package.with_suffix('.nupkg.json')

            def accepts(files, metadata=NOTICE_METADATA):
                with zipfile.ZipFile(package, 'w') as archive:
                    write_package(archive, planned['id'], planned['version'], package_repository(FIRST_COMMIT),
                                  documents=files, notices=metadata)
                receipt.write_text(json.dumps({'fingerprint': planned['fingerprint'], 'sha256': file_sha(package),
                                               'source_commit': FIRST_COMMIT, 'tested_dependencies': {}}))
                return verified_receipt(package, receipt, planned, {}) is not None

            self.assertTrue(accepts(documents))
            for name in documents:
                with self.subTest(document=name):
                    self.assertFalse(accepts({key: data for key, data in documents.items() if key != name}))
                    self.assertFalse(accepts({**documents, name: b'out of date'}))
                    self.assertFalse(accepts({**documents, name.lower(): b'conflicting copy'}))
            for invalid in ('', NOTICE_METADATA.replace('README.md', 'other.md'),
                            NOTICE_METADATA.replace('AGPL-3.0-only', 'MIT'),
                            NOTICE_METADATA.replace('expression', 'file'), NOTICE_METADATA * 2):
                with self.subTest(metadata=invalid):
                    self.assertFalse(accepts(documents, invalid))

    def test_receipt_requires_the_declared_analyzer_asset(self):
        # #663: a matching package ID and receipt cannot substitute for the installable analyzer.
        candidate = module('Generators')
        expected = 'analyzers/dotnet/cs/Generators.dll'
        candidate['assets'] = [expected]
        planned = plan({'schema': 1, 'modules': [candidate]}, inputs([candidate]))['modules'][0]
        with tempfile.TemporaryDirectory() as tmp:
            package, receipt = Path(tmp) / 'package.nupkg', Path(tmp) / 'package.json'
            for path, data, accepted in (
                    (None, b'', False),
                    ('lib/netstandard2.0/Generators.dll', b'assembly', False),
                    (expected, b'', False),
                    (expected, b'assembly', True)):
                with self.subTest(path=path, size=len(data)):
                    with zipfile.ZipFile(package, 'w') as archive:
                        write_package(archive, planned['id'], planned['version'], package_repository(FIRST_COMMIT),
                                      name='Generators')
                        if path:
                            archive.writestr(path, data)
                    receipt.write_text(json.dumps({'fingerprint': planned['fingerprint'], 'sha256': file_sha(package),
                                                   'source_commit': FIRST_COMMIT, 'tested_dependencies': {}}))
                    self.assertEqual(accepted, verified_receipt(package, receipt, planned, {}) is not None)

    def test_receipt_must_match_package_repository_provenance(self):
        # #663: a receipt must describe the source recorded inside the package, even if both agree on its bytes.
        candidate = module('A')
        planned = plan({'schema': 1, 'modules': [candidate]}, inputs([candidate]))['modules'][0]
        with tempfile.TemporaryDirectory() as tmp:
            package, receipt = Path(tmp) / 'A.nupkg', Path(tmp) / 'A.json'
            for repository, accepted in (('', False), (package_repository(SECOND_COMMIT), False),
                                         (package_repository(FIRST_COMMIT, 'https://example.com/BookProof'), False),
                                         (package_repository(FIRST_COMMIT), True)):
                with self.subTest(repository=repository):
                    with zipfile.ZipFile(package, 'w') as archive:
                        write_package(archive, planned['id'], planned['version'], repository, name='A')
                    evidence = {'fingerprint': planned['fingerprint'], 'sha256': file_sha(package),
                                'source_commit': FIRST_COMMIT, 'tested_dependencies': {}}
                    receipt.write_text(json.dumps(evidence))
                    self.assertEqual(evidence if accepted else None, verified_receipt(package, receipt, planned, {}))

    def test_receipt_and_package_identity_do_not_override_dependency_lock(self):
        # #663: verified content must restore the exact same declared packages.
        # A runtime dependency on an undeclared module or a range invalidates
        # the cache even when its receipt and the package identity match.
        modules = [module('B', ['A']), module('A')]
        composition = plan({'schema': 1, 'modules': modules}, inputs(modules))
        consumer = next(m for m in composition['modules'] if m['id'] == 'BookProof.Module.B')
        version = consumer['resolved_dependencies']['BookProof.Module.A']
        tested_dependencies = {'BookProof.Module.A': 'a' * 64}
        with tempfile.TemporaryDirectory() as tmp:
            package, receipt = Path(tmp) / 'package.nupkg', Path(tmp) / 'package.json'
            for name, requirement, accepted in (
                    ('bookproof.module.a', f'[{version}]', True),
                    ('BookProof.Module.A', version, False),
                    ('BookProof.Module.A', '[1.0.0]', False),
                    ('BookProof.Module.Other', f'[{version}]', False),
                    ('External.Package', '[1.0.0,2.0.0)', True)):
                with self.subTest(dependency=name, requirement=requirement):
                    with zipfile.ZipFile(package, 'w') as archive:
                        dependencies = ('<dependencies><group targetFramework="net11.0">'
                                        f'<dependency id="{name}" version="{requirement}"/>'
                                        '</group></dependencies>')
                        write_package(archive, consumer['id'], consumer['version'], package_repository(FIRST_COMMIT),
                                      name='B', dependencies=dependencies)
                    evidence = {'fingerprint': consumer['fingerprint'], 'sha256': file_sha(package),
                                'tested_dependencies': tested_dependencies}
                    receipt.write_text(json.dumps(evidence))
                    self.assertIsNone(verified_receipt(package, receipt, consumer, tested_dependencies), 'A receipt without provenance was accepted')
                    evidence['source_commit'] = FIRST_COMMIT
                    receipt.write_text(json.dumps(evidence))
                    self.assertEqual(evidence if accepted else None, verified_receipt(package, receipt, consumer, tested_dependencies))

    def test_reuses_verified_binary_and_updates_dependency_versions(self):
        modules = [module('B', ['A']), module('C'), module('A')]
        # #667: the single-worker path fetches only the inputs of the module it builds.
        modules[1]['inputs'] = ['external/PrintEngine/src']
        files = inputs(modules)
        files['external/PrintEngine'] = ('160000', 'print')
        files['external/Unrelated'] = ('160000', 'unrelated')
        registry = {'schema': 1, 'modules': modules}
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / 'BookProof.slnx').write_text('<Solution><Project Path="src/App/App.csproj"/></Solution>')
            builds = []
            submodule_fetches = []

            def fake_invoke(root, *args):
                if args[:3] == ('git', 'submodule', 'update'):
                    submodule_fetches.append(args[3:])
                if args[:2] != ('dotnet', 'pack'):
                    return
                package_id = next(a.split('=', 1)[1] for a in args if a.startswith('-p:BookProofBuildingModule='))
                source_commit = next(a.split('=', 1)[1] for a in args if a.startswith('-p:RepositoryCommit='))
                self.assertIn('-p:RepositoryUrl=' + SOURCE_REPOSITORY, args)
                self.assertIn('-p:RepositoryType=git', args)
                props = ET.parse(root / WORK / 'ModuleVersions.props')
                version = next(group.findtext('PackageVersion') for group in props.iter('PropertyGroup')
                               if group.findtext('PackageId') == package_id)
                path = root / WORK / 'feed' / (package_id + '.' + version + '.nupkg')
                with zipfile.ZipFile(path, 'w') as archive:
                    write_package(archive, package_id, version, package_repository(source_commit))
                builds.append(package_id)

            with patch('module_build.invoke', side_effect=fake_invoke), patch('module_build.inspect_projects'):
                first = materialize(root, plan(registry, files), source_commit=FIRST_COMMIT)
                self.assertEqual(3, len(builds))
                print_inputs = ('--init', '--recursive', '--', 'external/PrintEngine')
                self.assertEqual([print_inputs], submodule_fetches)
                submodule_fetches.clear()
                builds.clear()
                # #670: a warm cache can assemble the same composition without
                # scanners, but a corrupt entry must require full verification.
                cached_plan = plan(registry, files)
                self.assertEqual(3, len(cached_modules(root, cached_plan)))
                self.assertEqual(first, materialize(root, cached_plan, cache_only=True, source_commit=SECOND_COMMIT))
                self.assertEqual([], builds)

                # #667: a newly verified dependency can have new bytes under the same planned version.
                # Its previous consumer receipt does not certify that new package.
                dependency = root / CACHE / first[0]['package']
                with zipfile.ZipFile(dependency, 'a') as archive:
                    archive.writestr('contents.txt', 'different verified payload')
                receipt = dependency.with_suffix('.nupkg.json')
                receipt.write_text(json.dumps({**json.loads(receipt.read_text()), 'sha256': file_sha(dependency)}))
                self.assertCountEqual(['BookProof.Module.A', 'BookProof.Module.C'], cached_modules(root, cached_plan))
                replay = materialize(root, cached_plan, source_commit=SECOND_COMMIT)
                self.assertEqual(['BookProof.Module.B'], builds)
                self.assertEqual({'BookProof.Module.A': file_sha(dependency)}, replay[1]['tested_dependencies'])
                self.assertEqual(3, len(cached_modules(root, cached_plan)))
                lock = root / WORK / 'composition.lock.json'
                value = json.loads(lock.read_text())
                (root / 'build').mkdir()
                (root / 'build/modules.json').write_text(json.dumps(registry))
                with patch('module_build.tracked', return_value=files):
                    verify(root)
                    value['modules'][1]['tested_dependencies'] = first[1]['tested_dependencies']
                    lock.write_text(json.dumps(value))
                    with self.assertRaisesRegex(ValueError, 'Invalid composition package: BookProof.Module.B'):
                        verify(root)
                builds.clear()

                files['src/A/changed.cs'] = ('100644', 'changed')
                second = materialize(root, plan(registry, files), source_commit=SECOND_COMMIT)
                self.assertEqual(['BookProof.Module.A', 'BookProof.Module.B'], builds)
                self.assertEqual([], submodule_fetches)
                self.assertEqual(second[0]['version'], second[1]['dependencies']['BookProof.Module.A'])
                self.assertEqual(first[2]['version'], second[2]['version'])
                # #663: reused binary evidence must keep the SHA that was actually built and tested.
                self.assertEqual([SECOND_COMMIT, SECOND_COMMIT, FIRST_COMMIT], [m['source_commit'] for m in second])
                self.assertEqual(second, json.loads((root / WORK / 'composition.lock.json').read_text())['modules'])
                (root / CACHE / second[2]['package']).write_bytes(b'corrupt')
                builds.clear()
                updated_plan = plan(registry, files)
                self.assertNotIn('BookProof.Module.C', cached_modules(root, updated_plan))
                with self.assertRaisesRegex(RuntimeError, 'Verified cached module is missing or invalid'):
                    materialize(root, updated_plan, cache_only=True, source_commit=SECOND_COMMIT)
                self.assertEqual([], builds)
                materialize(root, updated_plan, source_commit=SECOND_COMMIT)
                self.assertEqual(['BookProof.Module.C'], builds)
                self.assertEqual([print_inputs], submodule_fetches)

    def test_independent_modules_overlap_but_dependent_waits_for_verified_package(self):
        modules = [module('B', ['A']), module('C'), module('A')]
        composition = plan({'schema': 1, 'modules': modules}, inputs(modules))
        a_started, c_started, a_finished = Event(), Event(), Event()
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / 'BookProof.slnx').write_text('<Solution/>')

            def fake_build(root, composition, m, jb, report_dir, codeql=None, *, source_commit):
                if m['id'].endswith('.A'):
                    a_started.set()
                    self.assertTrue(c_started.wait(10), 'Independent module C did not start')
                elif m['id'].endswith('.C'):
                    c_started.set()
                    self.assertTrue(a_started.wait(10), 'Independent module A did not start')
                else:
                    self.assertTrue(a_finished.is_set(), 'B started before A finished')
                    self.assertTrue(any((root / WORK / 'feed').glob('BookProof.Module.A.*.nupkg')))
                    self.assertTrue(any((root / CACHE).glob('BookProof.Module.A.*.nupkg.json')))
                package = root / WORK / 'feed' / (m['id'] + '.' + m['version'] + '.nupkg')
                with zipfile.ZipFile(package, 'w') as archive:
                    write_package(archive, m['id'], m['version'], package_repository(source_commit))
                if m['id'].endswith('.A'):
                    a_finished.set()
                return package

            with patch('module_build.build_isolated', side_effect=fake_build):
                self.assertEqual(3, len(materialize(root, composition, workers=2, source_commit=FIRST_COMMIT)))

    def test_failed_own_source_inspection_prevents_production_build(self):
        # #670: a failed stage stays identifiable when the CI log interleaves independent modules.
        m = plan({'schema': 1, 'modules': [module('A')]}, inputs([module('A')]))['modules'][0]
        output = io.StringIO()
        with tempfile.TemporaryDirectory() as tmp, redirect_stdout(output):
            with patch('module_build.inspect_projects', side_effect=RuntimeError('finding')), \
                    patch('module_build.invoke') as invoke:
                with self.assertRaisesRegex(RuntimeError, 'finding'):
                    build_one(Path(tmp), m, 'jb', Path(tmp), source_commit=FIRST_COMMIT)
                invoke.assert_not_called()
        started, failed = output.getvalue().splitlines()
        self.assertEqual('BookProof.Module.A: start source quality', started)
        self.assertRegex(failed, r'^BookProof\.Module\.A: failed source quality after \d+\.\d{2}s$')

    def test_module_inspection_reuses_cleanup_debug_model_and_runs_remaining_gates(self):
        # #670: reuse the successful cleanup model of the same scope instead of building it again for InspectCode.
        candidate = module('A')
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / WORK).mkdir(parents=True)

            def fake_invoke(cwd, *args):
                if 'scripts/auto_cleanup.py' in args:
                    Path(args[args.index('--patch') + 1]).write_bytes(b'')

            with patch('module_build.invoke', side_effect=fake_invoke) as invoke:
                inspect_projects(root, candidate, ['tests/A/Tests.csproj'], 'tests', 'jb', root / 'reports', 'codeql')
            commands = [call.args[1:] for call in invoke.call_args_list]
            self.assertEqual(4, len(commands))
            self.assertIn('scripts/auto_cleanup.py', commands[0])
            self.assertIn('BookProofModulePackageTest=true', commands[0])
            self.assertEqual(('jb', 'inspectcode'), commands[1][:2])
            self.assertIn('--no-build', commands[1])
            self.assertIn('--properties=BookProofBuildingModule=BookProof.Module.A;BookProofModulePackageTest=true', commands[1])
            self.assertIn('.github/actions/verification-summary/sarif.cjs', commands[2])
            self.assertIn('scripts/scoped_quality.py', commands[3])

    def test_module_qodana_uses_an_explicit_empty_baseline(self):
        # #670: a Cloud baseline cannot decide which findings count for a required module check.
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            config_path = root / WORK / 'qodana-scope.yaml'
            config_path.parent.mkdir(parents=True)
            out = root / 'reports'
            with patch('scoped_quality.ROOT', root), patch.dict('os.environ', {'GITHUB_ACTIONS': 'false'}), \
                    patch('scoped_quality.run') as run:
                run_qodana(config_path, out)
            scan, gate = [call.args for call in run.call_args_list]
            baseline = config_path.with_name('qodana-empty-baseline.sarif.json')
            subprocess.check_call(['node', '.github/actions/verification-summary/sarif.cjs', str(baseline)], cwd=ROOT)
            self.assertEqual('/data/project/' + baseline.relative_to(root).as_posix(), scan[scan.index('--baseline') + 1])
            self.assertEqual(('node', '.github/actions/verification-summary/sarif.cjs', str(out / 'qodana.sarif.json')), gate)

    # #666, build 1781. A Docker startup failure can retry the public pull once.
    # A scanner failure must still block promotion without retrying or skipping the SARIF gate.
    def test_module_qodana_recovers_only_from_docker_startup_failure(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            config_path = root / 'scope.yaml'
            with patch('scoped_quality.ROOT', root), patch.dict('os.environ', {'GITHUB_ACTIONS': 'true'}), \
                    patch('scoped_quality.run') as run:
                run.side_effect = [subprocess.CalledProcessError(125, 'docker'), None, None, None, None]
                run_qodana(config_path, root)
                scan, pull, retry, cleanup, gate = [call.args for call in run.call_args_list]
                self.assertEqual(('docker', '--config'), pull[:2])
                self.assertEqual(('pull', 'jetbrains/qodana-dotnet:2026.3'), pull[3:])
                self.assertIn(pull[-1], scan)
                self.assertEqual(scan, retry)
                self.assertEqual(('sudo', 'chown'), cleanup[:2])
                self.assertIn('.github/actions/verification-summary/sarif.cjs', gate)
                run.reset_mock()
                run.side_effect = [subprocess.CalledProcessError(1, 'docker'), None]
                with self.assertRaises(subprocess.CalledProcessError):
                    run_qodana(config_path, root)
                self.assertEqual([scan, cleanup], [call.args for call in run.call_args_list])

    def test_failed_module_keeps_verified_independent_packages_without_a_lock(self):
        # #663 and #667: a failure cannot publish a composition or start its
        # dependents, but a verified independent package can serve the retry.
        # Report the root failure for both direct and transitive blocked modules.
        modules = [module('A'), module('B', ['A']), module('C'), module('D', ['B'])]
        composition = plan({'schema': 1, 'modules': modules}, inputs(modules))
        built = []
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / 'BookProof.slnx').write_text('<Solution/>')
            lock = root / WORK / 'composition.lock.json'
            lock.parent.mkdir(parents=True)
            lock.write_text('obsolete composition')
            cache = root / CACHE
            cache.mkdir(parents=True)
            (cache / 'old.nupkg').write_bytes(b'obsolete package')
            (cache / 'old.nupkg.json').write_text('{}')

            def fake_build(root, composition, m, jb, report_dir, codeql=None, *, source_commit):
                built.append(m['id'])
                if m['id'].endswith('.A'):
                    raise RuntimeError('inspection failed')
                package = root / WORK / 'feed' / (m['id'] + '.' + m['version'] + '.nupkg')
                with zipfile.ZipFile(package, 'w') as archive:
                    write_package(archive, m['id'], m['version'], package_repository(source_commit))
                return package

            output = io.StringIO()
            with patch('module_build.build_isolated', side_effect=fake_build), redirect_stdout(output):
                with self.assertRaisesRegex(RuntimeError, 'Module verification failed: BookProof.Module.A'):
                    materialize(root, composition, workers=2, source_commit=FIRST_COMMIT)
            blocked = [line for line in output.getvalue().splitlines() if 'blocked by failed modules' in line]
            self.assertEqual(['BookProof.Module.B: blocked by failed modules BookProof.Module.A',
                              'BookProof.Module.D: blocked by failed modules BookProof.Module.A'], blocked)
            self.assertCountEqual(['BookProof.Module.A', 'BookProof.Module.C'], built)
            self.assertFalse(lock.exists())
            verified = cached_modules(root, composition)
            self.assertEqual(['BookProof.Module.C'], list(verified))
            package = package_name(next(m for m in composition['modules'] if m['id'] in verified))
            self.assertEqual({package, package + '.json'}, {file.name for file in cache.iterdir()})

        # MOD-23: each successful matrix member now saves its own evidence even if a sibling fails.
        workflow = (ROOT / '.github/workflows/module.yml').read_text()
        cache_save = workflow.split('name: Cache the tested package', 1)[1].split('- name:', 1)[0]
        self.assertIn("steps.receipt.outputs.verified == 'false'", cache_save)
        self.assertIn('uses: actions/cache/save@', cache_save)
        self.assertIn('steps.cache-key.outputs.key', cache_save)

    def test_module_test_projects_cannot_be_shared_or_integration_hosts(self):
        a, b = module('A'), module('B')
        b['tests'] = a['tests']
        with self.assertRaises(ValueError):
            plan({'schema': 1, 'modules': [a, b]}, inputs([a, b]))
        a['tests'][0]['project'] = 'tests/BookProof.Tests/BookProof.Tests.csproj'
        with self.assertRaises(ValueError):
            plan({'schema': 1, 'modules': [a]}, inputs([a]))

    def test_platforms_consume_same_composition_and_zero_modules_skip_build(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        self.assertIn("if: needs.prepare.outputs.has_modules == 'true'", workflow)
        self.assertGreaterEqual(workflow.count('uses: ./.github/actions/restore-module-composition'), 12)
        self.assertIn('python3 scripts/module_build.py build', workflow)
        self.assertIn('name: bookproof-module-composition', workflow)
        self.assertEqual(1, json.loads((ROOT / 'build/modules.json').read_text())['schema'])

    def test_module_job_checks_receipts_before_deciding_whether_to_start_scanners(self):
        # #670: cache service hits alone do not authorize skipping verification.
        job = (ROOT / '.github/workflows/module.yml').read_text()
        probe = job.index('python3 scripts/module_matrix.py status')
        self.assertLess(probe, job.index('github/codeql-action/setup-codeql@v4'))
        for step in ('actions/setup-dotnet@', 'github/codeql-action/setup-codeql@', 'Install module inspection tools',
                     'Clean, inspect, build and test the module'):
            self.assertIn("if: steps.receipt.outputs.verified == 'false'", job.split(step, 1)[1].split('\n      - ', 1)[0])
        self.assertIn('python3 scripts/module_matrix.py build', job)

    # #666, build 1799. Overlap only the image download with setup, never the required scan.
    def test_qodana_prefetch_starts_after_a_miss_before_tool_setup(self):
        workflow = (ROOT / '.github/workflows/module.yml').read_text()
        before, after = workflow.split('- name: Prefetch Qodana during tool installation')
        self.assertIn('module_matrix.py status', before)
        prefetch, tools = after.split('- uses: actions/setup-dotnet@', 1)
        self.assertIn("if: steps.receipt.outputs.verified == 'false'", prefetch)
        self.assertIn('from scoped_quality import QODANA_IMAGE', prefetch)
        self.assertIn('docker pull --quiet "$image"', prefetch)
        self.assertTrue(prefetch.rstrip().endswith('&'))
        self.assertNotIn('QODANA_TOKEN', prefetch)
        self.assertIn('module_matrix.py build', tools)

    def test_native_module_jobs_fetch_owned_fixtures_only_after_a_cache_miss(self):
        # #667: a native suite uses the verified packages and only fetches its own checkout inputs.
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        matrix = native_test_matrix(plan(registry, tracked(ROOT)))
        native_inputs = {item['module']: item['submodules'] for item in matrix}
        self.assertEqual([], native_inputs['BookProof.Module.Core'])
        self.assertEqual(['external/PeachPDF'], native_inputs['BookProof.Module.Print'])

        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        job = workflow.split('\n  module-macos:\n', 1)[1].split('\n  prebuild-quality:\n', 1)[0]
        self.assertNotIn('submodules: true', job)
        # #667: native evidence includes the locked package and all of its runtime dependencies.
        package_key = job.index('module_build.py package-set-key --module "$MODULE_ID"')
        self.assertLess(job.index('uses: ./.github/actions/restore-module-composition'), package_key)
        self.assertLess(package_key, job.index('uses: actions/cache/restore@'))
        test_step = job.split('- name: Test the exact module package', 1)[1].split('- name:', 1)[0]
        self.assertIn("if: steps.evidence.outputs.cache-hit != 'true'", test_step)
        self.assertIn('MODULE_SUBMODULES: ${{ toJSON(matrix.submodules) }}', test_step)
        self.assertLess(test_step.index('checkout_submodules(Path.cwd()'), test_step.index('dotnet run'))


if __name__ == '__main__':
    unittest.main()
