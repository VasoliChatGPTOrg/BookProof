"""Keep the PeachPDF fork pinned, outside BookProof's own policy, with its notices shipped.

Specification: issue #522. BookProof.Print lays out print pages with the fork in external/PeachPDF. Source builds need
the submodule and keep its own MSBuild and analyzer settings. The licence and notices are available in the heads and
packages. Issue #667 permits packaged desktop GUI and analysis jobs to use verified Print rather than the fork sources.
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

    # Issues #522 and #667: GUI and analysis jobs can skip the fork only when the actual Print project is packaged.
    def test_every_build_has_the_submodule_or_the_verified_print_package(self):
        for workflow in sorted((ROOT / '.github/workflows').glob('*.yml')):
            for name, body in JOB.findall(workflow.read_text(encoding='utf-8')):
                if BUILDS.search(body):
                    with self.subTest(workflow=workflow.name, job=name):
                        if workflow.name == 'build.yml' and name in ('gui-linux', 'gui-macos', 'inspectcode', 'codeql'):
                            self.assertIn("submodules: ${{ needs.prepare.outputs.has_prebuilt_print != 'true' }}", body)
                            self.assertIn("if: needs.prepare.outputs.has_modules == 'true'\n"
                                          "        uses: ./.github/actions/restore-module-composition", body)
                        elif workflow.name == 'build.yml' and name == 'intermodule-tests':
                            # #668 and #675. Publish the reduced Reading host only against verified contract inputs.
                            restore = body.index('uses: ./.github/actions/restore-module-composition')
                            contract = body.index('python3 scripts/module_build.py contract --contract')
                            publish = body.index('dotnet publish tests/BookProof.Reading.Contracts')
                            self.assertLess(restore, contract)
                            self.assertLess(contract, publish)
                            self.assertIn('-p:BookProofBuildingModule=contract.reading-edition', body[publish:])
                            self.assertEqual(1, len(BUILDS.findall(body)))
                        elif workflow.name == 'build.yml' and name == 'module-macos':
                            # #667, 63465328: native suites run against locked packages. The module matrix test
                            # separately verifies that Print fetches its PeachPDF fixtures before an uncached run.
                            self.assertIn("BookProofModulePackageTest: 'true'", body)
                            self.assertLess(body.index('uses: ./.github/actions/restore-module-composition'),
                                            body.index('dotnet run --project "$TEST_PROJECT"'))
                        else:
                            self.assertRegex(body, r'uses: actions/checkout@\S+\n\s+with:\n(?:\s+\S.*\n)*?\s+submodules: true')

    def test_reusable_qodana_keeps_the_source_checkout_as_its_default(self):
        workflow = (ROOT / '.github/workflows/qodana.yml').read_text()
        self.assertIn('has_prebuilt_print:\n        type: boolean\n        default: false', workflow)
        self.assertIn('submodules: ${{ !inputs.has_prebuilt_print }}', workflow)
        self.assertIn('if: inputs.has_modules\n        uses: ./.github/actions/restore-module-composition', workflow)
        caller = (ROOT / '.github/workflows/build.yml').read_text()
        self.assertIn("has_prebuilt_print: ${{ needs.prepare.outputs.has_prebuilt_print == 'true' }}", caller)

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
    # #658 with the owner direction of 2026-12-15 under #644 (a module owns its localization): Print owns the catalog of
    # its messages, so it also takes the catalog generator, as an analyzer only and never as a library.
    # #649 with the same direction (a module owns its whole domain): the structure detection, OCR heuristics, normalization
    # and rule pipelines that the print's output preparation runs left Core for the headless Preparation package, so Print
    # names that package beside Core. The invariant is unchanged: no user interface and nothing else is referenced.
    # #649 with the same direction: the print model (profiles, settings, paper, sheets, preview data) left Core for the
    # headless PrintModel package, so the engine names that package too. It is still headless and has no user interface.
    def test_the_print_project_references_only_headless_domains_and_the_fork_libraries(self):
        # #678. The print index consumes the same locator resolution and collation as the editor.
        project = ET.parse(PRINT_PROJECT).getroot()
        modules = [(item.get('Include'), item.get('ProjectPath')) for item in project.iter('BookProofModuleReference')
                   if item.get('OutputItemType') != 'Analyzer']
        self.assertEqual([('BookProof.Module.Core', '../BookProof.Core/BookProof.Core.csproj'),
                          # #684. PrintContentsSources uses the headless EPUB navigation reader.
                          ('BookProof.Module.EpubNavigation', '../BookProof.EpubNavigation/BookProof.EpubNavigation.csproj'),
                          ('BookProof.Module.PrintModel', '../BookProof.PrintModel/BookProof.PrintModel.csproj'),
                          ('BookProof.Module.Preparation', '../BookProof.Preparation/BookProof.Preparation.csproj'),
                          ('BookProof.Module.Notes', '../BookProof.Notes/BookProof.Notes.csproj')], modules)
        analyzers = [item for item in project.iter('BookProofModuleReference') if item.get('OutputItemType') == 'Analyzer']
        self.assertEqual(['BookProof.Module.Generators'], [item.get('Include') for item in analyzers])
        self.assertEqual(('analyzers', 'all', 'false'), tuple(analyzers[0].get(name) for name in
                                                              ('IncludeAssets', 'PrivateAssets', 'ReferenceOutputAssembly')))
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

    # Issue #522: both head types show the fork's licence and notices, and every package carries the same files.
    # Issue #667: desktop takes them from the verified Print module, while single-view heads keep their own copy.
    def test_the_heads_and_packages_ship_the_fork_notices(self):
        desktop = ET.parse(ROOT / 'src/BookProof.App/BookProof.App.csproj').getroot()
        self.assertIsNotNone(desktop.find(".//BookProofModuleReference[@Include='BookProof.Module.Print']"))
        self.assertIsNone(desktop.find(".//Import[@Project='../BookProof.Print/PeachPDF.Notices.props']"))
        single_view = ET.parse(ROOT / 'src/BookProof.SingleView/BookProof.SingleView.csproj').getroot()
        self.assertIsNotNone(single_view.find(".//Import[@Project='../BookProof.Print/PeachPDF.Notices.props']"))
        print_project = ET.parse(PRINT_PROJECT).getroot()
        self.assertIn('PeachPDF.Notices.props', [item.get('Project') for item in print_project.iter('Import') if item.get('Condition') is None])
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
