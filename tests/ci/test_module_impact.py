"""MOD-22 #665 compares complete input sets rather than the last pair of pushes."""
import unittest

from test_module_build import FIRST_COMMIT, SECOND_COMMIT, inputs, module
from module_impact import snapshot, impact, report


class ModuleImpact(unittest.TestCase):
    def setUp(self):
        modules = [module('Domain'), module('A', ['Domain']), module('B', ['Domain']), module('Final', ['A', 'B'])]
        self.registry = {'schema': 1, 'modules': modules, 'contracts': [
            {'id': 'a', 'kind': 'run', 'project': 'tests/Contract/Contract.csproj', 'dependencies': ['BookProof.Module.A']}]}
        self.files = {**inputs(modules), 'tests/Contract/Contract.csproj': ('100644', 'a'),
                      'src/Domain/Type.cs': ('100644', 'b'), 'src/B/Old.cs': ('100644', 'c')}
        self.previous = snapshot(self.registry, self.files, FIRST_COMMIT)

    def changes(self):
        return impact(snapshot(self.registry, self.files, SECOND_COMMIT), self.previous)

    # #665. Dependency changes must reach both consumers and count a shared descendant only once.
    def test_shared_and_accumulated_changes(self):
        self.files['src/Domain/Type.cs'] = ('100644', 'd')
        self.files['src/B/New.cs'] = self.files.pop('src/B/Old.cs')
        changes = self.changes()
        self.assertEqual(['BookProof.Module.Domain'], changes['roots'])
        self.assertEqual(['BookProof.Module.A', 'BookProof.Module.B', 'BookProof.Module.Final'], changes['downstream'])
        self.assertEqual(['a'], changes['contracts'])
        self.assertTrue(changes['integration'])

    # #665. Deleting a leaf input still changes its fingerprint, without invalidating an unrelated contract.
    def test_delete_and_contract_only_change(self):
        del self.files['src/B/Old.cs']
        changes = self.changes()
        self.assertEqual(['BookProof.Module.B'], changes['roots'])
        self.assertEqual(['BookProof.Module.Final'], changes['downstream'])
        self.assertEqual([], changes['contracts'])
        self.files['src/B/Old.cs'] = ('100644', 'c')
        self.files['tests/Contract/Case.cs'] = ('100644', 'e')
        self.assertEqual(['a'], self.changes()['contracts'])
        self.assertFalse(self.changes()['integration'])

    # #665. Unknown paths must not disappear as documentation. Missing evidence means no assumed reuse.
    def test_docs_unknown_paths_and_missing_baseline(self):
        self.files['docs/readme.md'] = ('100644', 'f')
        self.assertFalse(self.changes()['integration'])
        self.files['new-input.conf'] = ('100644', 'f')
        self.assertTrue(self.changes()['integration'])
        self.assertEqual(4, len(self.changes()['unchanged']))
        self.assertIn('Unchanged package versions — 0/4', '\n'.join(report(self.previous, {})))
