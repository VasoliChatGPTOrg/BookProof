"""Keep the generated icon assets and every theme's contact sheet identical to the manifest."""
import json
from pathlib import Path
import subprocess
import sys
import unittest

ROOT = Path(__file__).resolve().parents[2]
ICONS = ROOT / 'src/BookProof.App/Assets/Icons'
SHEETS = ROOT / 'docs/design/icons'
REVIEW_SIZES = (16, 20, 24)


class IconAssetTests(unittest.TestCase):
    def test_generated_assets_and_contact_sheets_match_the_manifest(self):
        result = subprocess.run([sys.executable, str(ROOT / 'scripts/generate_icons.py'), '--check'],
                                capture_output=True, text=True, cwd=ROOT)
        self.assertEqual(0, result.returncode, result.stderr)

    def test_every_theme_has_a_contact_sheet_with_each_icon_at_every_review_size(self):
        icons = json.loads((ICONS / 'icons.json').read_text())['icons']
        themes = json.loads((ICONS / 'themes.json').read_text())
        self.assertTrue({'light', 'dark', 'high-contrast-light', 'high-contrast-dark'} <= set(themes))
        for name in themes:
            sheet = (SHEETS / f'contact-sheet-{name}.svg').read_text()
            for size in REVIEW_SIZES:
                self.assertEqual(len(icons), sheet.count(f'scale({size / 24:.4f})'), f'{name} at {size} px')


if __name__ == '__main__':
    unittest.main()
