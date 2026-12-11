"""Keep the PeachPDF fork a pinned submodule that every build checks out, outside BookProof's own policy, with its notices shipped.

Specification: issue #522. BookProof.Print lays out print pages with the fork in external/PeachPDF. Each job that builds
or restores .NET projects checks the submodule out; the fork builds with its own MSBuild and analyzer settings; the
heads embed its licence and notices, and the packages carry the same files.
"""
import configparser
from pathlib import Path
import re
import subprocess
import sys
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
import bundled_notices

SUBMODULE = 'external/PeachPDF'
PRINT_PROJECT = ROOT / 'src/BookProof.Print/BookProof.Print.csproj'
BUILDS = re.compile(r'\bdotnet (?:build|run|publish|restore|test)\b|scripts/(?:publish_browser|dependency_report|package)\.py')
JOB = re.compile(r'^  ([A-Za-z0-9_-]+):\n((?:    .*\n|\s*\n)*)', re.MULTILINE)


class PrintEngineTests(unittest.TestCase):
    # Issue #522: the fork is a submodule on its BookProof branch, pinned by the commit the repository records.
    def test_the_fork_is_a_pinned_submodule(self):
        modules = configparser.ConfigParser()
        modules.read(ROOT / '.gitmodules', encoding='utf-8')
        section = f'submodule "{SUBMODULE}"'
        self.assertEqual((SUBMODULE, 'https://github.com/VasoliChatGPTOrg/PeachPDF.git', 'bookproof'),
                         (modules[section]['path'], modules[section]['url'], modules[section]['branch']))
        entry = subprocess.run(['git', 'ls-files', '--stage', SUBMODULE], cwd=ROOT, capture_output=True, text=True, check=True).stdout
        self.assertRegex(entry, r'^160000 [0-9a-f]{40} 0\t' + re.escape(SUBMODULE))

    # Issue #522: a job that builds without the submodule would miss the print projects and the notices the heads embed.
    def test_every_job_that_builds_checks_out_the_submodule(self):
        for workflow in sorted((ROOT / '.github/workflows').glob('*.yml')):
            for name, body in JOB.findall(workflow.read_text(encoding='utf-8')):
                if BUILDS.search(body):
                    with self.subTest(workflow=workflow.name, job=name):
                        self.assertRegex(body, r'uses: actions/checkout@\S+\n\s+with:\n(?:\s+\S.*\n)*?\s+submodules: true')

    # Issue #522: the fork keeps its own settings. Its src/Directory.Build.props ends the MSBuild walk, and an
    # .editorconfig root above it keeps BookProof's analyzer severities and formatting rules off its sources.
    def test_the_fork_builds_with_its_own_settings(self):
        self.assertEqual('root = true', (ROOT / 'external/.editorconfig').read_text(encoding='utf-8').strip())
        if not (ROOT / SUBMODULE / 'src').exists():
            self.skipTest('check out the submodule first')
        for props in ('Directory.Build.props', 'Directory.Packages.props'):
            self.assertTrue((ROOT / SUBMODULE / 'src' / props).exists(), props)

    # #522, #663 and #667: Print depends on the Core module and the pinned fork. Only its package build declares the
    # NuGet dependencies needed by the fork assemblies it embeds. Neither build references the user interface.
    def test_the_print_project_references_only_core_and_the_fork_libraries(self):
        project = ET.parse(PRINT_PROJECT).getroot()
        modules = [(item.get('Include'), item.get('ProjectPath')) for item in project.iter('BookProofModuleReference')]
        self.assertEqual([('BookProof.Module.Core', '../BookProof.Core/BookProof.Core.csproj')], modules)
        references = [item.get('Include') for item in project.iter('ProjectReference') if 'Include' in item.attrib]
        self.assertTrue(references)
        for item in project.iter('ProjectReference'):
            for reference in (item.get('Include') or item.get('Update', '')).split(';'):
                with self.subTest(reference=reference):
                    self.assertTrue(reference.startswith(f'../../{SUBMODULE}/src/'))
                    self.assertNotIn('Avalonia', reference)

        package_groups = [group for group in project.findall('ItemGroup') if group.findall('PackageReference')]
        self.assertEqual(["'$(BookProofBuildingModule)' == 'BookProof.Module.Print'"], [group.get('Condition') for group in package_groups])
        self.assertEqual({'MimeKit.Core', 'PeachImage', 'System.Security.Cryptography.Pkcs'},
                         {item.get('Include') for item in project.iter('PackageReference')})

    # Issue #522: every head shows the fork's licence and notices, and every package carries the same files.
    def test_the_heads_and_packages_ship_the_fork_notices(self):
        for project in ('src/BookProof.App/BookProof.App.csproj', 'src/BookProof.SingleView/BookProof.SingleView.csproj'):
            imports = [item.get('Project') for item in ET.parse(ROOT / project).getroot().iter('Import')]
            self.assertIn('../BookProof.Print/PeachPDF.Notices.props', imports, project)
        for script in ('scripts/package.py', 'scripts/publish_browser.py'):
            self.assertIn('bundled_notices.write(', (ROOT / script).read_text(encoding='utf-8'), script)
        names = re.search(r'LicenseNames\s*=\s*\[([^\]]*)\]', (ROOT / 'src/BookProof.App/Startup/BundledAssets.cs').read_text(encoding='utf-8'))
        notices = bundled_notices.sources()
        self.assertEqual({'PEACHPDF-LICENSE.txt', 'PEACHPDF-THIRD-PARTY-LICENSES.md'}, set(notices))
        for name, files in notices.items():
            with self.subTest(name=name):
                self.assertIn(f'"{name}"', names.group(1))
                self.assertTrue(all(path.is_relative_to(ROOT / SUBMODULE) for path in files), files)
        if not (ROOT / SUBMODULE / 'LICENSE').exists():
            self.skipTest('check out the submodule first')
        third_party = bundled_notices.text(notices['PEACHPDF-THIRD-PARTY-LICENSES.md'])
        self.assertIn('Justin Haygood', bundled_notices.text(notices['PEACHPDF-LICENSE.txt']))
        for component in ('PdfSharpCore', 'ExCSS', 'FreeType', 'Hyphenation patterns'):
            self.assertIn(component, third_party)


if __name__ == '__main__':
    unittest.main()
