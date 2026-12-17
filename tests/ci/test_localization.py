"""Keep every interface catalog translated into Serbian Latin, Serbian Cyrillic and any further culture with the same entries and placeholders."""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
# #653 and #659: also check the generated UI accessors of the optional feature packages.
CATALOGS = (ROOT / 'src/BookProof.App/Localization/UiText', ROOT / 'src/BookProof.Core/Localization/ErrorText',
            ROOT / 'src/BookProof.Modules/Localization/ModuleText', ROOT / 'src/BookProof.Lexicon/Localization/DictionaryUiText',
            ROOT / 'src/BookProof.Lexicon/Localization/StarDictText',
            ROOT / 'src/BookProof.References/ReferenceUiText', ROOT / 'src/BookProof.Zotero/ZoteroUiText',
            ROOT / 'src/BookProof.Formatting/Localization/FormattingText', ROOT / 'src/BookProof.UI/Localization/ControlsText',
            ROOT / 'src/BookProof.Print/Localization/PrintText', ROOT / 'src/BookProof.SourceEditing/Localization/SourceEditingText',
            ROOT / 'src/BookProof.Automation/Localization/AutomationText',
            ROOT / 'src/BookProof.Proofing/Localization/ProofingText',
            ROOT / 'src/BookProof.Preparation/Localization/PreparationText',
            ROOT / 'src/BookProof.PrintModel/Localization/PrintModelText',
            ROOT / 'src/BookProof.EpubStructure/Localization/EpubStructureText',
            ROOT / 'src/BookProof.RichContent/Localization/RichContentText',
            ROOT / 'src/BookProof.Reading/Localization/ReadingText',
            ROOT / 'src/BookProof.PrintSetup/Localization/PrintSetupText',
            ROOT / 'src/BookProof.Publishing/Localization/PublishingText',
            ROOT / 'src/BookProof.Shell/Localization/ShellText',
            ROOT / 'src/BookProof.DocumentSurfaces/Localization/DocumentSurfacesText',
            ROOT / 'src/BookProof.PdfEvidence/Localization/PdfEvidenceText',
            ROOT / 'src/BookProof.Review/Localization/ReviewText',
            ROOT / 'src/BookProof.Findings/Localization/FindingsText',
            ROOT / 'src/BookProof.Navigation/Localization/NavigationText')
# #649. The application's catalog, the catalog of the shared controls and the catalogs of the modules that own their
# interface text. The host resolves a key that a command table or a ribbon names in the first of them that has it
# (UiText.Lookup); the validation ribbon names Cancel, which the shared dialog base owns since #677.
APPLICATION_CATALOG = ROOT / 'src/BookProof.App/Localization/UiText'
MODULE_CATALOGS = (ROOT / 'src/BookProof.UI/Localization/ControlsText', ROOT / 'src/BookProof.Formatting/Localization/FormattingText',
                   ROOT / 'src/BookProof.Automation/Localization/AutomationText',
                   ROOT / 'src/BookProof.Proofing/Localization/ProofingText',
                   ROOT / 'src/BookProof.EpubStructure/Localization/EpubStructureText',
                   ROOT / 'src/BookProof.RichContent/Localization/RichContentText',
                   ROOT / 'src/BookProof.Reading/Localization/ReadingText',
                   ROOT / 'src/BookProof.PrintSetup/Localization/PrintSetupText',
                   ROOT / 'src/BookProof.Publishing/Localization/PublishingText',
                   ROOT / 'src/BookProof.Shell/Localization/ShellText',
                   ROOT / 'src/BookProof.SourceEditing/Localization/SourceEditingText',
                   ROOT / 'src/BookProof.DocumentSurfaces/Localization/DocumentSurfacesText',
                   ROOT / 'src/BookProof.PdfEvidence/Localization/PdfEvidenceText',
                   ROOT / 'src/BookProof.Review/Localization/ReviewText',
                   ROOT / 'src/BookProof.Findings/Localization/FindingsText',
                   ROOT / 'src/BookProof.Navigation/Localization/NavigationText')
SERBIAN_LATIN = 'sr-Latn'
SERBIAN_CYRILLIC = 'sr-Cyrl'
# Issue #521: a language's name is shown in its own script in every interface language, so the Serbian Latin catalog writes
# the Serbian Cyrillic autonym in Cyrillic letters.
AUTONYMS = {'SerbianCyrillicLanguageName'}
GENERATED_HEADER = '<!-- Generated from '
PLACEHOLDER = re.compile(r'(?<!\{)\{(\d+)(?:[,:][^{}]*)?\}')
# #626. The rest of a .NET format item after its opening brace: index, alignment and a format without braces.
FORMAT_ITEM = re.compile(r'(\d+) *(?:, *-?\d+ *)?(?::[^{}]*)?\}')
CYRILLIC = re.compile('[Ѐ-ӿ]')
SHORTCUT_TEXT = re.compile(r'\b(?:Ctrl|Cmd|Alt)\+\w|Ctrl/Cmd')
# Brand names, file names, formats and symbols that read the same in both languages.
MAXIMUM_UNCHANGED_SHARE = 0.12
IDENTIFIER = re.compile(r'[A-Za-z_][A-Za-z0-9_]*')
CODE_ROOTS = ('src', 'tests', 'scripts', 'tools')
CODE_SUFFIXES = {'.cs', '.axaml', '.py', '.sh', '.ps1', '.json'}
BUILD_OUTPUT = {'bin', 'obj', '__pycache__'}


def entries(path):
    return {item.attrib['name']: item.findtext('value') or '' for item in ET.parse(path).getroot().findall('data')}


def satellites(catalog):
    """#521. Every translated catalog of any culture, so a new locale is checked without a list of its own."""
    return sorted(catalog.parent.glob(f'{catalog.name}.*.resx'))


def satellite_culture(catalog, path):
    """The culture name of a satellite catalog: Catalog.sr-Latn.resx gives sr-Latn."""
    return path.name.removeprefix(f'{catalog.name}.').removesuffix('.resx')


def satellite_cultures():
    """#521. Each culture that any catalog ships, with the catalogs that ship it."""
    cultures = {}
    for catalog in CATALOGS:
        for path in satellites(catalog):
            cultures.setdefault(satellite_culture(catalog, path), set()).add(catalog)
    return cultures


def is_generated(path):
    return GENERATED_HEADER in path.read_text(encoding='utf-8')[:300]


def composite_format_items(text):
    """#626. The argument indices of a .NET composite format, or ValueError where CompositeFormat.Parse throws.

    Follows the .NET parser: doubled braces are literal, an item is an ASCII index, optional spaces, an optional
    alignment and an optional format that ends at the first closing brace and may not open another one.
    """
    indices = []
    position = 0
    while position < len(text):
        brace = text[position]
        position += 1
        if brace not in '{}':
            continue
        if text[position:position + 1] == brace:
            position += 1
            continue
        if brace == '}':
            raise ValueError(f'unescaped closing brace at offset {position - 1}')
        item = FORMAT_ITEM.match(text, position)
        if item is None:
            raise ValueError(f'malformed format item at offset {position - 1}')
        indices.append(int(item[1]))
        position = item.end()
    return sorted(indices)


def interface_keys():
    """#649. Every key the host can resolve by name: its own entries and those of the module catalogs."""
    return set().union(*(entries(catalog.with_suffix('.resx')) for catalog in (APPLICATION_CATALOG, *MODULE_CATALOGS)))


def accessor_references(catalog):
    """Keys read through the catalog's generated accessors: Catalog.Key anywhere in code, bare names inside the catalog class."""
    catalogs = {path for entry in CATALOGS for path in entry.parent.glob(f'{entry.name}*.resx')}
    qualified = re.compile(rf'\b{catalog.name}\.([A-Za-z_][A-Za-z0-9_]*)')
    names = set(IDENTIFIER.findall(catalog.with_suffix('.cs').read_text(encoding='utf-8')))
    for root in CODE_ROOTS:
        for path in (ROOT / root).rglob('*'):
            if path.suffix in CODE_SUFFIXES and path not in catalogs and not BUILD_OUTPUT & set(path.parts):
                names.update(qualified.findall(path.read_text(encoding='utf-8', errors='replace')))
    return names


def dictionary_error_keys():
    """#653. The dictionary loader resolves its file errors directly by name."""
    source = ROOT / 'src/BookProof.Lexicon/StarDictDictionary.cs'
    return set(re.findall(r'\bStarDictText\.Message\( "(\w+)"', source.read_text(encoding='utf-8')))


def inspection_rule_keys():
    """InspectionRow composes each rule caption as "InspectionRule" + the InspectionRule member."""
    source = (ROOT / 'src/BookProof.Core/Review/Inspection/InspectionRow.cs').read_text(encoding='utf-8')
    body = re.search(r'enum InspectionRule\s*\{(?P<members>[^}]*)\}', source)['members']
    return {'InspectionRule' + member for member in IDENTIFIER.findall(re.sub(r'//[^\n]*', '', body))}


def launcher_placeholder_keys():
    """The macOS launcher substitutes @Key_language@ placeholders from the catalogs while packaging."""
    launcher = (ROOT / 'scripts/packaging/macos-launcher.sh').read_text(encoding='utf-8')
    return set(re.findall(r'@([A-Za-z][A-Za-z0-9]*)_[a-z]+@', launcher))


def packaged_message_keys():
    """Packaging copies the macOS launch messages, including the readme text, from the catalogs by the names it lists."""
    package = (ROOT / 'scripts/package.py').read_text(encoding='utf-8')
    listed = re.search(r'MAC_LAUNCH_MESSAGES = \((?P<names>[^)]*)\)', package)['names']
    return set(re.findall(r'"([A-Za-z][A-Za-z0-9]*)"', listed))


def print_setting_keys():
    """PrintSettingText composes a setting's label, help, choices and category from the embedded setting table."""
    import json
    table = json.loads((ROOT / 'src/BookProof.PrintModel/PrintSettings.json').read_text(encoding='utf-8'))
    source = (ROOT / 'src/BookProof.PrintModel/PrintSettings.cs').read_text(encoding='utf-8')
    categories = re.search(r'enum PrintSettingCategory\s*\{(?P<members>[^}]*)\}', source)['members']
    keys = {'PrintSettingsCategory' + member for member in IDENTIFIER.findall(categories)}
    for row in table:
        name = 'PrintSetting' + row['key'][:1].upper() + row['key'][1:]
        keys.add(name)
        if row.get('help'):
            keys.add(name + 'Help')
        if not row.get('choicesAreNames'):
            keys.update('PrintChoice' + ''.join(part[:1].upper() + part[1:] for part in choice.split('-')) for choice in row.get('choices', ()))
    return keys


def workspace_ribbon_keys():
    """#647 and #477. Workspace factories use the host catalog, resolved when the current view is built."""
    # #647 (a7a19cfd). The layout picker and the active header resolve the same ordered table.
    # #647 and #651. The picker and Shell use one definition from Ribbon.Contracts.
    layout = (ROOT / 'src/BookProof.Ribbon.Contracts/Workspaces/WorkspaceLayoutChoice.cs').read_text(encoding='utf-8')
    keys = set(re.findall(r'new\( (?:Edit|"layout-[a-z-]+"), "(\w+)"', layout))
    # #647 and #477. RibbonTools reads the group key first and the button caption
    # second. Pairs are two (command, caption key, glyph) tuples.
    sources = ROOT / 'src'
    for path in (*sources.glob('BookProof.Workspaces.*/*Ribbon.cs'), *sources.glob('BookProof.Ribbon/*Ribbon*.cs'),
                 *sources.glob('BookProof.Ribbon/Pages/*Ribbon.cs'),
                 sources / 'BookProof.Ribbon/Workspaces/WorkspaceLayoutPicker.cs'):
        text = path.read_text(encoding='utf-8')
        keys.update(re.findall(r'\btext\( "([A-Za-z][A-Za-z0-9_]*)" \)', text))
        if 'new RibbonTools(' not in text:
            continue
        keys.update(re.findall(r'\btools\.Group\( "(\w+)"', text))
        keys.update(re.findall(r'\btools\.(?:Small|Large|Icon)\( [^,]+, "(\w+)"', text))
        for pair in re.findall(r'\btools\.Pair\( (\( [^()]+ \),\s*\( [^()]+ \)) \)', text):
            keys.update(re.findall(r'\( [^,]+, "(\w+)",', pair))
    # #442 and #647. Print builds group and tab names from the actual placements in
    # 5d4d26fc and the workspace's mapping, including Typography to Typesetting.
    layouts = (ROOT / 'src/BookProof.PrintModel/PrintRibbons.cs').read_text(encoding='utf-8')
    ribbon = (ROOT / 'src/BookProof.Workspaces.Print/PrintRibbon.cs').read_text(encoding='utf-8')
    keys.update('PrintGroup' + group for group in re.findall(r'\bSection\( PrintRibbonSection\.(\w+)', layouts))
    keys.update('PrintTab' + tab for tab in re.findall(r'=> StudioRibbonTab\.(\w+)', ribbon))
    return keys


def module_command_keys(owner, catalog=None):
    """#646 and #477. Module tables supply titles, with optional icons, and resolve messages through the active host."""
    source = (ROOT / 'src' / owner).read_text(encoding='utf-8')
    # #649. A module that owns its catalog names an entry as nameof( Catalog.Key ) in a table and reads it as Catalog.Key.
    titles = re.findall(r'^\s*\( \w+, (?:"|nameof\( \w+\.)(\w+)(?:"| \))(?:, "[a-z0-9-]+")? \)', source, re.MULTILINE)
    owned = re.findall(rf'\b{catalog}\.([A-Z]\w+)\b', source) if catalog else []
    # #651. File command rules use the same runtime lookup with a compile-time checked catalog key.
    lookups = re.findall(r'\btext\( (?:"|nameof\( \w+Text\.)(\w+)(?:"| \)) \)', source)
    return set(titles) | set(lookups) | set(owned)


def reference_source_keys():
    """#646 and #433. Compare contributes titles, refusals and status."""
    return module_command_keys('BookProof.Workspaces.Compare/ReferenceSourceCommands.cs')


def automation_keys():
    """#646 and #598. Plan commands remain available independently of their ribbon."""
    return module_command_keys('BookProof.Automation/AutomationCommands.cs')


def validation_run_keys():
    """#646 and #470. Both run controls resolve titles and current availability through the host."""
    return module_command_keys('BookProof.Findings/Navigation/ValidationRunCommands.cs')


def pdf_command_keys():
    """#646 and #477. The host translates the evidence titles and the scan's write and selection guards."""
    return module_command_keys('BookProof.PdfEvidence/PdfCommands.cs') | module_command_keys('BookProof.PdfEvidence/PdfEvidenceSession.cs')


def change_queue_keys():
    """#646 and #477. Resolve navigation labels, boundaries and decisions in the active UI language."""
    return module_command_keys('BookProof.Review/ChangeQueueCommands.cs')


def reference_binding_keys():
    return module_command_keys('BookProof.References/ReferenceCommandBindings.cs')


def typography_command_keys():
    return module_command_keys('BookProof.Formatting/TypographyCommands.cs', 'FormattingText')


def inline_formatting_keys():
    return module_command_keys('BookProof.Formatting/InlineFormattingCommands.cs', 'FormattingText')


def draft_command_keys():
    return module_command_keys('BookProof.Shell/DraftCommands.cs')


def project_file_keys():
    """#646 and #477. Project actions and file busy states are resolved by the active language."""
    # #681. The palette report entry follows the format commands into Findings.
    return (module_command_keys('BookProof.Shell/Projects/ProjectFileCommands.cs') | module_command_keys('BookProof.Shell/Projects/FileCommandRules.cs')
            | module_command_keys('BookProof.Findings/Reports/ValidationReportCommands.cs'))


def panel_command_keys():
    """#646 and #477. Titles come from both the default focus groups and panel layout actions."""
    keys = set()
    for table in ('PanelFocusCommands', 'PanelLayoutCommands'):
        owner = f'BookProof.Shell/{table}.cs'
        source = (ROOT / 'src' / owner).read_text(encoding='utf-8')
        keys.update(re.findall(r'new\( (?:\w+|"focus-[a-z-]+"), "(\w+)"', source))
        keys.update(module_command_keys(owner))
    return keys


def layout_command_keys():
    """#646 and #477. Workspace presets and modes have translated labels independent of the gallery."""
    return module_command_keys('BookProof.Shell/LayoutCommands.cs')


def comparison_tool_keys():
    """#646 and #477. Comparison reports and settings share translated command titles and guards."""
    return module_command_keys('BookProof.Review/ComparisonTools.cs')


def comparison_setting_keys():
    """#646 and #477. Compare settings require an original and a revision regardless of workspace."""
    return module_command_keys('BookProof.Review/ComparisonCommands.cs')


def review_decision_keys():
    """#646 and #477. Both command titles and pending approval refusals follow the current culture."""
    return module_command_keys('BookProof.Review/ReviewCommands.cs') | module_command_keys('BookProof.Review/ReviewSession.cs')


def synchronization_keys():
    """#646 and #477. Include short menu captions and pane availability diagnostics in every language."""
    folder = 'BookProof.Synchronization/'
    options = (ROOT / 'src' / folder / 'SyncCommands.cs').read_text(encoding='utf-8')
    labels = set(re.findall(r'^\s*new\( \w+, "(\w+)", Sync', options, re.MULTILINE))
    return labels | module_command_keys(folder + 'SyncCommands.cs') | module_command_keys(folder + 'SynchronizationSession.cs')


def epub_file_command_keys():
    """#646 and #477. Keep the section break and six file actions in all three catalogs."""
    return module_command_keys('BookProof.EpubStructure/EpubFileCommands.cs')


def flow_command_keys():
    return module_command_keys('BookProof.DocumentSurfaces/DocumentFlowCommands.cs')


def document_view_keys():
    return module_command_keys('BookProof.DocumentSurfaces/DocumentViewCommands.cs')


def document_tab_keys():
    """#646, #477 and #577. Include pinning and navigation in the same three catalogs."""
    return module_command_keys('BookProof.DocumentSurfaces/DocumentTabCommands.cs')


def source_language_keys():
    return module_command_keys('BookProof.SourceEditing/SourceLanguageCommands.cs')


def source_completion_keys():
    return module_command_keys('BookProof.SourceEditing/SourceCompletionCommands.cs')


def source_transform_keys():
    return module_command_keys('BookProof.SourceEditing/SourceTransformCommands.cs')


def source_command_keys():
    """#646 and #477. The host resolves source titles and live session refusals in the current locale."""
    owner = 'BookProof.SourceEditing/SourceCommands.cs'
    source = (ROOT / 'src' / owner).read_text(encoding='utf-8')
    titles = re.findall(r'^\s*new\( "[a-z-]+", SourceAction\.\w+, "(\w+)",', source, re.MULTILINE)
    return set(titles) | module_command_keys(owner) | module_command_keys('BookProof.SourceEditing/SourceEditingSession.cs')


def workspace_command_keys():
    """#646, #647 and #477. The workspace picker and router share the same localized refusal."""
    return module_command_keys('BookProof.Shell/Sessions/ShellSession.cs')


def apparatus_command_keys():
    return module_command_keys('BookProof.RichContent/ApparatusCommands.cs')


def marker_command_keys():
    return module_command_keys('BookProof.RichContent/MarkerCommands.cs')


def contents_command_keys():
    return module_command_keys('BookProof.EpubStructure/ContentsCommands.cs')


def package_command_keys():
    return module_command_keys('BookProof.EpubStructure/PackageCommands.cs')


def object_command_keys():
    return module_command_keys('BookProof.RichContent/LinkCommands.cs') | module_command_keys('BookProof.RichContent/ImageCommands.cs')


def style_command_keys():
    return module_command_keys('BookProof.Formatting/StyleCommands.cs', 'FormattingText')


def list_command_keys():
    """#646. Palette and editing buttons use the same four paragraph titles from c6cc7615."""
    return module_command_keys('BookProof.RichContent/ListCommands.cs')


def table_command_keys():
    """#646 and #471. The dialog and palette use the title key on the same operation."""
    owner = 'BookProof.RichContent/TableCommands.cs'
    source = (ROOT / 'src' / owner).read_text(encoding='utf-8')
    # #649. RichContent owns the captions, so the table names each as nameof( RichContentText.Key ).
    titles = re.findall(r'^\s*new\( "[a-z-]+", TableOperation\.\w+, nameof\( RichContentText\.(\w+) \) \)', source, re.MULTILINE)
    return set(titles) | module_command_keys(owner)


def proofing_command_keys():
    """#646 and #602. Command text follows the current host locale in all workspaces."""
    return module_command_keys('BookProof.Proofing/ProofingCommands.cs') | module_command_keys('BookProof.Proofing/ProofingSession.cs')


def proofing_correction_keys():
    return module_command_keys('BookProof.Proofing/ProofingCorrectionCommands.cs')


def proofing_scan_keys():
    return module_command_keys('BookProof.Proofing/ProofingScanCommands.cs') | module_command_keys('BookProof.Proofing/ProofingSession.cs')


def proofing_settings_keys():
    """#646 and #289. Share revision availability across navigation and settings."""
    return module_command_keys('BookProof.Proofing/ProofingSettingsCommands.cs') | module_command_keys('BookProof.Proofing/ProofingSession.cs')


def reading_command_keys():
    """#646, #437 and #438. Each reading tool supplies its reason to the common view check."""
    keys = module_command_keys('BookProof.Reading/ReadingAvailability.cs')
    for group in ('Bookmark', 'Annotation', 'AnnotationDisplay', 'ReadingNavigation', 'SourcePage'):
        owner = f'BookProof.Reading/{group}Commands.cs'
        keys.update(module_command_keys(owner))
        source = (ROOT / 'src' / owner).read_text(encoding='utf-8')
        keys.update(re.findall(r'\b_availability\.Require\( [^;]+?, "(\w+)" \)', source))
    return keys


def severity_keys():
    """#646, #470 and #477. Severity titles are looked up while composing the command palette."""
    source = (ROOT / 'src/BookProof.Findings/ProblemFilterCommands.cs').read_text(encoding='utf-8')
    return set(re.findall(r'^\s*\( "[a-z0-9-]+", [\w.]+, "(\w+)",', source, re.MULTILINE))


def book_search_keys():
    """#647 and #477. Read both simple labels and formatted messages supplied through SearchText."""
    source = ROOT / 'src/BookProof.Navigation'
    return {key for path in source.glob('*.cs')
            for key in re.findall(r'\btext\( "(\w+)"(?:,| \))', path.read_text(encoding='utf-8'))}


# #646 and #649. A table names a runtime key, and each edition resolves it in the installed UI catalogs.
# Keep the same discovery rules when a title moves from App into an owning module.
COMMAND_TABLES = {
    'BookProof.DocumentSurfaces/DocumentPaneCommands.cs': {
        'SplitRight', 'SplitDown', 'CloseSecondView', 'FloatDocument', 'RedockDocument'},
    'BookProof.DocumentSurfaces/InkCommands.cs': {
        'InkPenCommandTitle', 'InkPencilCommandTitle', 'InkMarkerCommandTitle', 'InkEraserCommandTitle'},
    'BookProof.Formatting/FontCommands.cs': {
        'RibbonIncreaseFontSize', 'RibbonDecreaseFontSize', 'RibbonSmallCaps'},
    'BookProof.Navigation/BookNavigationCommands.cs': {
        'ContentsBack', 'ContentsForward', 'RibbonNextNote', 'RibbonPreviousNote', 'ShowBookContents', 'RibbonShowNotes'},
    'BookProof.Shell/Projects/ProjectLifecycleCommands.cs': {
        'NewProject', 'CloseProject', 'SaveProjectAs', 'RevertProject', 'ProjectProperties'},
}


def command_table_keys():
    return set().union(*(module_command_keys(owner) for owner in COMMAND_TABLES))


INTERFACE_RULES = (
    workspace_ribbon_keys, command_table_keys, reference_source_keys, automation_keys, severity_keys,
    validation_run_keys, book_search_keys, reading_command_keys, proofing_correction_keys, proofing_scan_keys,
    proofing_command_keys, proofing_settings_keys, table_command_keys, list_command_keys, workspace_command_keys,
    source_completion_keys, source_language_keys, source_transform_keys, source_command_keys, flow_command_keys,
    document_view_keys, document_tab_keys, pdf_command_keys, epub_file_command_keys, synchronization_keys,
    review_decision_keys, comparison_setting_keys, change_queue_keys, comparison_tool_keys, layout_command_keys,
    panel_command_keys, typography_command_keys, inline_formatting_keys, apparatus_command_keys, marker_command_keys,
    contents_command_keys, package_command_keys, object_command_keys, style_command_keys, reference_binding_keys,
    draft_command_keys, project_file_keys,
)
DYNAMIC_KEY_RULES = {
    'ErrorText': (inspection_rule_keys,),
    'StarDictText': (dictionary_error_keys,),
    'PrintSetupText': (print_setting_keys,),
    'UiText': (launcher_placeholder_keys, packaged_message_keys),
}


class SerbianCatalogTests(unittest.TestCase):
    def test_extracted_command_tables_keep_their_original_titles(self):
        # #646, #651, #654 and #655. A moved table must keep every localized title reachable in Full.
        available = interface_keys()
        for owner, expected in COMMAND_TABLES.items():
            with self.subTest(owner=owner):
                keys = module_command_keys(owner)
                self.assertEqual(expected, keys)
                self.assertEqual(set(), keys - available)

    def test_pdf_commands_include_scan_and_confirmation_guards(self):
        # #646, #477 and #318. Include the late file-write refusal in addition to the 16 palette titles.
        keys = pdf_command_keys()
        titles = {
            'TogglePDFNightColorsDisplayOnly', 'ToggleManualVerificationOfSelectedChangeAgainstPDF', 'SetPDFReferenceRectangle',
            'ClearPDFReferenceRectangle', 'RibbonRemoveScannedPdf', 'PreviousPDFPage',
            'NextPDFPage', 'FitPDFWidth', 'FitPDFPage',
            'ContinuousPdfView', 'ZoomInPDF', 'ZoomOutPDF',
            'RenderThisPDFPageAgain', 'CalibratePDFPageAnchor', 'RemovePDFPageAnchor',
            'ResetPDFPageAnchors'}
        self.assertTrue(titles <= keys)
        self.assertTrue({'WaitForTheFileWriteBeforeReplacingTheSource', 'PdfRegionNeedsSinglePage',
                         'OpenAnOriginalPDFFirst', 'NoExplicitAnchorsToReset'} <= keys)
        # #657. The scan presenter owns its controls' labels, which the shared command catalog also resolves.
        self.assertEqual(set(), keys - interface_keys())

    def test_queue_labels_include_navigation_limits_and_decision_feedback(self):
        # #646 and #477. Keep both directional limits and all translated messages available after the move.
        keys = change_queue_keys()
        self.assertEqual({'ToggleChangesGroupingByFile', 'PreviousChange', 'NextChange', 'ToggleReviewedStatus',
                          'RibbonSkipChange', 'RibbonMarkUnresolved', 'FirstVisibleChange', 'LastVisibleChange',
                          'ChangeSkipped', 'ChangeMarkedUnresolved', 'NoChangesMatchTheCurrentFilters',
                          'SelectAVisibleChangeFirst', 'ChangeAlreadyUnresolved'}, keys)
        # #649: the module that owns these commands' panels keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_offline_reference_bindings_use_the_host_for_shared_session_reasons(self):
        # #659 and #477. Citation-specific refusals come from the independent reference package.
        keys = reference_binding_keys()
        self.assertEqual({'WorkspaceNotIncluded', 'OpenARevisionEPUBFirst'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_typography_resolves_case_choices_and_insertion_status_in_the_current_language(self):
        # #646 and #477. The module resolves the menu labels at execution time.
        # #649 and #677. Formatting owns these entries, so they are in its catalog instead of the application's.
        keys = typography_command_keys()
        self.assertEqual({'TypographyCorrections', 'RibbonChangeCase', 'RibbonSpecialCharacter', 'RibbonDash',
                          'RibbonDashVariants', 'RibbonQuotePairs', 'InsertNonbreakingSpace', 'InsertSoftHyphen',
                          'RibbonSentenceCase', 'RibbonLowercase', 'RibbonUppercase', 'NonbreakingSpaceInserted',
                          'SoftHyphenInserted', 'SelectTextForInlineFormatting'}, keys)
        self.assertEqual(set(), keys - entries(ROOT / 'src/BookProof.Formatting/Localization/FormattingText.resx').keys())

    def test_inline_formatting_localizes_titles_and_both_refusals(self):
        # #646 and #477. Formatting resolves the nine titles and its two refusals.
        # #649 and #677. They come from the module's own catalog instead of the window's.
        keys = inline_formatting_keys()
        self.assertEqual({'Bold', 'Italic', 'Underline', 'Strikethrough', 'ClearInlineFormatting', 'CopyInlineFormatting',
                          'ApplyCopiedInlineFormatting', 'RibbonSubscript', 'RibbonSuperscript',
                          'SelectTextForInlineFormatting', 'CopyInlineFormattingFirst'}, keys)
        self.assertEqual(set(), keys - entries(ROOT / 'src/BookProof.Formatting/Localization/FormattingText.resx').keys())

    def test_draft_commands_localize_titles_and_busy_or_inactive_draft_refusals(self):
        # #646 and #477. Editors share the window's translations for session and history actions.
        keys = draft_command_keys()
        self.assertEqual({'PendingDrafts', 'RibbonApplySelectedDrafts', 'ApplyAllSourceDrafts', 'DiscardActiveDraft',
                          'UndoActiveDraftOrCommittedTransaction', 'RedoActiveDraftOrCommittedTransaction',
                          'WaitForTheCurrentFileWriteToFinish', 'OpenARevisionEPUBFirst', 'NoPendingDrafts',
                          'TheActiveResourceHasNoDraftToDiscard', 'NoActiveDraftEditToUndoApplyDiscardDrafts',
                          'NoActiveDraftEditToRedoApplyDiscardDrafts'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_project_file_commands_use_localized_titles_and_shared_busy_messages(self):
        # #646 and #477. Save, export, Apply and report availability must keep their individual, localized refusals.
        keys = project_file_keys()
        self.assertEqual({'ExportValidationJSONReport', 'GoToBlockingSaveOrExportError', 'OpenOriginalBook', 'OpenEpub',
                          'OpenOriginalPDF', 'OpenProject', 'SaveProject', 'ExportEPUB', 'PublicationReadinessCommandTitle',
                          'RibbonRemoveOriginalOcrSource', 'RibbonRemoveCurrentEpubSource', 'WorkspaceNotIncluded',
                          'ApplyOrDiscardTheBookDraftsBeforeRemovingIt', 'BeforeApplyingFragment', 'BeforeExportingFragment',
                          'BeforeSavingFragment', 'FixOrDiscardTheInvalidDraftInBefore', 'NoBlockingSourceOrValidationErrorIsAvailable',
                          'NoBookSelected', 'OpenABookOrSourcePDFBeforeSavingA', 'OpenARevisionAndRunValidationBeforeExportingIts',
                          'OpenARevisionEPUBFirst', 'ThereAreNoModifiedDrafts', 'ValidationExportBlocked', 'ValidationExportRetryRequired',
                          'WaitForTheCurrentFileWriteToFinish', 'WaitForTheEPUBExportToFinish', 'WaitForTheProjectSaveToFinish',
                          'WaitForTheReportExportToFinish', 'WaitForTheStyleLibraryExportToFinish'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_default_panel_focus_and_layout_actions_translate_their_captions_and_status(self):
        # #646 and #477. The shell supplies seven focus captions, seven layout captions and four runtime messages.
        keys = panel_command_keys()
        self.assertEqual({'ChangesPanel', 'BookExplorerPanel', 'InspectorPanel', 'CorrectionPanel', 'ValidationPanel',
                          'FindInEPUBPanel', 'PDFAlignmentPanel', 'DockFloatPinOrHideWorkspaceTools', 'HideInspector',
                          'BalanceSourceColumns', 'ResizeSourceColumnsWithKeyboard', 'RefreshBookOutline', 'AutomaticPanelLayout',
                          'CollapseOrExpandRibbon', 'WorkspaceNotIncluded', 'BookOutlineRefreshedFromCurrentDrafts',
                          'ShowAtLeastTwoSourceColumnsFirst', 'AutomaticPanelLayoutRestoredUsePanelsOrSearchCommands'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_shell_layout_titles_and_availability_are_localizable(self):
        # #646 and #477. Loading Edit and entering Edit have intentionally different refusals.
        keys = layout_command_keys()
        self.assertEqual({'LoadSavedEditWorkspaceLayout', 'LoadSavedCompareWorkspaceLayout',
                          'LoadSavedPDF3WayWorkspaceLayout', 'SaveCurrentWorkspaceLayoutInThisProject',
                          'ResetCurrentWorkspaceLayoutToDefaults', 'EditMode', 'CompareMode', 'TwoWayComparison',
                          'ThreeWayPDFComparison', 'WorkspaceNotIncluded', 'OpenARevisionEPUBForTheEditLayout',
                          'OpenARevisionEPUBFirst', 'OpenOriginalRevisionAndPDFSourcesForThePDF',
                          'OpenABookSourceBeforeUsingOrSavingA'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_comparison_tool_titles_and_guards_are_localizable(self):
        # #646 and #477. Keep distinct refusal messages for reports, analysis, appearance and source comparison.
        keys = comparison_tool_keys()
        self.assertEqual({'CompareXhtmlAndCssSources', 'ChangeTypes', 'UniformTypography', 'UniformTypographySettings',
                          'RibbonComparisonReviewReport', 'OpenAnOriginalAndARevisionToCompareTheirSources',
                          'ChangeTypesUnavailable', 'ChangeTypesStale', 'WaitForTheCurrentFileWriteToFinish',
                          'CompareBothBooksBeforeExportingTheReviewReport', 'OpenAnOriginalAndRevisionToCompareContent',
                          'UniformTypographyRequiresCompare'}, keys)
        # #649: the module that owns these commands' panels keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_comparison_setting_labels_include_both_sources_guard(self):
        # #646 and #477. Normalization, granularity and scope stay available to translators.
        keys = comparison_setting_keys()
        self.assertEqual({'ToggleIgnoringWhitespaceInComparison', 'ToggleIgnoringSoftHyphensInComparison',
                          'ToggleIncludingHiddenTextInComparison', 'CompareMainText', 'CompareFootnotesAndEndnotes',
                          'CompareMainTextAndFootnotes', 'RibbonTextGranularity', 'OpenAnOriginalAndRevisionToCompareContent'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_review_decisions_include_batch_and_correction_reasons(self):
        # #646, #477 and #324. Both review scopes and correction refusals are part of the localization gate.
        keys = review_decision_keys()
        self.assertEqual({'AcceptSelectedRevision', 'AcceptVisibleInFile', 'AcceptVisibleQueue', 'RibbonReviewSelectedChanges',
                          'RestoreOriginalTextForSelectedChange', 'ApplyCorrectionAndNext', 'SelectAVisibleChangeFirst',
                          'NoChangesMatchTheCurrentFilters', 'ReviewBatchChanged', 'ReviewBatchSelectFile',
                          'ReviewBatchSelectChanges', 'ReviewBatchPendingCorrection'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_sync_menu_options_and_refusals_are_localized(self):
        # #646 and #477. Short captions differ from command titles and must not be lost when moving the catalog.
        keys = synchronization_keys()
        self.assertEqual(17, len(keys))
        self.assertTrue({'SyncLockedMenu', 'SyncManualMenu', 'SyncAllLabel', 'SyncBooksLabel',
                         'SyncPdfOriginalLabel', 'SyncPdfRevisionLabel', 'TheActivePaneIsOutsideTheVisibleSynchronizationGroup',
                         'ShowAndLoadAtLeastTwoSelectedSourcesTo', 'OpenADocumentInEachSelectedBookSourceBefore'} <= keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_epub_file_commands_include_revision_and_selection_guards(self):
        # #646, #477 and #39. Preserve titles across the Insert and EPUB groups and both refusal reasons.
        keys = epub_file_command_keys()
        self.assertEqual({'RibbonSectionBreak', 'AddADocumentAfterTheSelection', 'RenameTheSelectedFile',
                          'FindReferencesToTheSelectedFile', 'RemoveTheSelectedFile', 'MoveTheSelectedDocumentEarlier',
                          'MoveTheSelectedDocumentLater', 'OpenAnEPUBRevisionToChangeItsFiles', 'SelectARevisionFileInBook'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_document_layout_and_guides_localize_commands_refusals_and_both_states(self):
        # #646, TD-84 and #477. Guide changes announce the new state, while PDF focus and Code have distinct refusals.
        keys = flow_command_keys()
        self.assertEqual({'Pages', 'ContinuousLayout', 'PageBreaksZigzag', 'PageBreaksLine', 'PageBreaksHidden',
                          'CurrentHTMLFile', 'EntireEPUBView', 'ToggleDocumentRuler', 'FormattingMarks', 'Whitespace',
                          'DirectFormattingRequiresDesign', 'BlockBoundariesRequireDesign', 'SelectABookSourceFirst',
                          'SelectAnEPUBSourceToChangeItsEditorOr', 'CompareReadsWholeBooks', 'TheRulerIsAvailableInDesignOrSplit',
                          'UseDesignOrSplitInABookSource', 'PagesAreAvailableInDesignOrSplitViewCode',
                          'OcrDifferencesRequireCompare', 'OcrDifferencesRequireDesign',
                          'FormattingMarksShown', 'FormattingMarksHidden', 'WhitespaceShown', 'WhitespaceHidden'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_view_preferences_localize_the_pdf_refusal_and_all_three_statuses(self):
        # #646, #477 and TD-84. The PDF focus refusal stays distinct from Select a textual resource.
        keys = document_view_keys()
        self.assertEqual({'SourceWordWrapCommand', 'CodeAndSplitPreferences2', 'DocumentViewPreferences2', 'ResetDocumentPaperAndZoom',
                          'CodeViewHTMLXMLCSS', 'SplitViewCodeAndDesign', 'DesignView', 'SelectAnEPUBSourceToChangeItsEditorOr',
                          'SelectAnHTMLXHTMLBookDocumentFirst', 'SelectABookSourceFirst', 'SelectATextualBookResourceFirst',
                          'SelectAnHTMLXHTMLBookSourceFirst', 'WorkspaceNotIncluded', 'CodeAndSplitViewPreferencesUpdated',
                          'DocumentPaperAndZoomReset', 'DocumentViewPreferencesUpdatedEPUBContentUnchanged'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_document_tab_titles_and_pin_boundary_explain_unavailable_actions(self):
        # #646, #477 and #604. Keep the six commands and explain why a tab cannot move.
        keys = document_tab_keys()
        self.assertEqual({'PreviousDocumentTab', 'NextDocumentTab', 'MoveCurrentDocumentTabLeft', 'MoveCurrentDocumentTabRight',
                          'CloseCurrentDocumentTab', 'PinTab', 'WorkspaceNotIncluded', 'OpenAnotherDocumentToSwitchTabs',
                          'SelectAnOpenBookDocumentToReorder', 'SelectAnOpenBookDocumentToClose', 'MoveOnlyBetweenUnpinnedTabs'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_source_language_localizes_titles_targets_and_draft_errors(self):
        # #646 and #176. Require a specific reason for each unavailable language target.
        keys = source_language_keys()
        self.assertEqual({'SetSelectedXHTMLElementLanguage', 'SetCurrentHTMLDocumentLanguage', 'RibbonDetectLanguage',
                          'WorkspaceNotIncluded', 'OpenARevisionEPUBFirst', 'SelectAWritableRevisionXHTMLResourceFirst',
                          'FixTheActiveXHTMLDraftBeforeChangingItsLanguage', 'SelectARevisionParagraphInDesignOrPlaceThe'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_source_completion_localizes_titles_preferences_and_refusals(self):
        # #646 and #407. Both preference announcements are shown without opening a dialog.
        keys = source_completion_keys()
        self.assertEqual({'CompleteXHTMLNamesClassesIDsLinksAndResources', 'CompleteWhileTypingCommand', 'OpenStylesheetSource',
                          'WorkspaceNotIncluded', 'ThisRevisionHasNoStylesheetResource', 'SelectWritableRevisionXHTMLInCodeOrSplitFirst',
                          'CompletionOnRequestOnly', 'CompletionOfferedWhileTyping'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_source_editing_localizes_each_transform_and_draft_refusal(self):
        # #646 and #477. Invalid drafts and inaccessible Code editors require different messages.
        keys = source_transform_keys()
        self.assertEqual({'FormatXHTMLAttributesWithoutChangingText', 'RibbonSourceOperationScope',
                          'PreviewCleanHTMLTransformations', 'WrapSourceSelectionInAnInlineTag',
                          'UnwrapContainingSourceInlineElement', 'RenameContainingSourceTag', 'SourceFormattingOptions',
                          'WorkspaceNotIncluded', 'SelectAWritableRevisionXHTMLResourceFirst',
                          'FixTheInvalidSourceDraftBeforeTransformingIt', 'SelectWritableRevisionXHTMLInCodeOrSplitFirst',
                          'FixTheInvalidSourceDraftBeforeChangingStructure'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_source_navigation_translates_all_titles_and_fold_states(self):
        # #646 and #477. Keep the nine source actions and each distinct refusal from e66726d5.
        keys = source_command_keys()
        self.assertEqual({'ToggleCurrentSourceFolding', 'CollapseSourceFolds', 'ExpandSourceFolds', 'GoToMatchingXMLTagOrCSSBracket',
                          'GoToSourceLineAndColumn', 'GoToMatchingXMLTag', 'OpenLocalSourceReference', 'FindInCurrentRawSource',
                          'ReplaceInCurrentRawSource', 'WorkspaceNotIncluded', 'UseCodeOrSplitInATextualBookResource',
                          'MatchingTagsRequiresXMLOrXHTMLSource', 'ThisSourceIsReadOnlyUseFindToInspect',
                          'EnableFoldingInCodeAndSplitPreferencesForThis', 'SourceFoldingIsRefreshingRetryShortly',
                          'ThisSourceHasNoCompleteMultilineFoldableRegions'}, keys)
        # #649: the fold and matching-tag titles moved to SourceEditing's catalog with the source editor that shows
        # them, so the keys are looked up where the host resolves a named key: its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_workspace_availability_preserves_both_source_requirements(self):
        # #647 and #412. Compare needs either source. The other built-in workspaces need a revision.
        self.assertEqual({'WorkspaceNotIncluded', 'OpenARevisionEPUBFirst', 'OpenABookSourceBeforeUsingOrSavingA'}, workspace_command_keys())

    def test_note_and_index_commands_keep_their_six_titles(self):
        # #646 and #477. RichContent names the titles that the window's catalog already translates.
        keys = apparatus_command_keys()
        self.assertEqual({'RibbonInsertIndex', 'InsertOrEditFootnote', 'RibbonRemoveFootnote', 'RibbonRenumberFootnotes',
                          'RibbonEndnote', 'RibbonIndexEntry'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_marker_commands_keep_their_titles_and_the_missing_scan_refusal(self):
        # #646 and #477. RichContent names five titles and the reason shown when no PDF scan is loaded.
        keys = marker_command_keys()
        self.assertEqual({'InsertOrEditPageMarker', 'RibbonThematicBreak', 'RibbonAnchor', 'RibbonAutoIncrementPrintedPage',
                          'RibbonUsePdfPageForMarker', 'PageFromPdfRequiresScan'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_contents_commands_keep_their_four_titles(self):
        # #646 and #477. EpubStructure names the titles that the window's catalog already translates.
        keys = contents_command_keys()
        self.assertEqual({'RibbonPageList', 'EditTableOfContents', 'StructureOverviewCommandTitle', 'RibbonGenerateToc'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_package_commands_localize_titles_and_both_refusals(self):
        # #646 and #477. EpubStructure resolves three titles and the two package refusals from the window's catalog.
        keys = package_command_keys()
        self.assertEqual({'RibbonBookCover', 'RibbonManifest', 'EditBookMetadata', 'OpenAnEPUBRevisionToEditItsMetadata',
                          'ApplyOrDiscardThePackageDraftFirst'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_link_and_image_commands_keep_their_titles_and_the_object_refusal(self):
        # #646 and #477. RichContent names four titles and the reason shown when no image is the selected object.
        keys = object_command_keys()
        self.assertEqual({'InsertOrEditLink', 'RibbonCrossReference', 'InsertOrEditImage', 'RibbonImageAlignment',
                          'SelectMatchingDocumentObject'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_style_commands_keep_their_titles_and_the_paragraph_refusal(self):
        # #646 and #477. Formatting names seven palette titles and the paragraph refusal.
        # #649 and #677. Six titles and the refusal are in the module's catalog. Duplicate is shared with layouts and
        # book designs in Shell (#651). The window supplies the shell's export wait message.
        keys = style_command_keys()
        self.assertEqual({'ModifyNamedStyle', 'UpdateStyleFromSelection', 'CreateNamedStyle', 'DuplicateStyle', 'DeleteStyle',
                          'BookThemes', 'OptimizeStyles', 'SelectAWritableRevisionParagraphFirst'}, keys)
        self.assertEqual({'DuplicateStyle'}, keys - entries(ROOT / 'src/BookProof.Formatting/Localization/FormattingText.resx').keys())
        self.assertIn('DuplicateStyle', entries(ROOT / 'src/BookProof.Shell/Localization/ShellText.resx'))

    def test_list_commands_name_the_original_paragraph_titles(self):
        # #646 and #477. Include the missing view explanation in both Serbian catalogs.
        self.assertEqual({'BulletedList', 'NumberedList', 'IndentListItems', 'OutdentListItems', 'WorkspaceNotIncluded'},
                         list_command_keys())

    def test_table_dialog_and_palette_get_the_same_translated_operations(self):
        # #646 and #477. Keep the 12 captions from 3b1c0de4 in both Serbian catalogs.
        keys = table_command_keys()
        self.assertEqual({'InsertOrEditTable', 'AddTableRowAbove', 'AddTableRowBelow', 'DeleteTableRow', 'AddTableColumnBefore',
                          'AddTableColumnAfter', 'DeleteTableColumn', 'ToggleTableHeaderRow', 'ToggleTableHeaderColumn',
                          'EditTableCaption', 'RibbonMergeCells', 'RibbonSplitCell', 'WorkspaceNotIncluded', 'SelectMatchingDocumentObject'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_proofing_correction_titles_and_empty_list_refusal_are_localized(self):
        # #646, #464 and #477. Bulk and individual replacements have different titles and share the application translations.
        keys = proofing_correction_keys()
        self.assertEqual({'RibbonExcludeSelectionFromProofing', 'RibbonIgnoreOnce', 'RibbonIgnoreAll',
                          'RibbonReplaceProofingSuggestion', 'RibbonReplaceAllMatchingFindings', 'RibbonAcceptListedSuggestions',
                          'NoProofingReplacement'}, keys)
        # #649 with the owner direction of 2026-12-15 under #644 (a module owns its dialogs and their text): the
        # replacement selection dialog moved to Proofing with the title it shares with the command, so the title is in
        # ProofingText. The host resolves a named key in its own catalog and then in the module catalogs
        # (UiText.Lookup), which is what this check now reads; the set of keys is unchanged.
        self.assertEqual(set(), keys - interface_keys())

    def test_proofing_checks_keep_localized_provider_and_scope_messages(self):
        # #646 and #477. Disabled OCR and invalid drafts must retain different localized explanations.
        keys = proofing_scan_keys()
        self.assertEqual({'RibbonCleanUpLigaturesInScope', 'RibbonOcrChecks', 'RibbonSpelling', 'RibbonGrammar',
                          'RibbonTypographyChecks', 'RibbonCheck', 'OcrProofingProviderUnavailable',
                          'FixTheInvalidSourceDraftBeforeTransformingIt', 'WorkspaceNotIncluded', 'OpenARevisionEPUBFirst'}, keys)
        # #649 with the owner direction of 2026-12-15 under #644: the run, results and findings dialogs moved to Proofing
        # with the captions they share with these commands (ProofingText). The check reads every catalog the host
        # resolves a named key in (UiText.Lookup); the set of keys is unchanged.
        self.assertEqual(set(), keys - interface_keys())

    def test_proofing_options_and_dictionaries_keep_localized_titles_and_refusals(self):
        # #646, #477 and #297. Keep the export refusal independent of the project and personal term titles.
        keys = proofing_settings_keys()
        self.assertEqual({'RibbonProofingOptions', 'RibbonLiveCheck', 'RibbonProofingRules', 'RibbonAutocorrectReplacementLists',
                          'RibbonAutocorrectOptions', 'RibbonManageLanguages', 'RibbonManageDictionaries', 'RibbonImport',
                          'RibbonExport', 'RibbonProjectDictionary', 'RibbonPersonalDictionary', 'RibbonManageIgnoreList',
                          'WorkspaceNotIncluded', 'OpenARevisionEPUBFirst', 'WaitForTheCurrentFileWriteToFinish'}, keys)
        # #649 with the owner direction of 2026-12-15 under #644 (a module owns its dialogs): the dialogs of References
        # read the Import caption too, so it moved to the catalog of the shared controls. The host resolves a named key
        # in its own catalog and then in that one (UiText.Lookup), which is what this check now reads.
        self.assertEqual(set(), keys - interface_keys())

    def test_proofing_navigation_titles_and_reasons_resolve_through_the_host(self):
        # #646, #477 and #464 (fe4c1153). Each unavailable action must have a current localized explanation.
        keys = proofing_command_keys()
        self.assertEqual({'RibbonNavigateProofingIssues', 'RibbonPreviousIssue', 'RibbonNextIssue',
                          'WorkspaceNotIncluded', 'OpenARevisionEPUBFirst', 'ProofingQueueRequiresCheck',
                          'SelectProofingIssueFirst'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_reading_titles_and_reasons_resolve_through_the_host(self):
        # #646, #477 and #655. Preserve the original reasons from 8ee967aa along with clean view and page navigation.
        keys = reading_command_keys()
        self.assertEqual({'RibbonAddBookmark', 'RibbonRemoveBookmark', 'RibbonGoToBookmark', 'RenameBookmark',
                          'RibbonHighlightText', 'RibbonUnderlineText', 'RibbonAnnotationNote', 'RibbonEditAnnotation',
                          'RibbonRemoveAnnotation', 'RibbonGoToAnnotation', 'WorkspaceNotIncluded',
                          'RibbonShowAnnotations', 'AnnotationMarginNone', 'AnnotationMarginLeft', 'AnnotationMarginRight',
                          'AnnotationMarginBoth', 'AnnotationMarginWider', 'AnnotationMarginNarrower', 'ReadFirst', 'ReadLast',
                          'ReadPreviousScreen', 'ReadNextScreen', 'ReadPreviousChapter', 'ReadNextChapter', 'Justify',
                          'OpenARevisionEPUBFirst', 'ReadAtFirstChapter', 'ReadAtLastChapter', 'ReadOpenDesignFirst',
                          'RibbonCleanScreen', 'PreviousSourcePage', 'NextSourcePage', 'GoToSourcePage',
                          'OpenATextResourceToAddABookmark', 'SelectABookmark', 'SelectTextToAnnotate', 'SelectAnAnnotation'}, keys)
        # #649: the module that owns these commands' dialogs keeps some of their captions, so the keys are looked up
        # where the host resolves a named key (UiText.Lookup): its own catalog and the module catalogs.
        self.assertEqual(set(), keys - interface_keys())

    def test_book_search_resolves_targets_and_skipped_sources_in_the_host(self):
        # #647, #223 and #477 (0a615f82). Nested draft refusals and localized book sides must remain discoverable.
        # #646 and #648 (4f142518). An absent feature and a view without a replacement need distinct refusals.
        keys = book_search_keys()
        self.assertEqual({'CurrentDocumentSelectAnOriginalRevisionBookSourceFirst', 'FindCurrentDocumentTarget',
                          'SearchLoadedBooks', 'RevisionEPUBOpenARevisionFirst', 'FindRevisionTarget',
                          'FindSkippedResource', 'RenderedSearchRequiresContent', 'RenderedSearchInvalidDraft',
                          'SearchStructureDetail', 'TwoPartDetail', 'FindNotIncluded', 'NoReplacementToUndo'}, keys)
        # #649 with the owner direction of 2026-12-15 under #644: module dialogs format with TwoPartDetail as well, so the
        # shared control catalog owns it; the host still resolves every key the search names (UiText.Lookup).
        self.assertEqual(set(), keys - interface_keys())

    def test_validation_run_controls_resolve_titles_and_refusals_from_the_host(self):
        # #646, #470 and #477 (914ca121). Include the distinct long EPUBCheck title and the idle cancel reason.
        keys = validation_run_keys()
        self.assertEqual({'RunEpubCheck', 'CancelRunningValidation', 'EpubCheckUnavailable', 'NoValidationRunning'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_problem_severity_commands_use_existing_palette_titles(self):
        # #646, #470 and #477 (e271000b). Keep the long command titles separate from short menu captions.
        keys = severity_keys()
        self.assertEqual({'ListProblemsOfEverySeverity', 'ListOnlyValidationErrors',
                          'ListOnlyValidationWarnings', 'ListOnlyValidationSuggestions'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_plan_commands_resolve_captions_and_refusals_from_the_host(self):
        # #646, #598 and #477. Include absent views, missing previews and empty selections.
        keys = automation_keys()
        self.assertEqual({'AutomationImport', 'AutomationExport', 'AutomationDryRun', 'AutomationApply',
                          'AutomationPlanEmpty', 'AutomationDryRunRunning', 'AutomationNoStageChosen',
                          'AutomationDryRunFirst', 'WorkspaceNotIncluded'}, keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_compare_command_messages_resolve_in_the_application_catalog(self):
        # #646, #433 and #477. Check all three uses of the lookup, including the protected last reference.
        keys = reference_source_keys()
        self.assertTrue({'ShowPdfReference', 'KeepOneReferenceVisible', 'OriginalReferenceHiddenStatus'} <= keys)
        self.assertEqual(set(), keys - interface_keys())

    def test_workspace_ribbon_captions_exist_in_the_application_catalog(self):
        # #647 and #600. A missing key must fail even when the package builds without a desktop host.
        keys = workspace_ribbon_keys()
        # #647 (8f88023e, a7a19cfd). Count shared contextual headers and layouts as well as tabs.
        self.assertTrue({'Link', 'RibbonEditing', 'RibbonReading', 'RibbonProofreading', 'RibbonSourceEditing',
                         'RibbonFullComparison', 'RibbonThreeWayComparison', 'Validation'} <= keys)
        self.assertTrue({'RibbonActiveStyle', 'RibbonIncreaseFontSize', 'RibbonMergeSimilar', 'RibbonReplace',
                         'RibbonAutoIncrement', 'RibbonUseDesignColors', 'RibbonTableProperties'} <= keys)
        # #647 and #470 (e271000b, 9ee6e251). Include both forms of Cancel and the profile/report menus.
        self.assertTrue({'EPUB', 'RibbonBookLanguage', 'RibbonIdentifiers', 'RibbonApplySelected', 'RibbonSourceScope',
                         'CancelRunningValidation', 'Cancel', 'RibbonValidationProfiles', 'RibbonExportReport'} <= keys)
        # #647 and #239 (8891740c). Proofing and View use both long icon and short menu captions.
        self.assertTrue({'RibbonLiveCheck', 'RibbonTransliterate', 'RibbonIgnoreOnce', 'RibbonReplacementLists',
                         'RibbonSearchPanel', 'RibbonSearch', 'RibbonSourceEditor', 'Source', 'PageBreaksZigzag'} <= keys)
        self.assertIn('VisibleReferenceSources', keys)
        self.assertIn('RibbonDiffOptions', keys)
        self.assertIn('RibbonPublishing', keys)
        self.assertIn('RibbonAutomation', keys)
        self.assertIn('RibbonReading', keys)
        self.assertIn('RibbonAnnotations', keys)
        self.assertIn('PrintTabTypesetting', keys)
        self.assertIn('PrintGroupPageSetup', keys)
        self.assertIn('PrintGroupPreflight', keys)
        # #649. A ribbon may name an entry that the module owning the command keeps; the host resolves both.
        self.assertEqual(set(), keys - interface_keys())

    def test_a_key_the_host_resolves_by_name_has_one_owner(self):
        # #649. The host looks a named key up in its own catalog and then in the module catalogs, so an entry in
        # two of them would make the text depend on the order of the modules.
        owners = {}
        for catalog in (APPLICATION_CATALOG, *MODULE_CATALOGS):
            for key in entries(catalog.with_suffix('.resx')):
                owners.setdefault(key, []).append(catalog.name)
        self.assertEqual({}, {key: names for key, names in owners.items() if len(names) > 1})
        self.assertTrue(set(MODULE_CATALOGS) < set(CATALOGS))

    def test_every_transliterated_catalog_has_translation_and_key_coverage(self):
        # #521 and #649. Moving a catalog to another assembly must not drop its placeholder or usage checks.
        source = ROOT / 'src'
        suffix = f'.{SERBIAN_LATIN}.resx'
        actual = {path.with_name(path.name.removesuffix(suffix)) for path in source.rglob(f'*{suffix}')
                  if not BUILD_OUTPUT.intersection(path.relative_to(source).parts)}
        self.assertEqual(set(CATALOGS), actual)
        dictionary = source / 'BookProof.Lexicon/Localization/StarDictText.resx'
        self.assertEqual(set(entries(dictionary)), dictionary_error_keys())

    def test_every_entry_has_a_latin_translation_with_the_same_placeholders(self):
        for catalog in CATALOGS:
            english = entries(catalog.with_suffix('.resx'))
            serbian = entries(catalog.with_name(f'{catalog.name}.{SERBIAN_LATIN}.resx'))
            self.assertEqual(sorted(english), sorted(serbian), catalog.name)
            for key, value in english.items():
                translated = serbian[key]
                self.assertEqual(bool(value.strip()), bool(translated.strip()), key)
                self.assertEqual(sorted(PLACEHOLDER.findall(value)), sorted(PLACEHOLDER.findall(translated)), key)
                if key not in AUTONYMS:
                    self.assertIsNone(CYRILLIC.search(translated), key)

    def test_every_entry_has_a_generated_cyrillic_text_with_the_same_placeholders(self):
        # Issue #521 (exact key parity across all full locales; preserve placeholders): the generated Serbian Cyrillic catalogs
        # are checked in next to the Latin ones and keep every key and placeholder of English. The Core suite checks that each
        # is exactly the transliteration of the current Latin catalog.
        for catalog in CATALOGS:
            english = entries(catalog.with_suffix('.resx'))
            path = catalog.with_name(f'{catalog.name}.{SERBIAN_CYRILLIC}.resx')
            self.assertIn(GENERATED_HEADER, path.read_text(encoding='utf-8')[:300], path.name)
            cyrillic = entries(path)
            self.assertEqual(sorted(english), sorted(cyrillic), catalog.name)
            for key, value in english.items():
                self.assertEqual(bool(value.strip()), bool(cyrillic[key].strip()), key)
                self.assertEqual(sorted(PLACEHOLDER.findall(value)), sorted(PLACEHOLDER.findall(cyrillic[key])), key)

    def test_serbian_catalogs_are_translated_rather_than_copied(self):
        for catalog in CATALOGS:
            english = entries(catalog.with_suffix('.resx'))
            serbian = entries(catalog.with_name(f'{catalog.name}.{SERBIAN_LATIN}.resx'))
            unchanged = [key for key, value in english.items() if serbian.get(key) == value]
            self.assertLessEqual(len(unchanged) / len(english), MAXIMUM_UNCHANGED_SHARE, unchanged[:20])

    def test_catalog_text_names_shortcuts_through_the_platform_convention(self):
        for catalog in CATALOGS:
            for path in (catalog.with_suffix('.resx'), *(catalog.with_name(f'{catalog.name}.{culture}.resx') for culture in (SERBIAN_LATIN, SERBIAN_CYRILLIC))):
                for key, value in entries(path).items():
                    self.assertIsNone(SHORTCUT_TEXT.search(value), f'{path.name}: {key}')

    def test_every_entry_is_named_by_code_or_composed_by_a_declared_dynamic_key_rule(self):
        # #649. Compute runtime lookups once. Only catalogs reached by EditionText or UiText may claim these keys.
        interface = set().union(*(rule() for rule in INTERFACE_RULES))
        for catalog in CATALOGS:
            composed = set().union(*(rule() for rule in DYNAMIC_KEY_RULES.get(catalog.name, ())))
            if catalog == APPLICATION_CATALOG or catalog in MODULE_CATALOGS:
                composed.update(interface)
            read = accessor_references(catalog) | composed
            unreachable = sorted(key for key in entries(catalog.with_suffix('.resx')) if key not in read)
            self.assertEqual([], unreachable, f'{catalog.name} entries that nothing reads')

    def test_control_names_and_protocol_values_stay_out_of_the_catalogs(self):
        for catalog in CATALOGS:
            for key, value in entries(catalog.with_suffix('.resx')).items():
                self.assertFalse(len(key) > 8 and value == key and re.fullmatch(r'(?:[A-Z][a-z]+){2,}', value), key)


class SatelliteCultureTests(unittest.TestCase):
    """#521: the catalog checks hold for every interface culture, not only for the two Serbian scripts.

    A catalog's satellites are found by their file names, so a culture added for a further locale is checked by the same
    rules as Serbian without a list of its own. ResourceManager reads a satellite whenever the interface culture matches
    it, including a System choice that follows the operating system, so a culture that only some catalogs ship would show
    a window that mixes two languages. A culture is therefore complete in every catalog or absent from all of them.
    """

    def test_the_supported_serbian_cultures_stay_and_every_culture_is_a_well_formed_language_tag(self):
        # #521: "Do not remove existing supported locales"; the private-use tags it suggests (la-x-classic) are well formed.
        cultures = satellite_cultures()
        self.assertLessEqual({SERBIAN_LATIN, SERBIAN_CYRILLIC}, set(cultures))
        tag = re.compile(r'[a-z]{2,3}(?:-[A-Z][a-z]{3})?(?:-(?:[A-Z]{2}|\d{3}))?(?:-x(?:-[a-z0-9]{1,8})+)?')
        self.assertEqual([], sorted(culture for culture in cultures if not tag.fullmatch(culture)))

    def test_every_culture_is_shipped_by_every_catalog(self):
        # #521 acceptance: "exact key parity across all full locales" and "no silent English fallback for supported UI text".
        for culture, catalogs in satellite_cultures().items():
            with self.subTest(culture=culture):
                self.assertEqual([], sorted(catalog.name for catalog in set(CATALOGS) - catalogs))

    def test_every_satellite_has_the_neutral_keys_with_text_wherever_english_has_text(self):
        # #521 acceptance: "one canonical resource-key schema" and "no untranslated placeholder catalogs".
        for catalog in CATALOGS:
            english = entries(catalog.with_suffix('.resx'))
            for path in satellites(catalog):
                translated = entries(path)
                with self.subTest(catalog=path.name):
                    self.assertEqual(sorted(english), sorted(translated))
                    self.assertEqual([], sorted(key for key, value in english.items() if bool(value.strip()) != bool(translated[key].strip())))

    def test_every_translated_culture_is_translated_rather_than_copied(self):
        # #521 acceptance: no untranslated catalogs. A generated culture (Serbian Cyrillic) is checked as its source.
        for catalog in CATALOGS:
            english = entries(catalog.with_suffix('.resx'))
            for path in satellites(catalog):
                if is_generated(path):
                    continue
                translated = entries(path)
                unchanged = [key for key, value in english.items() if translated.get(key) == value]
                with self.subTest(catalog=path.name):
                    self.assertLessEqual(len(unchanged) / len(english), MAXIMUM_UNCHANGED_SHARE, unchanged[:20])

    def test_a_generated_culture_is_generated_in_every_catalog_and_text_names_shortcuts_by_convention(self):
        # #521: a culture is written by translators or by the catalog tool, never partly both. The platform convention for
        # shortcuts applies to every culture's text, as it does to English and Serbian.
        generated = {}
        for catalog in CATALOGS:
            for path in satellites(catalog):
                generated.setdefault(satellite_culture(catalog, path), set()).add(is_generated(path))
                for key, value in entries(path).items():
                    self.assertIsNone(SHORTCUT_TEXT.search(value), f'{path.name}: {key}')
        self.assertEqual({culture: 1 for culture in generated}, {culture: len(kinds) for culture, kinds in generated.items()})
        self.assertEqual({True}, generated[SERBIAN_CYRILLIC])


class CompositeFormatTests(unittest.TestCase):
    """#626: build 828 failed in the GUI suite only, because a help text named {section} without escaping its braces.

    Every entry of every catalog is filled by a .NET formatter (UiText.Format, ControlsText.Format and the generated
    accessors), so the source checks parse each one in every culture without building the application.
    """

    def test_every_entry_of_every_culture_parses_with_the_arguments_of_the_neutral_text(self):
        # #626 acceptance: fix the neutral and translated templates and add targeted coverage. #521: every satellite
        # culture, present or added later, takes the same arguments as English.
        for catalog in CATALOGS:
            neutral = {key: composite_format_items(value) for key, value in entries(catalog.with_suffix('.resx')).items()}
            for path in satellites(catalog):
                for key, value in entries(path).items():
                    with self.subTest(catalog=path.name, key=key):
                        self.assertEqual(neutral[key], composite_format_items(value))

    def test_literal_template_tokens_are_refused_unless_their_braces_are_doubled(self):
        # #626 root cause (d747c58a): PrintSettingPageMapHelp wrote {section}, {title}, {page}, {physical} and
        # {historical}; CompositeFormat.Parse refused them ("Expected an ASCII digit"). The page map help keeps them
        # doubled, and PrintSettingText.Help formats the help so the interface shows them with single braces.
        for malformed in ('odd header = {section}', 'a } b', '{0', '{0:{1}}', '{-1}', '{0,}', '{ 0}'):
            with self.subTest(malformed=malformed), self.assertRaises(ValueError):
                composite_format_items(malformed)
        self.assertEqual([0, 1, 2, 2], composite_format_items('{{page}} {1:N0} {0,-4:0.0} {2 , 3} {2:yyyy-MM-dd HH:mm} }}'))
        catalog = ROOT / 'src/BookProof.PrintSetup/Localization/PrintSetupText'
        for path in (catalog.with_suffix('.resx'), *satellites(catalog)):
            help_text = entries(path)['PrintSettingPageMapHelp']
            for token in ('section', 'title', 'page', 'physical', 'historical'):
                self.assertIn(f'{{{{{token}}}}}', help_text, path.name)


if __name__ == '__main__':
    unittest.main()
