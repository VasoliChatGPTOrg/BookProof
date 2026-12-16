"""Keep the domain core independent of the desktop UI and native rendering stack."""
import json
from pathlib import Path
import re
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
        # #663: the binary composition substitutes the generator as a compiler
        # analyzer with no runtime or transitive package dependency.
        module_refs = project.findall('.//BookProofModuleReference')
        self.assertEqual(['BookProof.Module.Generators'], [reference.get('Include') for reference in module_refs])
        for reference in module_refs:
            self.assertTrue(reference.attrib['ProjectPath'].endswith('BookProof.Generators.csproj'))
            self.assertEqual(('Analyzer', 'false', 'analyzers', 'all'),
                             tuple(reference.get(key) for key in ('OutputItemType', 'ReferenceOutputAssembly', 'IncludeAssets', 'PrivateAssets')))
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
                for reference in (*project.findall('.//ProjectReference'), *project.findall('.//BookProofModuleReference')):
                    if reference.get('ProjectPath', reference.get('Include', '')).endswith('BookProof.Generators.csproj'):
                        references.append(path)
                        self.assertEqual('TargetFramework=netstandard2.0', reference.get('SetTargetFramework'), path)
                        self.assertEqual('true', reference.get('SkipGetTargetFrameworkProperties'), path)
        self.assertGreaterEqual(len(references), 4)

    def test_print_package_preserves_the_fork_dependency_versions(self):
        # #663: bundled fork assemblies must restore the same third-party
        # dependencies and their runtime assets as the fork's source graph.
        vendor = ET.parse(ROOT / 'external/PeachPDF/src/Directory.Packages.props')
        package = ET.parse(ROOT / 'src/BookProof.Print/BookProof.Print.csproj')
        dependencies = {item.get('Include'): item.get('Version') for item in package.iter('PackageReference')}
        self.assertEqual({'MimeKit.Core', 'PeachImage', 'System.Security.Cryptography.Pkcs'}, set(dependencies))
        for name, version in dependencies.items():
            expected = next(item.get('Version') for item in vendor.iter('PackageVersion') if item.get('Include') == name)
            self.assertEqual(expected, version, name)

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
        self.assertTrue((ROOT / 'src/BookProof.UI/Assets/Icons/BookProof.Icons.axaml').exists())

    def test_localization_accessors_are_generated_from_each_catalog_at_build_time(self):
        self.assertFalse(list((ROOT / 'src').rglob('*Text.g.cs')))
        for project, catalog, access in (('BookProof.App', 'UiText', 'internal'), ('BookProof.Core', 'ErrorText', 'public')):
            files = ET.parse(ROOT / 'src' / project / f'{project}.csproj').findall('.//AdditionalFiles')
            self.assertIn((f'Localization/{catalog}.resx', f'Vipl.{project}.Localization', access),
                          [(item.attrib['Include'], item.attrib.get('CatalogNamespace'), item.attrib.get('CatalogAccess')) for item in files])

    def test_style_classes_have_one_typed_owner_and_each_name_keeps_its_purpose(self):
        # TD-30 (#529): ParagraphFormattingDialog applied "studio-error", which no theme declares, so its validation
        # message lost the error role, and 26 other names styled and identified nothing. Code applies classes only through
        # StudioClasses; each member there has a theme selector, each marker a reader, each prefix completed selectors.
        # #677 and #649 (owner direction 2026-12-15): the owner file moved unchanged in role to the shared UI package,
        # where its members are public so that feature modules apply the same names; every assertion below is retained.
        owner = ROOT / 'src/BookProof.UI/Themes/StudioClasses.cs'
        declared = owner.read_text(encoding='utf-8')
        groups = {'styled': declared.split('public static class Markers')[0],
                  'markers': declared.split('public static class Markers')[1].split('public static class Prefixes')[0],
                  'prefixes': declared.split('public static class Prefixes')[1]}
        members = {group: dict(re.findall(r'public const string (\w+) = "([^"]+)";', text)) for group, text in groups.items()}
        selectors = set()
        for theme in (ROOT / 'src').rglob('*.axaml'):
            if not {'obj', 'bin'} & set(theme.parts):
                selectors |= set(re.findall(r'\.([a-z][a-z0-9-]*)', theme.read_text(encoding='utf-8')))
        code = {}
        for source in (ROOT / 'src').rglob('*.cs'):
            if source != owner and not {'obj', 'bin'} & set(source.parts):
                code[source] = source.read_text(encoding='utf-8')
        tests = ''.join(source.read_text(encoding='utf-8') for source in (ROOT / 'tests').rglob('*.cs')
                        if not {'obj', 'bin'} & set(source.parts))
        literal = re.compile(r'"studio-[a-z0-9-]*"|Classes\s*(?:\.(?:Add|Set|Remove|Contains)\(\s*|=\s*\{\s*)"[^"]*"')
        stray = [f'{source.relative_to(ROOT)}: {match.group(0)}' for source, text in code.items() for match in literal.finditer(text)]
        self.assertEqual([], stray, 'Apply style classes through StudioClasses')
        # Text and ChromeText once completed a role with studio-; a bare role such as "strong" left behind by that change
        # names no selector, so the floating document title lost its weight and the status counts their color (TD-30).
        role = re.compile(r'(?<![.\w])(?:Chrome)?Text\(\s*[^()]*?,\s*"[^"]*"\s*\)')
        bare = [f'{source.relative_to(ROOT)}: {match.group(0)}' for source, text in code.items()
                if {'BookProof.App', 'BookProof.UI'} & set(source.parts) for match in role.finditer(text)]
        self.assertEqual([], bare, 'Pass the full StudioClasses member to Text and ChromeText')
        everything = ''.join(code.values())
        for group, prefix in (('styled', 'StudioClasses.'), ('markers', 'StudioClasses.Markers.'), ('prefixes', 'StudioClasses.Prefixes.')):
            unused = [member for member in members[group] if not re.search(re.escape(prefix + member) + r'\b', everything)]
            self.assertEqual([], unused, f'StudioClasses {group} members that no code applies')
        self.assertEqual([], [name for name in members['styled'].values() if name not in selectors], 'Classes without a theme selector')
        self.assertEqual([], [name for name in members['markers'].values() if name in selectors], 'Markers that a theme styles')
        unread = [member for member, name in members['markers'].items()
                  if f'"{name}"' not in tests and f'Markers.{member}' not in tests
                  and not re.search(r'Classes\.Contains\(\s*StudioClasses\.Markers\.' + member + r'\b', everything)]
        self.assertEqual([], unread, 'Markers that neither a GUI test nor application behavior reads')
        self.assertEqual([], [name for name in members['prefixes'].values() if not any(selector.startswith(name) for selector in selectors)],
                         'Prefixes without completed selectors')
        self.assertIn('studio-file-error', members['styled'].values())


    def test_reference_commands_leave_dialog_creation_to_the_module(self):
        # MOD-16 (#659) keeps native dialogs and the CSL file picker in the optional References contribution.
        app = ROOT / 'src/BookProof.App'
        commands = [*sorted((app / 'Studio/References').glob('*.cs')),
                    *sorted((app / 'Studio/Structure').glob('StudioWindow.Citation*.cs')),
                    app / 'Studio/Structure/StudioWindow.ReferenceImport.cs',
                    app / 'Studio/Structure/StudioWindow.ZoteroConnection.cs']
        for path in commands:
            with self.subTest(source=path.name):
                source = path.read_text(encoding='utf-8')
                self.assertNotIn('using Vipl.BookProof.App.Dialogs.References;', source)
                self.assertNotRegex(source, r'\bnew\s+\w+Dialog\s*\(')
                self.assertNotIn('.ShowDialog<', source)

    def test_source_command_workflows_have_one_owner_and_completion_its_own_slot(self):
        # TD-80 (proposed in #527, docs/design/ARCHITECTURE-AUDIT-527.md): typing completion took its ticket from the slot
        # of the source-changing command workflows, so a keystroke cancelled a command's worker phase. The commands share
        # one SourceCommandWorkflows (newest wins); completion and other background work keep their own LatestOperation.
        studio = ROOT / 'src/BookProof.App/Studio'
        sources = {source: source.read_text(encoding='utf-8') for source in studio.rglob('*.cs')}
        owners = [f'{source.relative_to(ROOT)}: {match.group(0)}' for source, text in sources.items()
                  for match in re.finditer(r'\bSourceCommandWorkflows\s+_\w+\s*=', text)]
        self.assertEqual(['src/BookProof.App/Studio/Editing/StudioWindow.SourceEditing.cs: SourceCommandWorkflows _sourceEdits ='], owners)
        editing = sources[studio / 'Editing/StudioWindow.SourceEditing.cs']
        completion = [line.strip() for line in editing.splitlines()
                      if '_sourceEdits' in line and ('Completion' in line or 'CompleteSource' in line)]
        self.assertEqual([], completion, 'Completion must not supersede source-changing command workflows')
        # #654. The presenter receives the dedicated slot for both explicit requests and typing.
        self.assertIn('SourceCompletionPresenter Completion => field ??= new( SourceHost, _sourceCompletion )', editing)
        self.assertIn('Completion.CompleteSourceAsync', editing)
        presenter = ROOT / 'src/BookProof.SourceEditing/Completion/SourceCompletionPresenter.cs'
        source = presenter.read_text(encoding='utf-8')
        self.assertIn('LatestOperation requests', source)
        self.assertIn('CompleteSourceAsync() => requests.RunAsync(', source)
        self.assertIn('TypingCompletionTask = requests.RunAsync(', source)
        self.assertNotIn('SourceCommandWorkflows', source)

if __name__ == '__main__':
    unittest.main()
