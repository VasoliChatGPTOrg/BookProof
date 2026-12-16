"""MOD-31 #675. The source graph and package test graph must describe the same dependencies."""
import json
import tempfile
import unittest
from pathlib import Path

from test_module_build import ROOT, module
from module_boundaries import check_boundaries


class ModuleBoundaries(unittest.TestCase):
    # #675 and #647. The shell may depend on shared contracts and primitives. Feature implementations belong in the host.
    def test_source_projects_match_registry_and_shell_stays_independent(self):
        registry = json.loads((ROOT / 'build/modules.json').read_text())
        check_boundaries(ROOT, registry)
        shell = next(item for item in registry['modules'] if item['id'] == 'BookProof.Module.Shell')
        permitted = {'Core', 'Composition', 'UI', 'Ribbon.Contracts', 'Preferences', 'Generators'}
        self.assertLessEqual(set(shell['dependencies']), {'BookProof.Module.' + name for name in permitted})

    # #664 and #675. Reject a source bypass, a path for a different package and unnecessary upstream work.
    def test_wrong_reference_and_unused_dependency(self):
        entry = module('A')
        registry = {'modules': [entry]}
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory).resolve()
            source = root / entry['project']
            source.parent.mkdir(parents=True)
            source.write_text('<Project />')
            test = root / entry['tests'][0]['project']
            test.parent.mkdir(parents=True)
            with self.assertRaisesRegex(ValueError, 'bypasses'):
                test.write_text('<Project><ProjectReference Include="../../src/A/A.csproj" /></Project>')
                check_boundaries(root, registry)
            template = '<Project><BookProofModuleReference Include="BookProof.Module.A" ProjectPath="../../src/{0}/{0}.csproj" /></Project>'
            test.write_text(template.format('B'))
            with self.assertRaisesRegex(ValueError, 'targets differ'):
                check_boundaries(root, registry)
            test.write_text(template.format('A'))
            check_boundaries(root, registry)
            entry['dependencies'].append('BookProof.Module.UI')
            with self.assertRaisesRegex(ValueError, 'unused dependencies'):
                check_boundaries(root, registry)
