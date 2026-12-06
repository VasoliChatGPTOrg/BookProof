"""Keep the domain core independent of the desktop UI and native rendering stack."""
import json
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]


class ArchitectureTests(unittest.TestCase):
    def test_core_dependency_direction_excludes_ui_and_native_rendering(self):
        project = ET.parse(ROOT / 'src/BookProof.Core/BookProof.Core.csproj')
        # Only the build-time generators may be referenced, as an analyzer without a runtime assembly.
        for reference in project.findall('.//ProjectReference'):
            self.assertTrue(reference.attrib['Include'].endswith('BookProof.Generators.csproj'), reference.attrib['Include'])
            self.assertEqual(('Analyzer', 'false'), (reference.attrib.get('OutputItemType'), reference.attrib.get('ReferenceOutputAssembly')))
        packages = [item.attrib['Include'] for item in project.findall('.//PackageReference')]
        for package in packages:
            self.assertFalse(any(name in package for name in ('Avalonia', 'Skia', 'PDFium', 'PDFtoImage')), package)
        for source in (ROOT / 'src/BookProof.Core').rglob('*.cs'):
            if {'obj', 'bin'} & set(source.parts):
                continue
            text = source.read_text(encoding='utf-8')
            self.assertNotIn('using Vipl.BookProof.App', text, source.name)
            self.assertNotIn('using Avalonia', text, source.name)

    def test_project_frameworks_are_explicit_and_generator_edges_are_pinned(self):
        # #514: .NET 11 migration must retain the compiler-host target in IDE and CLI builds.
        shared = ET.parse(ROOT / 'Directory.Build.props')
        self.assertIsNone(shared.find('.//TargetFramework'))
        generator = ET.parse(ROOT / 'src/BookProof.Generators/BookProof.Generators.csproj')
        self.assertEqual('netstandard2.0', generator.findtext('.//TargetFramework'))
        references = []
        for directory in ('src', 'tests', 'tools'):
            for path in sorted((ROOT / directory).glob('*/*.csproj')):
                project = ET.parse(path)
                self.assertTrue(project.findtext('.//TargetFramework') or project.findtext('.//TargetFrameworks'), path)
                for reference in project.findall('.//ProjectReference'):
                    if reference.get('Include', '').endswith('BookProof.Generators.csproj'):
                        references.append(path)
                        self.assertEqual('TargetFramework=netstandard2.0', reference.get('SetTargetFramework'), path)
                        self.assertEqual('true', reference.get('SkipGetTargetFrameworkProperties'), path)
        self.assertGreaterEqual(len(references), 4)

    def test_source_folders_group_components_without_collecting_unrelated_files(self):
        maximum_source_files = 12
        for root in (ROOT / 'src').iterdir():
            directories = {source.parent for source in root.rglob('*.cs')
                           if not {'obj', 'bin', 'Assets'} & set(source.parts)}
            for directory in directories:
                self.assertLessEqual(len(list(directory.glob('*.cs'))), maximum_source_files, directory)

    def test_skia_managed_and_native_packages_share_one_native_release(self):
        assets = ROOT / 'src/BookProof.App/obj/project.assets.json'
        if not assets.exists():
            self.skipTest('restore the desktop project first')
        libraries = json.loads(assets.read_text(encoding='utf-8'))['libraries']
        releases = {}
        for key in libraries:
            name, version = key.split('/')
            if name == 'SkiaSharp' or name.startswith('SkiaSharp.NativeAssets.'):
                releases.setdefault('.'.join(version.split('.')[:2]), []).append(key)
        self.assertEqual(1, len(releases), releases)

    def test_every_pdfium_platform_package_uses_the_shared_pdfium_release(self):
        declared = ET.parse(ROOT / 'Directory.Build.props').getroot().findtext('.//PdfiumVersion')
        self.assertTrue(declared, 'Directory.Build.props declares no PdfiumVersion')
        for project in sorted((ROOT / 'src').glob('*/*.csproj')):
            for reference in ET.parse(project).getroot().iter('PackageReference'):
                if reference.get('Include', '').startswith('bblanchon.PDFium.'):
                    self.assertEqual('$(PdfiumVersion)', reference.get('Version'), f'{project.name}: {reference.get("Include")}')

        assets = ROOT / 'src/BookProof.App/obj/project.assets.json'
        if not assets.exists():
            self.skipTest('restore the desktop project first')
        resolved = {key for key in json.loads(assets.read_text(encoding='utf-8'))['libraries']
                    if key.startswith('bblanchon.PDFium.')}
        self.assertTrue(resolved, 'The desktop restore contains no PDFium package')
        self.assertEqual({declared}, {key.split('/')[1] for key in resolved}, resolved)

    def test_icons_render_from_native_geometry_and_never_from_the_png_reference_sheet(self):
        for source in (ROOT / 'src').rglob('*'):
            if source.suffix in ('.cs', '.axaml', '.csproj') and not {'obj', 'bin'} & set(source.parts):
                self.assertNotIn('icon-style-reference', source.read_text(encoding='utf-8'), source.name)
        self.assertTrue((ROOT / 'src/BookProof.App/Assets/Icons/BookProof.Icons.axaml').exists())

    def test_localization_accessors_are_generated_from_each_catalog_at_build_time(self):
        self.assertFalse(list((ROOT / 'src').rglob('*Text.g.cs')))
        for project, catalog, access in (('BookProof.App', 'UiText', 'internal'), ('BookProof.Core', 'ErrorText', 'public')):
            files = ET.parse(ROOT / 'src' / project / f'{project}.csproj').findall('.//AdditionalFiles')
            self.assertIn((f'Localization/{catalog}.resx', f'Vipl.{project}.Localization', access),
                          [(item.attrib['Include'], item.attrib.get('CatalogNamespace'), item.attrib.get('CatalogAccess')) for item in files])


if __name__ == '__main__':
    unittest.main()
