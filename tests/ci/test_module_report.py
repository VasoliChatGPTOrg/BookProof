"""MOD-01 and MOD-23 (#644, #666) expose current verification ownership and tested package provenance in Actions."""
import tempfile
import unittest
from pathlib import Path

from test_module_build import FIRST_COMMIT, SECOND_COMMIT, ROOT, module
from module_report import package_report, scope_report


class ModuleReportTests(unittest.TestCase):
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

    def test_empty_registry_can_still_report_the_source_scope(self):
        # #666 supports a host with no registered producers.
        report = scope_report(ROOT, [], {'modules': []})
        self.assertIn('0 of 0 application lines (n/a)', report)
        self.assertIn('| Integration | 0 | 0 | 0 |', report)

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
