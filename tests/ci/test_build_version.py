"""Keep the four-part version safe for PE metadata and distribution filenames."""
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'scripts'))
from build_version import build_version


class VersionTests(unittest.TestCase):
    def test_four_part_version_uses_the_pipeline_sequence(self):
        self.assertEqual(build_version('0.3.0', 101), '0.3.0.101')
        self.assertEqual(build_version('2.10.7', 0), '2.10.7.0')

    def test_unsafe_or_unrepresentable_versions_fail_before_publish(self):
        for base, number in [('1.2', 1), ('1.2.3.4', 1), ('../1.2.3', 1), ('1.2.3', -1), ('1.2.3', 65535), ('65535.0.0', 1)]:
            with self.subTest(base=base, number=number), self.assertRaises(ValueError):
                build_version(base, number)


if __name__ == '__main__':
    unittest.main()
