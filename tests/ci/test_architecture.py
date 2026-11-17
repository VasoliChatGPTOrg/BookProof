"""Keep the domain core independent of the desktop UI and native rendering stack."""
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
        for source in (ROOT / 'src/BookProof.Core').glob('*.cs'):
            text = source.read_text(encoding='utf-8')
            self.assertNotIn('using BookProof.App', text, source.name)
            self.assertNotIn('using Avalonia', text, source.name)


if __name__ == '__main__':
    unittest.main()
