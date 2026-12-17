"""Keep the four-part version safe for PE metadata and distribution filenames."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ElementTree

ROOT = Path(__file__).resolve().parents[2]

MOBILE_PLATFORMS = ('-android', '-ios', '-maccatalyst')


def project_properties(path, name):
    return [element for element in ElementTree.parse(path).getroot().iter(name)]


class DisplayVersionTests(unittest.TestCase):
    def test_every_mobile_head_takes_its_display_version_from_the_build_version(self):
        heads = [path for path in sorted((ROOT / 'src').glob('*/*.csproj'))
                 if any(element.text and element.text.strip().endswith(MOBILE_PLATFORMS)
                        for element in project_properties(path, 'TargetFramework'))]
        self.assertGreaterEqual(len(heads), 2, 'The Android and iOS heads were not found')
        for head in heads:
            with self.subTest(head=head.name):
                self.assertEqual(project_properties(head, 'ApplicationDisplayVersion'), [],
                                 'A mobile head overrides the shared display version')

        shared = {element.get('Condition', '').replace(' ', ''): element.text
                  for element in project_properties(ROOT / 'Directory.Build.props', 'ApplicationDisplayVersion')}
        self.assertEqual(shared.get("'$(BuildVersion)'!=''"), '$(BuildVersion)')
        self.assertRegex(shared.get("'$(BuildVersion)'==''", ''), r'^\d+\.\d+\.\d+$')


if __name__ == '__main__':
    unittest.main()
