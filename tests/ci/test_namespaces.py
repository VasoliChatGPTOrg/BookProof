"""Every first-party project and namespace starts with the owner's prefix; product and assembly names do not."""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PREFIX = 'Vipl.'
FIRST_PARTY = ('src', 'tests', 'tools')
GENERATED = {'obj', 'bin'}
NAMESPACE = re.compile(r'^[ \t]*namespace[ \t]+([\w.]+)', re.MULTILINE)
TYPE = re.compile(r'^(?:(?:public|internal|file|static|sealed|abstract|partial|readonly|ref)[ \t]+)*(?:class|record|struct|enum|interface)\b', re.MULTILINE)
# A statement at the start of a line outside any type: such a file is a top-level program and stays global.
TOP_LEVEL_STATEMENT = re.compile(r'^(?:return\b|await\b|if[ \t]*\(|var[ \t]|[A-Za-z_][\w.]*[ \t]*\()', re.MULTILINE)
XAML_MAPPING = re.compile(r'(?:x:Class="|using:|clr-namespace:)(BookProof[\w.]*)')
PROPERTY = re.compile(r'\$\((\w+)\)')


def first_party(pattern):
    for folder in FIRST_PARTY:
        for path in (ROOT / folder).rglob(pattern):
            if not GENERATED & set(path.parts):
                yield path


class NamespaceTests(unittest.TestCase):
    def test_every_project_has_a_prefixed_root_namespace_and_keeps_its_assembly_name(self):
        shared = ET.parse(ROOT / 'Directory.Build.props').find('.//RootNamespace')
        self.assertIsNotNone(shared, 'Directory.Build.props must set the default RootNamespace')
        self.assertEqual('Vipl.$(MSBuildProjectName)', shared.text)
        for project in first_party('*.csproj'):
            root = ET.parse(project)
            own = root.find('.//RootNamespace')
            effective = (own if own is not None else shared).text.replace('$(MSBuildProjectName)', project.stem)
            self.assertFalse(PROPERTY.search(effective), f'{project.name}: unresolved RootNamespace {effective}')
            self.assertTrue(effective.startswith(PREFIX), f'{project.name}: RootNamespace {effective}')
            self.assertFalse(effective.startswith(PREFIX + PREFIX), f'{project.name}: doubled prefix in {effective}')
            assembly = root.find('.//AssemblyName')
            name = assembly.text if assembly is not None else project.stem
            self.assertFalse(name.startswith(PREFIX), f'{project.name}: assembly names are not renamed ({name})')
            for item in root.findall('.//AdditionalFiles'):
                if 'CatalogNamespace' in item.attrib:
                    self.assertTrue(item.attrib['CatalogNamespace'].startswith(PREFIX), f'{project.name}: {item.attrib["CatalogNamespace"]}')

    def test_every_declared_namespace_is_prefixed_and_only_programs_stay_global(self):
        for source in first_party('*.cs'):
            text = source.read_text(encoding='utf-8-sig')
            # Namespaces written inside string literals are fixture text for the generators, not declarations.
            declared = [name for name in NAMESPACE.findall(text) if name.startswith(('BookProof', 'Vipl'))]
            for name in declared:
                self.assertTrue(name.startswith(PREFIX), f'{source.relative_to(ROOT)}: namespace {name}')
            if declared or not TYPE.search(text):
                continue
            self.assertTrue(TOP_LEVEL_STATEMENT.search(text), f'{source.relative_to(ROOT)}: declares types in the global namespace')

    def test_xaml_and_generators_name_only_prefixed_namespaces(self):
        for markup in first_party('*.axaml'):
            for name in XAML_MAPPING.findall(markup.read_text(encoding='utf-8-sig')):
                self.fail(f'{markup.relative_to(ROOT)}: {name} lacks the {PREFIX} prefix')
        stale = re.compile(r'(?<![\w./\\-])BookProof\.(?:Core|App|Generators|SingleView|Browser|Android|iOS)\.[A-Z]')
        for source in first_party('*.cs'):
            for line in source.read_text(encoding='utf-8-sig').splitlines():
                if 'InternalsVisibleTo' in line:
                    continue
                self.assertFalse(stale.search(line), f'{source.relative_to(ROOT)}: {line.strip()[:120]}')


if __name__ == '__main__':
    unittest.main()
