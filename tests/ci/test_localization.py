"""Keep every interface catalog translated into Serbian Latin with the same entries and placeholders."""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
CATALOGS = (ROOT / 'src/BookProof.App/Localization/UiText', ROOT / 'src/BookProof.Core/Localization/ErrorText')
SERBIAN_LATIN = 'sr-Latn'
PLACEHOLDER = re.compile(r'(?<!\{)\{(\d+)(?:[,:][^{}]*)?\}')
CYRILLIC = re.compile('[Ѐ-ӿ]')
SHORTCUT_TEXT = re.compile(r'\b(?:Ctrl|Cmd|Alt)\+\w|Ctrl/Cmd')
# Brand names, file names, formats and symbols that read the same in both languages.
MAXIMUM_UNCHANGED_SHARE = 0.12


def entries(path):
    return {item.attrib['name']: item.findtext('value') or '' for item in ET.parse(path).getroot().findall('data')}


class SerbianCatalogTests(unittest.TestCase):
    def test_every_entry_has_a_latin_translation_with_the_same_placeholders(self):
        for catalog in CATALOGS:
            english = entries(catalog.with_suffix('.resx'))
            serbian = entries(catalog.with_name(f'{catalog.name}.{SERBIAN_LATIN}.resx'))
            self.assertEqual(sorted(english), sorted(serbian), catalog.name)
            for key, value in english.items():
                translated = serbian[key]
                self.assertEqual(bool(value.strip()), bool(translated.strip()), key)
                self.assertEqual(sorted(PLACEHOLDER.findall(value)), sorted(PLACEHOLDER.findall(translated)), key)
                self.assertIsNone(CYRILLIC.search(translated), key)

    def test_serbian_catalogs_are_translated_rather_than_copied(self):
        for catalog in CATALOGS:
            english = entries(catalog.with_suffix('.resx'))
            serbian = entries(catalog.with_name(f'{catalog.name}.{SERBIAN_LATIN}.resx'))
            unchanged = [key for key, value in english.items() if serbian.get(key) == value]
            self.assertLessEqual(len(unchanged) / len(english), MAXIMUM_UNCHANGED_SHARE, unchanged[:20])

    def test_catalog_text_names_shortcuts_through_the_platform_convention(self):
        for catalog in CATALOGS:
            for path in (catalog.with_suffix('.resx'), catalog.with_name(f'{catalog.name}.{SERBIAN_LATIN}.resx')):
                for key, value in entries(path).items():
                    self.assertIsNone(SHORTCUT_TEXT.search(value), f'{path.name}: {key}')

    def test_control_names_and_protocol_values_stay_out_of_the_catalogs(self):
        for catalog in CATALOGS:
            for key, value in entries(catalog.with_suffix('.resx')).items():
                self.assertFalse(len(key) > 8 and value == key and re.fullmatch(r'(?:[A-Z][a-z]+){2,}', value), key)


if __name__ == '__main__':
    unittest.main()
