"""Module orchestration regression tests (MOD-22/23)."""
import json
from pathlib import Path
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from module_build import plan, write_references, verified_package, WORK


def module(name, dependencies=()):
    return {'id': 'BookProof.Module.' + name, 'version': '1.0.0',
            'project': 'src/' + name + '/' + name + '.csproj',
            'dependencies': ['BookProof.Module.' + x for x in dependencies],
            'inputs': [], 'tests': [{'project': 'tests/' + name + '/Tests.csproj', 'kind': 'test'}]}


def inputs(modules):
    return {p: ('100644', 'a') for m in modules
            for p in [m['project'], m['tests'][0]['project']]}


class ModuleBuildTests(unittest.TestCase):
    def test_zero_modules_is_supported(self):
        self.assertEqual([], plan({'schema': 1, 'modules': []}, {})['modules'])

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

    def test_global_input_change_invalidates_all(self):
        modules = [module('A'), module('B')]
        files = inputs(modules)
        registry = {'schema': 1, 'modules': modules}
        first = plan(registry, files)
        files['Directory.Build.props'] = ('100644', 'changed')
        second = plan(registry, files)
        self.assertTrue(all(a['version'] != b['version'] for a, b in zip(first['modules'], second['modules'])))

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

    def test_cache_miss_never_counts_as_verified(self):
        m = plan({'schema': 1, 'modules': [module('A')]}, inputs([module('A')]))['modules'][0]
        with tempfile.TemporaryDirectory() as tmp:
            self.assertFalse(verified_package(Path(tmp) / 'missing.nupkg', Path(tmp) / 'missing.json', m))

    def test_platforms_consume_same_composition_and_zero_modules_skip_build(self):
        workflow = (ROOT / '.github/workflows/build.yml').read_text()
        self.assertIn("if: steps.module-plan.outputs.has_modules == 'true'", workflow)
        self.assertEqual(8, workflow.count('uses: ./.github/actions/restore-module-composition'))
        self.assertIn('python3 scripts/module_build.py build', workflow)
        self.assertIn('name: bookproof-module-composition', workflow)
        self.assertEqual({'schema': 1, 'modules': []}, json.loads((ROOT / 'build/modules.json').read_text()))


if __name__ == '__main__':
    unittest.main()
