"""Keep every C# source in one project of the solution that the inspections read, and the projects outside it built.

Specification: issue #491 (TD-45). Each source file is inspected in one project: the single-view projects, which
compile the desktop sources and two desktop test files as linked items, stay out of BookProof.slnx, and CI builds,
tests and lists them by project path instead.
"""
from pathlib import Path
import re
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
import dependency_report

SOLUTION = ROOT / 'BookProof.slnx'
WORKFLOW = ROOT / '.github' / 'workflows' / 'build.yml'
LINKED_SOURCE = re.compile(r'<Compile\s+Include="(?:\.\./|\$\()')


def solution_projects():
    return {ROOT / path for path in re.findall(r'<Project Path="([^"]+)"', SOLUTION.read_text(encoding='utf-8'))}


class SolutionLayoutTests(unittest.TestCase):
    # Issue #491: a project that compiles another project's sources as links stays out of the solution, so the
    # inspection reports each line once.
    def test_no_solution_project_compiles_linked_sources(self):
        for project in sorted(solution_projects()):
            with self.subTest(project=project.relative_to(ROOT).as_posix()):
                self.assertIsNone(LINKED_SOURCE.search(project.read_text(encoding='utf-8')))

    # Issue #491: the projects left out are still built, tested and listed for their dependencies.
    def test_the_single_view_projects_are_built_tested_and_listed_by_path(self):
        workflow = WORKFLOW.read_text(encoding='utf-8')
        self.assertIn('dotnet build tests/BookProof.SingleView.Tests -c Release', workflow)
        self.assertIn('dotnet run --project tests/BookProof.SingleView.Tests', workflow)
        separate = {path.resolve() for path in dependency_report.SEPARATE_PROJECTS}
        linked = {path.resolve() for path in ROOT.glob('*/*/*.csproj')
                  if LINKED_SOURCE.search(path.read_text(encoding='utf-8')) and path.parent.name.startswith('BookProof.SingleView')}
        self.assertEqual(separate, linked)
        self.assertFalse(separate & {path.resolve() for path in solution_projects()})


if __name__ == '__main__':
    unittest.main()
