"""Keep the domain core independent of the desktop UI and native rendering stack."""
import json
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]


class ArchitectureTests(unittest.TestCase):
    def test_core_dependency_direction_excludes_ui_and_native_rendering(self):
        project = ET.parse(ROOT / 'src/BookProof.Core/BookProof.Core.csproj')
        self.assertFalse(project.findall('.//ProjectReference'))
        packages = [item.attrib['Include'] for item in project.findall('.//PackageReference')]
        for package in packages:
            self.assertFalse(any(name in package for name in ('Avalonia', 'Skia', 'PDFium', 'PDFtoImage')), package)
        for source in (ROOT / 'src/BookProof.Core').rglob('*.cs'):
            if {'obj', 'bin'} & set(source.parts):
                continue
            text = source.read_text(encoding='utf-8')
            self.assertNotIn('using BookProof.App', text, source.name)
            self.assertNotIn('using Avalonia', text, source.name)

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

    def test_localization_accessors_match_the_neutral_resources(self):
        import subprocess
        import sys
        subprocess.run([sys.executable, str(ROOT / 'scripts/generate_ui_text.py'), '--check'], check=True)


if __name__ == '__main__':
    unittest.main()
