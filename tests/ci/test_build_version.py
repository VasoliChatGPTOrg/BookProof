"""Keep the four-part version safe for PE metadata and distribution filenames."""
from pathlib import Path
import sys
import unittest
import xml.etree.ElementTree as ElementTree

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from build_version import build_version

MOBILE_PLATFORMS = ('-android', '-ios', '-maccatalyst')


def project_properties(path, name):
    return [element for element in ElementTree.parse(path).getroot().iter(name)]


class VersionTests(unittest.TestCase):
    def test_four_part_version_uses_the_pipeline_sequence(self):
        self.assertEqual(build_version('0.3.0', 101), '0.3.0.101')
        self.assertEqual(build_version('2.10.7', 0), '2.10.7.0')

    def test_unsafe_or_unrepresentable_versions_fail_before_publish(self):
        for base, number in [('1.2', 1), ('1.2.3.4', 1), ('../1.2.3', 1), ('1.2.3', -1), ('1.2.3', 65535), ('65535.0.0', 1)]:
            with self.subTest(base=base, number=number), self.assertRaises(ValueError):
                build_version(base, number)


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
