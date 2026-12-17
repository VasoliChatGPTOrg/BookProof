#!/usr/bin/env python3
"""Writes the command matrix: every command of the catalog with its handler, placements, tests and coverage rows.

The matrix is evidence for issue #471. It is derived from the sources, so it cannot drift from them:

    python3 scripts/command_matrix.py            # rewrite docs/design/workspaces-v17/command-matrix.md
    python3 scripts/command_matrix.py --check    # exit 1 when the file is out of date

A command's identifier is searched as a string literal. A handler is a file that registers the identifier with the
command router, by the literal or by a constant declared for it, or a content handler registered by a module.
The projected ID tables count only at their exact router registrations. Named tables must pass the full ID collection or register the corresponding tuple field in a loop.
A placement is a ribbon, menu or workspace file that names the command or consumes the surface contributed by its module.
Typed ribbon buttons and panel and menu placements also name their target by a qualified constant, even outside the shell.
A test is a test file that names it. Naming is not proof of behaviour; the matrix says where to look. The application
itself verifies at startup that every catalog command has a handler (CommandRouter.VerifyCatalog).
"""
from pathlib import Path
from typing import NamedTuple
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
CATALOG = ROOT / 'src/BookProof.App/Commands/StudioCommandCatalog.cs'
CATALOG_PARTS = {
    '.. ReferenceCommands.Definitions,': ROOT / 'src/BookProof.App/References/ReferenceCommands.cs',
}
COMPOSITION = ROOT / 'src/BookProof.App/Startup/StudioModules.targets'
MODULE_DEFINITIONS = '.. FullStudioModules.Modules.OfType<IStudioCommandModule>().SelectMany( module => module.Definitions ),'
MATRIX = ROOT / 'docs/design/workspaces-v17/command-matrix.md'
COVERAGE = sorted((ROOT / 'docs/design').glob('*/command-coverage.md'))
SOURCES = (ROOT / 'src',)
TESTS = (ROOT / 'tests',)
GENERATED = {'obj', 'bin'}
PLACEMENT_PARTS = ('Ribbon', 'Menu', 'Workspaces', 'PrintRibbons', 'Toolbar')
# #649 and #677: a module that owns a category's caption names it from its own catalog in the host's command catalog.
# #649 with the owner direction of 2026-12-15 under #644: the dialogs of several modules read the Insert and Language
# captions too, so the catalog of the shared controls owns them, and Proofing owns the captions its dialogs share
# with two of the host's categories. The host's command catalog names each category from the catalog that owns it.
# #649 (publication dashboard moved to EpubStructure): its Validation row shows the caption of the Validation category,
# so the catalog of the shared controls owns that caption as well.
CATEGORY_CATALOGS = {'Review': 'ControlsText', 'Styles': 'FormattingText', 'Insert': 'ControlsText', 'Language': 'ControlsText',
                     'RibbonDictionaries': 'ProofingText', 'TypographyGroup': 'ProofingText', 'Validation': 'ControlsText',
                     'Font': 'DocumentSurfacesText', 'RibbonAnnotations': 'ReadingText', 'Paragraph': 'ControlsText',
                     'Sync': 'ReviewText', 'InterfaceLanguageTitle': 'ShellText', 'RibbonReading': 'ReadingText',
                     'View': 'ShellText', 'Panels': 'ShellText'}
DEFINITION = re.compile(r'new\( "([a-z0-9-]+)", (?:UiText\.Format\([^)]*\)|[^,]+), (?:UiText|ControlsText|DocumentSurfacesText|ReadingText|ShellText)\.(\w+)')
TABLE_ACTIONS = ROOT / 'src/BookProof.App/Commands/TableEditingCommands.cs'
TABLE_COMMANDS = ROOT / 'src/BookProof.RichContent/TableCommands.cs'
LIST_COMMANDS = TABLE_COMMANDS.with_name('ListCommands.cs')
SOURCE_COMMANDS = ROOT / 'src/BookProof.SourceEditing/SourceCommands.cs'
SOURCE_TRANSFORMS = SOURCE_COMMANDS.with_name('SourceTransformCommands.cs')
SOURCE_LANGUAGE = SOURCE_COMMANDS.with_name('SourceLanguageCommands.cs')
SOURCE_COMPLETION = SOURCE_COMMANDS.with_name('SourceCompletionCommands.cs')
COMPLETION_PROJECTION = ('.. SourceCompletionCommands.Manual.Select( command => new CommandDefinition( command.Id,\n'
                         '            UiText.Lookup( command.TitleKey ), UiText.EPUB, EditorShortcut( SourceCompletionCommands.Shortcut ), Icon: command.Icon ) ),')
SOURCE_PROJECTION = ('.. SourceCommands.Definitions.Select( command => new CommandDefinition( command.Id,\n'
                     '            UiText.Lookup( command.TitleKey ), UiText.Source, EditorShortcut( command.Shortcut ), Icon: command.Icon ) ),')
SOURCE_IDS = 'SourceCommands.Definitions'
PDF_COMMANDS = ROOT / 'src/BookProof.PdfEvidence/PdfCommands.cs'
PDF_PANEL = ROOT / 'src/BookProof.App/Studio/Pdf/StudioWindow.Pdf.cs'
QUEUE_COMMANDS = ROOT / 'src/BookProof.Review/ChangeQueueCommands.cs'
QUEUE_PROJECTION = ('.. ChangeQueueCommands.Navigation.Select( command => new CommandDefinition( command.Id,\n'
                    '            UiText.Lookup( command.TitleKey ), UiText.Compare, ChangeShortcut( command.Id ), Tone: CommandTone.Accent, Icon: command.Icon ) ),')
LAYOUT_COMMANDS = ROOT / 'src/BookProof.Shell/LayoutCommands.cs'
LAYOUT_PANEL = ROOT / 'src/BookProof.App/Studio/Shell/StudioWindow.WorkspaceLayout.cs'
COMPARISON_TOOLS = ROOT / 'src/BookProof.Review/ComparisonTools.cs'
TOOL_PANEL = ROOT / 'src/BookProof.App/Studio/Review/StudioWindow.SourceComparison.cs'
COMPARISON_COMMANDS = ROOT / 'src/BookProof.Review/ComparisonCommands.cs'
COMPARISON_PANEL = ROOT / 'src/BookProof.App/Studio/Review/StudioWindow.CompareOptions.cs'
REVIEW_COMMANDS = ROOT / 'src/BookProof.Review/ReviewCommands.cs'
REVIEW_PANEL = ROOT / 'src/BookProof.App/Studio/Review/Decisions/StudioWindow.ReviewBatches.cs'
REVIEW_PROJECTION = ('.. ReviewCommands.Acceptance.Select( command => new CommandDefinition( command.Id,\n'
                     '            UiText.Lookup( command.TitleKey ), UiText.Compare, Tone: CommandTone.Success, Icon: command.Icon ) ),')
SYNC_COMMANDS = ROOT / 'src/BookProof.Synchronization/SyncCommands.cs'
SYNC_PANEL = ROOT / 'src/BookProof.App/Studio/Navigation/StudioWindow.Sync.cs'
SYNC_PROJECTION = ('.. SyncCommands.Alignment.Select( command => new CommandDefinition( command.Id,\n'
                   '            UiText.Lookup( command.TitleKey ), UiText.Synchronization, SyncShortcut( command.Id ), Icon: command.Icon ) ),')
EPUB_COMMANDS = ROOT / 'src/BookProof.EpubStructure/EpubFileCommands.cs'
EPUB_PANEL = ROOT / 'src/BookProof.App/Studio/Structure/StudioWindow.Files.cs'
TAB_COMMANDS = ROOT / 'src/BookProof.DocumentSurfaces/DocumentTabCommands.cs'
TAB_PANEL = ROOT / 'src/BookProof.App/Studio/Documents/StudioWindow.DocumentTabs.cs'
FLOW_COMMANDS = TAB_COMMANDS.with_name('DocumentFlowCommands.cs')
PANE_COMMANDS = TAB_COMMANDS.with_name('DocumentPaneCommands.cs')
INK_COMMANDS = TAB_COMMANDS.with_name('InkCommands.cs')
INK_PANEL = ROOT / 'src/BookProof.App/Studio/Ink/StudioWindow.Ink.cs'
PANE_HOST = TAB_PANEL.parent / 'Tabs/StudioWindow.DocumentSplit.cs'
VIEW_COMMANDS = TAB_COMMANDS.with_name('DocumentViewCommands.cs')
VIEW_PANEL = TAB_PANEL.with_name('StudioWindow.ViewPreferences.cs')
TAB_PROJECTION = ('.. DocumentTabCommands.Navigation.Select( command => new CommandDefinition( command.Id,\n'
                  '            UiText.Lookup( command.TitleKey ), UiText.Documents, TabShortcut( command.Id ), Icon: command.Icon ) ),')
CATEGORY_MENU = ROOT / 'src/BookProof.App/Commands/ValidationCategoryMenu.cs'
FILTER_COMMANDS = ROOT / 'src/BookProof.Findings/ProblemFilterCommands.cs'
FILTER_RIBBON = ROOT / 'src/BookProof.App/Studio/Ribbon/Validation/StudioWindow.ValidationRibbon.cs'
PROBLEM_NAVIGATION = ROOT / 'src/BookProof.Findings/Navigation/ProblemNavigationCommands.cs'
VALIDATION_RUNS = PROBLEM_NAVIGATION.with_name('ValidationRunCommands.cs')
PROBLEM_PANEL = ROOT / 'src/BookProof.App/Studio/Review/StudioWindow.Problems.cs'
PROBLEM_STARTUP = PROBLEM_PANEL.with_name('StudioWindow.Review.cs')
READING_STARTUP = ROOT / 'src/BookProof.App/Studio/Ribbon/StudioWindow.RibbonCommands.cs'
BOOKMARK_PANEL = ROOT / 'src/BookProof.App/Studio/Navigation/StudioWindow.Bookmarks.cs'
READING_TOOLS = ROOT / 'src/BookProof.Reading/Panels/ReadingTools.Commands.cs'
BOOKMARK_COMMANDS = ROOT / 'src/BookProof.Reading/BookmarkCommands.cs'
DISPLAY_COMMANDS = BOOKMARK_COMMANDS.with_name('AnnotationDisplayCommands.cs')
READING_NAVIGATION = BOOKMARK_COMMANDS.with_name('ReadingNavigationCommands.cs')
SOURCE_PAGES = BOOKMARK_COMMANDS.with_name('SourcePageCommands.cs')
BOOK_NAVIGATION = ROOT / 'src/BookProof.Navigation/BookNavigationCommands.cs'
BOOK_EXPLORER = BOOKMARK_PANEL.with_name('StudioWindow.Explorer.cs')
PAGE_CONTROLS = BOOKMARK_PANEL.with_name('StudioWindow.SourcePages.cs')
READING_CONTROLS = READING_STARTUP.parent / 'Reading/StudioWindow.ReadingRibbons.cs'
ANNOTATION_COMMANDS = BOOKMARK_COMMANDS.with_name('AnnotationCommands.cs')
PROOFING_COMMANDS = ROOT / 'src/BookProof.Proofing/ProofingCommands.cs'
CORRECTION_COMMANDS = PROOFING_COMMANDS.with_name('ProofingCorrectionCommands.cs')
CORRECTION_PANEL = ROOT / 'src/BookProof.App/Studio/Editing' / 'Proofing/StudioWindow.ProofingReplacement.cs'
PROOFING_SCAN = PROOFING_COMMANDS.with_name('ProofingScanCommands.cs')
SCAN_PROJECTION = ('.. ProofingScanCommands.Combined.Select( command => new CommandDefinition( command.Id,\n'
                   '            UiText.Lookup( command.TitleKey ), ControlsText.Review, Tone: CommandTone.Success, Icon: command.Icon ) ),')
PROOFING_SETTINGS = PROOFING_COMMANDS.with_name('ProofingSettingsCommands.cs')
EDITING_PANEL = ROOT / 'src/BookProof.App/Studio/Editing/StudioWindow.ContentEditing.cs'
TABLE_PANEL = EDITING_PANEL.with_name('StudioWindow.TableEditing.cs')
LIST_PANEL = EDITING_PANEL.with_name('StudioWindow.ListEditing.cs')
SOURCE_PANEL = EDITING_PANEL.with_name('StudioWindow.SourceEditing.cs')
TYPOGRAPHY = EDITING_PANEL.parent / 'Typography/StudioWindow.Typography.cs'
PROOFING_PANEL = TYPOGRAPHY.with_name('StudioWindow.ProofingNavigation.cs')
SCAN_PANEL = TYPOGRAPHY.with_name('StudioWindow.ProofingRun.cs')
PROOFING_OPTIONS = TYPOGRAPHY.with_name('StudioWindow.ProofingOptions.cs')
EDITING_STARTUP = ROOT / 'src/BookProof.App/Studio/Shell/Commands/StudioWindow.Actions.cs'
PROBLEM_GROUP = '_commandRouter.RegisterContentGroup( RegisterProblemNavigation );'
PROBLEM_PROJECTION = ('.. ProblemNavigationCommands.Definitions.Select( command => new CommandDefinition( '
                      'command.Id,\n            UiText.Lookup( command.TitleKey ), UiText.EPUB, ProblemShortcut( command.Id ), Icon: command.Icon ) ),')
SEVERITY_IDS = 'ProblemFilterCommands.Severities'
SEVERITY_PROJECTION = ('.. ProblemFilterCommands.Severities.Select( command => new CommandDefinition( '
                       'command.Id, UiText.Lookup( command.TitleKey ), ControlsText.Validation, Icon: command.Icon ) ),')
RUN_PROJECTION = ('.. ValidationRunCommands.Definitions.Select( command => new CommandDefinition( '
                  'command.Id, UiText.Lookup( command.TitleKey ), ControlsText.Validation, Icon: command.Icon ) ),')
FILTER_BINDING = re.compile(
    r'^\s*foreach \( var (\w+) in (Severities|ValidationCategoryCommands\.Commands) \)\s*\{\s*'
    r'router\.Register\( \1\.Id,', re.MULTILINE)
AUTOMATION_COMMANDS = ROOT / 'src/BookProof.Automation/AutomationCommands.cs'
AUTOMATION_PANEL = ROOT / 'src/BookProof.App/Studio/Automation/StudioWindow.AutomationPanel.cs'
AUTOMATION_PROJECTION = ('.. AutomationCommands.Definitions.Select( command => new CommandDefinition( '
                         'command.Id, UiText.Lookup( command.TitleKey ), UiText.WorkspaceAutomationTitle, Icon: command.Icon ) ),')
REFERENCE_SOURCES = ROOT / 'src/BookProof.Workspaces.Compare/ReferenceSourceCommands.cs'
REFERENCE_PROJECTION = ('.. ReferenceSourceCommands.Definitions.Select( command => new CommandDefinition( '
                        'command.Id, UiText.Lookup( command.TitleKey ), UiText.Compare, Icon: "layers" ) ),')
WORKSPACE_ADAPTER = ROOT / 'src/BookProof.App/Studio/Shell/Workspaces/StudioWorkspaces.cs'
WORKSPACE_PICKER = WORKSPACE_ADAPTER.with_name('StudioWindow.Workspaces.cs')
WORKSPACE_HOST = WORKSPACE_ADAPTER.parent.parent / 'StudioWindow.WorkspaceLayout.cs'
WORKSPACES = ROOT / 'src/BookProof.Shell/WorkspaceRegistry.cs'
WORKSPACE_IDS = 'WorkspaceRegistry.WorkspaceCommands'
WORKSPACE_BINDING = re.compile(
    r'^\s*foreach\s*\( var \( kind, command, _ \) in WorkspaceCommands \)\s*\{\s*'
    r'router\.Register\( command, \(\) => open\( kind \), \(\) => unavailable\( kind \) \);', re.MULTILINE)
WORKSPACE_REGISTRATION = re.compile(
    r'^\s*StudioWorkspaces\.Register\( _commandRouter, SwitchWorkspaceAsync, WorkspaceUnavailable \);', re.MULTILINE)
REFERENCE_BINDINGS = ROOT / 'src/BookProof.References/ReferenceCommandBindings.cs'
ZOTERO_STATE = ROOT / 'src/BookProof.Zotero/Presentation/ZoteroCommandState.cs'
ZOTERO_WORKFLOW = ZOTERO_STATE.with_name('ZoteroConnectionWorkflow.cs')
ZOTERO_PANEL = ROOT / 'src/BookProof.App/Studio/Structure/StudioWindow.ZoteroConnection.cs'
REFERENCE_PANEL = ROOT / 'src/BookProof.App/Studio/References/StudioWindow.ReferenceCommands.cs'
TYPOGRAPHY_COMMANDS = ROOT / 'src/BookProof.Formatting/TypographyCommands.cs'
INLINE_COMMANDS = TYPOGRAPHY_COMMANDS.with_name('InlineFormattingCommands.cs')
FONT_COMMANDS = TYPOGRAPHY_COMMANDS.with_name('FontCommands.cs')
FONT_PANEL = TAB_PANEL.with_name('StudioWindow.Fonts.cs')
SOURCE_FORMATTING_MENU = TYPOGRAPHY_COMMANDS.with_name('SourceFormattingMenu.cs')
INLINE_PANEL = EDITING_PANEL.with_name('StudioWindow.InlineFormatting.cs')
STYLE_COMMANDS = TYPOGRAPHY_COMMANDS.with_name('StyleCommands.cs')
STYLE_PANEL = ROOT / 'src/BookProof.App/Studio/Documents/StudioWindow.Styles.cs'
APPARATUS_COMMANDS = ROOT / 'src/BookProof.RichContent/ApparatusCommands.cs'
APPARATUS_PANEL = EDITING_PANEL.with_name('StudioWindow.Footnotes.cs')
MARKER_COMMANDS = APPARATUS_COMMANDS.with_name('MarkerCommands.cs')
MARKER_PANEL = EDITING_PANEL.parent / 'Pages/StudioWindow.PageMarkers.cs'
LINK_COMMANDS = APPARATUS_COMMANDS.with_name('LinkCommands.cs')
LINK_PANEL = EDITING_PANEL.with_name('StudioWindow.LinkEditing.cs')
IMAGE_COMMANDS = APPARATUS_COMMANDS.with_name('ImageCommands.cs')
IMAGE_PANEL = EDITING_PANEL.with_name('StudioWindow.ImageEditing.cs')
CONTENTS_COMMANDS = ROOT / 'src/BookProof.EpubStructure/ContentsCommands.cs'
STRUCTURE_PANEL = ROOT / 'src/BookProof.App/Studio/Structure/StudioWindow.Metadata.cs'
CONTENTS_PANEL = CONTENTS_COMMANDS.parent / 'Package/EpubStructureEditor.Contents.cs'
PACKAGE_COMMANDS = CONTENTS_COMMANDS.with_name('PackageCommands.cs')
PACKAGE_PANEL = CONTENTS_PANEL.with_name('EpubStructureEditor.cs')
HISTORY_COMMAND = LAYOUT_COMMANDS.parent / 'Dialogs/History/HistoryCommand.cs'
HISTORY_PANEL = HISTORY_COMMAND.with_name('HistoryPanel.cs')
HISTORY_HOST = ROOT / 'src/BookProof.App/Studio/Editing/History/StudioWindow.History.cs'
DRAFT_COMMANDS = LAYOUT_COMMANDS.with_name('DraftCommands.cs')
DRAFT_PANEL = ROOT / 'src/BookProof.App/Studio/Editing/Drafts/StudioWindow.PendingDrafts.cs'
REPORT_COMMANDS = ROOT / 'src/BookProof.Findings/Reports/ValidationReportCommands.cs'
PROJECT_FILES = LAYOUT_COMMANDS.parent / 'Projects/ProjectFileCommands.cs'
PROJECT_MENU = PROJECT_FILES.with_name('ProjectLifecycleCommands.cs')
APPLICATION_MENU = READING_STARTUP.with_name('StudioWindow.ApplicationMenu.cs')
FILE_PANEL = ROOT / 'src/BookProof.App/Studio/Files/StudioWindow.FileOperations.cs'
PANEL_FOCUS = LAYOUT_COMMANDS.with_name('PanelFocusCommands.cs')
PANEL_LAYOUT = LAYOUT_COMMANDS.with_name('PanelLayoutCommands.cs')
PANEL_GROUP = re.compile(
    r'^\s*public static ImmutableArray<PanelCommand> (\w+) \{ get; \} = \[([^\[\];]+)\];', re.MULTILINE)
FOCUS_BINDING = re.compile(
    r'^\s*foreach \( var command in (\w+)\.Concat\( (\w+) \) \)\s*\{\s*'
    r'if \( DefaultPane\( command\.Id \) is \{ \} pane \)\s*\{\s*'
    r'router\.Register\( command\.Id, \(\) => focus\( pane \) \);', re.MULTILINE)
FOCUS_REGISTRATION = re.compile(
    r'^\s*PanelFocusCommands\.Register\( _commandRouter, FocusToolAsync \);', re.MULTILINE)
TABLE_IDS = 'TableEditingCommands.Ids'
CATEGORY_IDS = 'ValidationCategoryCommands.Ids'
CATEGORY_PLACEMENT = re.compile(r'^\s*RibbonIconMenu\([^;\n]*,\s*ValidationCategoryMenu\.Choices\(\)\s*\)', re.MULTILINE)
THEMES = ROOT / 'src/BookProof.UI/Themes/StudioThemes.cs'
CONSTANT = re.compile(r'const string (\w+) = "([a-z0-9-]+)"')
REGISTER = re.compile(r'^[ \t]*(?:\w+[^;{}\r\n]*\)\s*=>\s*)?_commandRouter\.Register\(\s*'
                      r'(\[[^\[\]]*\]|[\w.]+|"[a-z0-9-]+")\s*,', re.MULTILINE)
REGISTER_PAIRS = re.compile(r'^[ \t]*foreach\s*\(\s*var\s*\(\s*(\w+)\s*,\s*\w+\s*\)\s*in\s+new\[\]\s*'
                            r'\{([^{}]+)\}\s*\)\s*\{\s*_commandRouter\.Register\(\s*\1\s*,', re.MULTILINE)
COMMAND_KEY = re.compile(r'"[a-z0-9-]+"|\w+(?:\.\w+)*')


def files(folders):
    for folder in folders:
        for path in sorted(folder.rglob('*.cs')):
            if not GENERATED & set(path.parts):
                yield path


def studio_modules(manifest=COMPOSITION):
    """Follow the full edition's feature imports in the order used by both Studio builds."""
    for item in ET.parse(manifest).iter():
        if item.tag == 'Import':
            yield from studio_modules(manifest.parent / item.attrib['Project'])
        elif item.tag == 'BookProofModuleReference' and 'StudioModule' in item.attrib:
            yield item.attrib['StudioModule']


def module_catalog(sources, manifest=COMPOSITION):
    """Expand the full edition's command modules in startup order, resolving each ID in its declaring type."""
    modules = {namespace[1] + '.' + path.stem: path for path, text in sources.items()
               if 'IStudioCommandModule' in text and (namespace := re.search(r'namespace ([\w.]+);', text))}
    definitions = []
    handlers = {}
    surfaces = {}
    for name in studio_modules(manifest):
        if name not in modules:
            continue
        path = modules[name]
        text = sources[path]
        for command in sorted(set(re.findall(r'\b(\w+)\.CommandId\b', text))):
            owner = path.with_name(command + '.cs')
            identifier = dict(CONSTANT.findall(sources[owner]))['CommandId']
            if re.search(rf'^\s*services\.AddSingleton<IStudioContentCommand, {command}>\(\);', text, re.MULTILINE):
                handlers.setdefault(identifier, []).append(owner)
            text = re.sub(rf'\b{command}\.CommandId\b', f'"{identifier}"', text)
        for surface, identifier in re.findall(r'\( (StudioCommandSurface\.\w+), "([a-z0-9-]+)" \)', text):
            surfaces.setdefault(identifier, set()).add(surface)
        definitions.append(text)
    return '\n'.join(definitions), handlers, surfaces


def installed_references(sources, manifest):
    """The optional provider is reachable only through the offline reference contribution."""
    return ('Vipl.BookProof.References.ReferencesModule' in studio_modules(manifest)
            and re.search(r'^\s*RegisterReferenceCommands\(\);', without_comments(sources[EDITING_STARTUP]), re.MULTILINE))


def reference_handlers(sources, owner, group):
    """Match exact delegate registrations inside the selected action group only."""
    code = without_comments(sources[owner])
    constants = dict(CONSTANT.findall(code))
    body = code.partition(f'public void {group}( RegisterReferenceCommand register,')[2].partition('\n    }')[0]
    return {owner.stem + '.' + key for key in re.findall(r'^\s*register\( (\w+),', body, re.MULTILINE)
            if key in constants}


def bound_reference_commands(sources, manifest=COMPOSITION):
    """An optional assembly gets the exact router method, never a prefix or a UI callback."""
    if not installed_references(sources, manifest):
        return set()
    panel = without_comments(sources[REFERENCE_PANEL])
    if not re.search(r'^\s*ReferenceCommandBindings references = new\(', panel, re.MULTILINE):
        return set()
    result = set()
    for group in ('RegisterLibrary', 'RegisterTools'):
        if re.search(rf'^\s*references\.{group}\( _commandRouter\.Register,', panel, re.MULTILINE):
            result.update(reference_handlers(sources, REFERENCE_BINDINGS, group))
    return result


def bound_zotero_commands(sources, manifest=COMPOSITION):
    """A provider's place in the ribbon is independent of the optional provider installation."""
    if not installed_references(sources, manifest) or 'Vipl.BookProof.Zotero.ZoteroModule' not in studio_modules(manifest):
        return set()
    panel = without_comments(sources[REFERENCE_PANEL])
    if not re.search(r'^\s*RegisterZoteroCommands\(\);', panel, re.MULTILINE):
        return set()
    hook = r'partial void RegisterZoteroCommands\(\)\s*\{\s*ZoteroWorkflow\.Register\( _commandRouter\.Register,'
    forward = (r'public void Register\( RegisterReferenceCommand register, [^)]*\)\s*=>\s*'
               r'State\.Register\( register, revisionUnavailable,')
    if not re.search(hook, without_comments(sources[ZOTERO_PANEL])) or not re.search(
            forward, without_comments(sources[ZOTERO_WORKFLOW])):
        return set()
    return reference_handlers(sources, ZOTERO_STATE, 'Register')


def history_registered(sources):
    """Follow the window's adapter to the exact history dialog command."""
    startup = without_comments(sources[EDITING_STARTUP])
    adapter = without_comments(sources[HISTORY_HOST])
    command = without_comments(sources[HISTORY_COMMAND])
    return bool(re.search(r'^\s*RegisterHistoryCommands\(\);', startup, re.MULTILINE)
                and re.search(r'\bHistoryCommand (\w+) = new\( [^;]+;\s*\1\.Register\( _commandRouter \);', adapter)
                and re.search(r'^\s*router\.Register\( "history", ShowAsync, Unavailable \);', command, re.MULTILINE))


def bound_draft_commands(sources):
    """Drafts belong to the session refresh group. The file picker has a separate startup hook."""
    startup = without_comments(sources[EDITING_STARTUP])
    panel = without_comments(sources[FILE_PANEL])
    if not re.search(r'^\s*_sessionCommands = _commandRouter\.RegisterGroup\( RegisterSessionCommands \);', startup, re.MULTILINE):
        return set()
    group = panel.partition('private void RegisterSessionCommands()')[2].partition('\n    }')[0]
    if not re.search(r'^\s*RegisterDraftActions\(\);', group, re.MULTILINE):
        return set()
    return exact_module_bindings(DRAFT_COMMANDS, sources) if shared_router(sources, DRAFT_COMMANDS, DRAFT_PANEL) else set()


def draft_entries():
    """Undo, Redo and Apply All keep their global shortcuts."""
    for table, category in (('History', 'Edit'), ('Commit', 'EPUB')):
        group = f'DraftCommands.{table}'
        marker = f'.. DraftEntries( {group}, UiText.{category} ),'
        yield marker, (group, [(identifier, category) for identifier in portable_commands(DRAFT_COMMANDS, table)])


def file_entries():
    """Project sources occupy different palette slots and keep their original tone."""
    for table, category, tone in (('Errors', 'Validation', ''), ('Before', 'Compare', ''),
                                  ('After', 'File', ', CommandTone.Accent'), ('Reference', 'Compare', ', CommandTone.Danger'),
                                  ('Project', 'File', ''), ('Remove', 'Compare', '')):
        group = f'ProjectFileCommands.{table}'
        marker = f'.. FileEntries( {group}, {CATEGORY_CATALOGS.get(category, "UiText")}.{category}{tone} ),'
        yield marker, (group, [(identifier, category) for identifier in portable_commands(PROJECT_FILES, table)])


def format_entries():
    """The four toggles keep their keyboard shortcuts through a dedicated catalog projection."""
    group = 'InlineFormattingCommands.Toggles'
    yield f'.. FormatEntries( {group}, DocumentSurfacesText.Font ),', (group, [(identifier, 'Font')
                                                                   for identifier in portable_commands(INLINE_COMMANDS, 'Toggles')])


def bound_project_files(sources, owner=PROJECT_FILES):
    """The file adapter must run at window startup, independent of the session switch group."""
    if not re.search(r'^\s*RegisterFileCommands\(\);', without_comments(sources[EDITING_STARTUP]), re.MULTILINE):
        return set()
    return exact_module_bindings(owner, sources) if shared_router(sources, owner, FILE_PANEL) else set()


def panel_entries():
    """The two default focus groups use literal IDs. Other panels bind their own constants individually."""
    for owner in (PANEL_FOCUS, PANEL_LAYOUT):
        source = without_comments(owner.read_text(encoding='utf-8'))
        constants = dict(CONSTANT.findall(source))
        for table, body in PANEL_GROUP.findall(source):
            group = f'{owner.stem}.{table}'
            category = {'Columns': 'Workspace', 'Ribbon': 'View'}.get(table, 'Panels')
            marker = f'.. PanelEntries( {group}, {CATEGORY_CATALOGS.get(category, "UiText")}.{category} ),'
            keys = re.findall(r'new\( ("[a-z-]+"|\w+), "', body)
            identifiers = [key.strip('"') if key.startswith('"') else constants[key] for key in keys]
            yield marker, (group, [(identifier, category) for identifier in identifiers])


def panel_registration(sources):
    return all(re.search(rf'^\s*{method}\(\);', without_comments(sources[path]), re.MULTILINE)
               for path, method in ((EDITING_STARTUP, 'RegisterWorkspaceCommands'), (WORKSPACE_HOST, 'RegisterPanelCommands')))


def bound_panel_layout(sources):
    if not panel_registration(sources) or not shared_router(sources, PANEL_LAYOUT, WORKSPACE_HOST):
        return set()
    return exact_module_bindings(PANEL_LAYOUT, sources)


def bound_focus_groups(sources):
    """Only the groups reaching the exact-key loop and the actual host call have handlers."""
    code = without_comments(sources[PANEL_FOCUS])
    binding = FOCUS_BINDING.search(code)
    if not binding or dict(CONSTANT.findall(code)).get('Prefix') != 'focus-':
        return set()
    if not panel_registration(sources) or not FOCUS_REGISTRATION.search(without_comments(sources[WORKSPACE_HOST])):
        return set()
    return {'PanelFocusCommands.' + group for group in binding.groups()}


def bound_automation_commands(sources):
    """Count exact module bindings only when the plan adapter passes the shared router to that group."""
    if not any(re.search(r'^\s*RegisterAutomationCommands\(\);', without_comments(text), re.MULTILINE)
               for path, text in sources.items() if path.name.startswith('StudioWindow.') and 'RegisterAutomationCommands' in text):
        return set()
    panel = without_comments(sources[AUTOMATION_PANEL])
    binding = re.search(r'\bAutomationCommands (\w+) = new\( [^;]+;\s*_automationCommands = \1\.Register\( _commandRouter,', panel)
    if not binding:
        return set()
    return exact_module_bindings(AUTOMATION_COMMANDS, sources)


def exact_module_bindings(owner, sources):
    """Only direct registrations of constants from this module can count for its commands."""
    code = without_comments(sources[owner])
    constants = dict(CONSTANT.findall(code))
    return {owner.stem + '.' + key for key in re.findall(r'^\s*router\.Register\( (\w+),', code, re.MULTILINE)
            if key in constants}


def reading_startup(sources):
    if re.search(r'^\s*RegisterBookmarkCommands\(\);', without_comments(sources[READING_STARTUP]), re.MULTILINE):
        return without_comments(sources[BOOKMARK_PANEL])
    return ''


def reading_tool_registered(sources, owner):
    """Follow the shell's shared registry into the standalone reader."""
    call = 'Reader.RegisterCommands( _commandRouter, UiText.Lookup );'
    if not re.search(r'^\s*' + re.escape(call), reading_startup(sources), re.MULTILINE):
        return False
    code = without_comments(sources[READING_TOOLS])
    return bool(re.search(r'public void RegisterCommands<T>\( CommandRegistry<T> router,', code)
                and shared_router(sources, owner, READING_TOOLS, 'router'))


def bound_reading_commands(sources):
    """The default reading panel wires both groups regardless of the optional ribbon layout."""
    for owner in (BOOKMARK_COMMANDS, ANNOTATION_COMMANDS):
        if reading_tool_registered(sources, owner):
            yield owner, exact_module_bindings(owner, sources)


def bound_reading_controls(sources):
    """Only count registrations reachable through the actual Reading adapters."""
    if reading_tool_registered(sources, DISPLAY_COMMANDS):
        yield DISPLAY_COMMANDS, exact_module_bindings(DISPLAY_COMMANDS, sources)
    startup = reading_startup(sources)
    for owner, panel, call in ((SOURCE_PAGES, PAGE_CONTROLS, '_commandRouter.RegisterContentGroup( RegisterSourcePages );'),
                               (READING_NAVIGATION, READING_CONTROLS, '_commandRouter.RegisterContentGroup( RegisterReadingRibbonCommands );')):
        if re.search(r'^\s*' + re.escape(call), startup, re.MULTILINE) and shared_router(sources, owner, panel):
            yield owner, exact_module_bindings(owner, sources)


def editing_subscription(sources, *calls):
    """Editing adapters receive content notifications only through the registered startup group."""
    start = (EDITING_STARTUP, '_commandRouter.RegisterContentGroup( RegisterEditingCommands );')
    return all(re.search(r'^\s*' + re.escape(call), without_comments(sources[path]), re.MULTILINE)
               for path, call in (start, *calls))


def editing_adapter(sources, owner, panel, *calls):
    """Follow the feature instance passed the shared editing router."""
    if not editing_subscription(sources, *calls or [(EDITING_PANEL, f'Register{owner.stem}();')]):
        return False
    return shared_router(sources, owner, panel)


def shared_router(sources, owner, panel, router='_commandRouter'):
    return bool(re.search(rf'\b{owner.stem} (\w+) = new\( [^;]+;\s*\1\.Register\( {router},', without_comments(sources[panel])))


def bound_editing_commands(sources, owner, panel):
    """Count exact handlers only when the module uses the live editing router."""
    return exact_module_bindings(owner, sources) if editing_adapter(sources, owner, panel) else set()


def bound_table_commands(sources):
    """Only a complete walk over the same action list as the dialog can register all twelve keys."""
    if not editing_adapter(sources, TABLE_COMMANDS, TABLE_PANEL):
        return False
    return binds_every_id(sources[TABLE_COMMANDS], 'Actions')


def binds_every_id(source, table):
    return bool(re.search(rf'foreach \( var (\w+) in {table} \)\s*\{{\s*router\.Register\( \1\.Id,', without_comments(source)))


def bound_pdf_commands(sources):
    """Scan commands are independent of the Compare layout and must reach the shared router."""
    start = without_comments(sources[EDITING_STARTUP])
    if not re.search(r'^\s*RegisterPdfCommands\(\);', start, re.MULTILINE) or not shared_router(sources, PDF_COMMANDS, PDF_PANEL):
        return set()
    return exact_module_bindings(PDF_COMMANDS, sources)


def bound_layout_commands(sources):
    """#646. The workspace layout picker places rows but Shell owns both presets and work modes."""
    for path, method in ((EDITING_STARTUP, 'RegisterWorkspaceCommands'), (LAYOUT_PANEL, 'RegisterLayoutCommands')):
        if not re.search(rf'^\s*{method}\(\);', without_comments(sources[path]), re.MULTILINE):
            return set()
    if not shared_router(sources, LAYOUT_COMMANDS, LAYOUT_PANEL):
        return set()
    return exact_module_bindings(LAYOUT_COMMANDS, sources)


def comparison_registration(sources, command):
    for path, method in ((EDITING_STARTUP, 'RegisterComparisonCommands'), (PROBLEM_STARTUP, command)):
        if not re.search(rf'^\s*{method}\(\);', without_comments(sources[path]), re.MULTILINE):
            return False
    return True


def comparison_group(sources, owner, panel, registration):
    """Only bindings reached through the comparison startup on the shared router count."""
    if not comparison_registration(sources, registration) or not shared_router(sources, owner, panel):
        return set()
    return exact_module_bindings(owner, sources)


def bound_comparison_commands(sources):
    return comparison_group(sources, COMPARISON_COMMANDS, COMPARISON_PANEL, 'RegisterComparisonOptionCommands')


def bound_comparison_tools(sources):
    return comparison_group(sources, COMPARISON_TOOLS, TOOL_PANEL, 'RegisterComparisonTools')


def review_group(sources, owner, panel, registration, field):
    """The comparison startup keeps each registered group of commands for availability updates."""
    if not comparison_registration(sources, registration):
        return set()
    pattern = rf'\b{owner.stem} (\w+) = new\( [^;]+;\s*{field} = \1\.Register\( _commandRouter,'
    if not re.search(pattern, without_comments(sources[panel])):
        return set()
    return exact_module_bindings(owner, sources)


def bound_review_commands(sources):
    return review_group(sources, REVIEW_COMMANDS, REVIEW_PANEL, 'RegisterDecisionCommands', '_decisionCommands')


def bound_queue_commands(sources):
    return review_group(sources, QUEUE_COMMANDS, PROBLEM_STARTUP, 'RegisterChangeNavigation', '_changeNavigationCommands')


def bound_sync_commands(sources):
    """Mode and pane choices must register every option. Sync now and smoothing require exact bindings."""
    start = without_comments(sources[EDITING_STARTUP])
    if not re.search(r'^\s*RegisterSynchronizationCommands\(\);', start, re.MULTILINE) or not shared_router(sources, SYNC_COMMANDS, SYNC_PANEL):
        return set()
    code = without_comments(sources[SYNC_COMMANDS])
    result = exact_module_bindings(SYNC_COMMANDS, sources)
    for table in ('Modes', 'Groups'):
        if not binds_every_id(code, table):
            continue
        entries = re.search(rf'> {table} {{ get; }} = \[(.*?)\];', code, re.DOTALL)
        if entries:
            result.update(SYNC_COMMANDS.stem + '.' + key for key in re.findall(r'^\s*new\( (\w+),', entries[1], re.MULTILINE))
    return result


def bound_epub_file_commands(sources):
    """EPUB file commands are independent of the Structure layout and must reach the shared router."""
    start = without_comments(sources[EDITING_STARTUP])
    if not re.search(r'^\s*RegisterFileStructureCommands\(\);', start, re.MULTILINE) or not shared_router(sources, EPUB_COMMANDS, EPUB_PANEL):
        return set()
    return exact_module_bindings(EPUB_COMMANDS, sources)


def bound_document_views(sources, owner=VIEW_COMMANDS):
    """Source and document preferences share the same startup registration as the three editor modes."""
    if not re.search(r'^\s*RegisterDocumentViewCommands\(\);', without_comments(sources[EDITING_STARTUP]), re.MULTILINE):
        return set()
    return exact_module_bindings(owner, sources) if shared_router(sources, owner, VIEW_PANEL) else set()


def bound_tab_commands(sources):
    """The workspace registers both the tab navigation group and the separate pin entry."""
    for path, method in ((EDITING_STARTUP, 'RegisterWorkspaceCommands'), (WORKSPACE_HOST, 'RegisterDocumentTabCommands')):
        if not re.search(rf'^\s*{method}\(\);', without_comments(sources[path]), re.MULTILINE):
            return set()
    return exact_module_bindings(TAB_COMMANDS, sources) if shared_router(sources, TAB_COMMANDS, TAB_PANEL) else set()


def source_registration(sources, owner):
    """Code actions register directly on the window, outside the content subscription."""
    start = without_comments(sources[EDITING_STARTUP])
    return bool(re.search(r'^\s*RegisterSourceCommands\(\);', start, re.MULTILINE) and shared_router(sources, owner, SOURCE_PANEL))


def bound_source_commands(sources):
    return source_registration(sources, SOURCE_COMMANDS) and binds_every_id(sources[SOURCE_COMMANDS], 'Definitions')


def bound_source_bindings(sources, owner):
    return exact_module_bindings(owner, sources) if source_registration(sources, owner) else set()


def bound_source_transforms(sources):
    return exact_module_bindings(SOURCE_TRANSFORMS, sources) if source_registration(sources, SOURCE_TRANSFORMS) else set()


def bound_typography_commands(sources):
    if not editing_adapter(sources, TYPOGRAPHY_COMMANDS, TYPOGRAPHY, (EDITING_PANEL, 'RegisterTypographyCommands();')):
        return set()
    return exact_module_bindings(TYPOGRAPHY_COMMANDS, sources)


def startup_adapter(sources, owner, panel, method):
    """Follow an adapter that the window calls once at startup, outside the content refresh group."""
    if not re.search(rf'^\s*{method}\(\);', without_comments(sources[EDITING_STARTUP]), re.MULTILINE):
        return set()
    return exact_module_bindings(owner, sources) if shared_router(sources, owner, panel) else set()


def bound_apparatus_commands(sources):
    """The note and index adapter runs once at window startup, outside the content refresh group."""
    return startup_adapter(sources, APPARATUS_COMMANDS, APPARATUS_PANEL, 'RegisterFootnoteCommands')


def bound_marker_commands(sources):
    """Page markers, breaks and anchors register once at window startup, like notes."""
    return startup_adapter(sources, MARKER_COMMANDS, MARKER_PANEL, 'RegisterPageMarkerCommands')


def bound_contents_commands(sources):
    """The navigation document commands and the structure overview register once at window startup."""
    if not re.search(r'^\s*RegisterContentsCommands\(\);', without_comments(sources[EDITING_STARTUP]), re.MULTILINE):
        return set()
    return structure_bindings(sources, CONTENTS_COMMANDS, CONTENTS_PANEL, 'Contents', 'Contents')


def structure_bindings(sources, owner, editor, adapter, group):
    # Follow the exact router from the Studio adapter through the package editor to its command group.
    hook = rf'private void Register{adapter}Commands\(\)\s*=>\s*StructureEditor\.Register{group}\( _commandRouter \);'
    if not re.search(hook, without_comments(sources[STRUCTURE_PANEL])):
        return set()
    signature = rf'public void Register{group}<T>\( CommandRegistry<T> router \) where T : ICommandDeclaration\s*'
    call = (r'\{\s*ContentsCommands (\w+) = new\( [^;]+;\s*\1\.Register\( router,'
            if owner == CONTENTS_COMMANDS else r'=>\s*package\.Register\( router,')
    if not re.search(signature + call, without_comments(sources[editor])):
        return set()
    return exact_module_bindings(owner, sources)


def bound_style_commands(sources):
    """The style library and the selection commands register at window startup as two groups the module refreshes separately."""
    return startup_adapter(sources, STYLE_COMMANDS, STYLE_PANEL, 'RegisterStyleCommands')


def bound_package_commands(sources):
    """Metadata, the cover and the manifest refresh with the session group, like drafts."""
    startup = without_comments(sources[EDITING_STARTUP])
    if not re.search(r'^\s*_sessionCommands = _commandRouter\.RegisterGroup\( RegisterSessionCommands \);', startup, re.MULTILINE):
        return set()
    group = without_comments(sources[FILE_PANEL]).partition('private void RegisterSessionCommands()')[2].partition('\n    }')[0]
    if not re.search(r'^\s*RegisterMetadataCommands\(\);', group, re.MULTILINE):
        return set()
    return structure_bindings(sources, PACKAGE_COMMANDS, PACKAGE_PANEL, 'Metadata', 'Package')


def bound_object_commands(sources):
    """Links and images each have their own adapter in the shared editing group."""
    for owner, panel in ((LINK_COMMANDS, LINK_PANEL), (IMAGE_COMMANDS, IMAGE_PANEL)):
        if editing_adapter(sources, owner, panel):
            yield owner, exact_module_bindings(owner, sources)


def bound_proofing_corrections(sources):
    """Edits use the same router as the list, with separate exact command declarations."""
    if not editing_adapter(sources, CORRECTION_COMMANDS, CORRECTION_PANEL,
                           (EDITING_PANEL, 'RegisterTypographyCommands();'), (TYPOGRAPHY, 'RegisterProofingCorrections();')):
        return set()
    return exact_module_bindings(CORRECTION_COMMANDS, sources)


def bound_proofing_scans(sources):
    """The scan adapter belongs to the shared content subscription alongside result navigation."""
    if not editing_adapter(sources, PROOFING_SCAN, SCAN_PANEL,
                           (EDITING_PANEL, 'RegisterTypographyCommands();'), (TYPOGRAPHY, 'RegisterProofingScans();')):
        return set()
    return exact_module_bindings(PROOFING_SCAN, sources)


def bound_proofing_settings(sources):
    """Proofing settings are a separate editing subscription from result navigation."""
    if not editing_adapter(sources, PROOFING_SETTINGS, PROOFING_OPTIONS,
                           (EDITING_PANEL, 'RegisterTypographyCommands();'), (TYPOGRAPHY, 'RegisterProofingSettings();')):
        return set()
    return exact_module_bindings(PROOFING_SETTINGS, sources)


def bound_proofing_commands(sources):
    """Trace the editing content group to the actual navigation adapter on the shared router."""
    if not editing_subscription(sources, (EDITING_PANEL, 'RegisterTypographyCommands();'), (TYPOGRAPHY, 'RegisterProofingNavigation();')):
        return set()
    adapter = without_comments(sources[PROOFING_PANEL])
    if not re.search(r'\bProofingCommands ProofingTools =>', adapter) or not re.search(
            r'\bvoid RegisterProofingNavigation\(\) => ProofingTools\.Register\( _commandRouter,', adapter):
        return set()
    return exact_module_bindings(PROOFING_COMMANDS, sources)


def bound_problem_navigation(sources):
    """Require both the startup subscription and its adapter to the displayed list."""
    startup = without_comments(sources[PROBLEM_STARTUP])
    if not re.search(r'^\s*' + re.escape(PROBLEM_GROUP), startup, re.MULTILINE):
        return set()
    panel = without_comments(sources[PROBLEM_PANEL])
    if not re.search(r'\bProblemNavigationCommands (\w+) = new\( [^;]+;\s*'
                     r'\1\.Register\( _commandRouter, StepProblemAsync \);', panel):
        return set()
    return exact_module_bindings(PROBLEM_NAVIGATION, sources)


def validation_registration(sources):
    """The Review startup subscribes the Problems panel, which also binds the validation ribbon."""
    for path, step in ((PROBLEM_STARTUP, PROBLEM_GROUP), (PROBLEM_PANEL, 'RegisterValidationRibbonCommands();')):
        if not re.search(r'^\s*' + re.escape(step), without_comments(sources[path]), re.MULTILINE):
            return ''
    return without_comments(sources[FILTER_RIBBON])


def bound_validation_runs(sources):
    """Only the run controls bound to the desktop router can supply their exact command IDs."""
    if not re.search(r'^\s*ValidationRunCommands\.Register\( _commandRouter,', validation_registration(sources), re.MULTILINE):
        return set()
    return exact_module_bindings(VALIDATION_RUNS, sources)


def bound_filter_commands(sources):
    """Only complete loops on the shared Problems router prove handler coverage."""
    ribbon = validation_registration(sources)
    if not re.search(r'^\s*ProblemFilterCommands\.Register\( _commandRouter, _problems, RevisionUnavailable \);', ribbon, re.MULTILINE):
        return set()
    groups = {'Severities': SEVERITY_IDS, 'ValidationCategoryCommands.Commands': CATEGORY_IDS}
    code = without_comments(sources[FILTER_COMMANDS])
    return {groups[table] for _, table in FILTER_BINDING.findall(code)}


def portable_commands(path, table=None):
    """Resolve a constant ID alongside its title key and optional icon, in palette order."""
    code = without_comments(path.read_text(encoding='utf-8'))
    ids = dict(CONSTANT.findall(code))
    if table:
        code = code.split(f'> {table} {{ get; }} = [', 1)[1].split('];', 1)[0]
    # #649. A module that owns its catalog names the title as nameof( Catalog.Key ) instead of a host key.
    entries = re.findall(r'^\s*\( (\w+), (?:"\w+"|nameof\( [\w.]+ \))(?:, "[a-z0-9-]+")? \)', code, re.MULTILINE)
    return [ids[key] for key in entries]


def feature_entries():
    """Resolve each group at its palette position, preserving its content refresh policy."""
    for owner, table, category, refresh in ((LIST_COMMANDS, 'Definitions', 'Paragraph', False),
                                            (REPORT_COMMANDS, 'Definitions', 'EPUB', False),
                                            (PROJECT_MENU, 'Definitions', 'File', False),
                                            (PDF_COMMANDS, 'Appearance', 'PDF', False),
                                            (PDF_COMMANDS, 'Verification', 'Compare', False),
                                            (PDF_COMMANDS, 'Reference', 'PDF', False),
                                            (PDF_COMMANDS, 'Clear', 'PDF', False),
                                            (PDF_COMMANDS, 'Sources', 'Compare', False),
                                            (PDF_COMMANDS, 'Pages', 'PDF', False),
                                            (PDF_COMMANDS, 'Tools', 'PDF', False),
                                            (PDF_COMMANDS, 'RemoveAnchors', 'PDF', False),
                                            (QUEUE_COMMANDS, 'Grouping', 'Compare', False),
                                            (QUEUE_COMMANDS, 'Skipping', 'Compare', False),
                                            (QUEUE_COMMANDS, 'Reset', 'Compare', False),
                                            (LAYOUT_COMMANDS, 'Presets', 'Workspace', False),
                                            (LAYOUT_COMMANDS, 'Editing', 'Workspace', False),
                                            (LAYOUT_COMMANDS, 'Comparison', 'Workspace', False),
                                            (LAYOUT_COMMANDS, 'TwoSources', 'Compare', False),
                                            (LAYOUT_COMMANDS, 'ThreeSources', 'Compare', False),
                                            (COMPARISON_TOOLS, 'Analysis', 'Compare', False),
                                            (COMPARISON_TOOLS, 'Appearance', 'Compare', False),
                                            (COMPARISON_TOOLS, 'Reports', 'Compare', False),
                                            (COMPARISON_COMMANDS, 'Normalization', 'Compare', False),
                                            (COMPARISON_COMMANDS, 'Content', 'Compare', False),
                                            (COMPARISON_COMMANDS, 'Differences', 'Compare', False),
                                            (REVIEW_COMMANDS, 'Selection', 'Compare', False),
                                            (REVIEW_COMMANDS, 'Corrections', 'Compare', False),
                                            (SYNC_COMMANDS, 'Scrolling', 'Sync', False),
                                            (EPUB_COMMANDS, 'Insert', 'Insert', True),
                                            (EPUB_COMMANDS, 'Files', 'EPUB', False),
                                            (SOURCE_LANGUAGE, 'Selection', 'Language', False),
                                            (SOURCE_LANGUAGE, 'Detection', 'Review', True),
                                            (SOURCE_LANGUAGE, 'Root', 'Language', False),
                                            (SOURCE_COMPLETION, 'Typing', 'Source', False),
                                            (SOURCE_COMPLETION, 'Styles', 'EPUB', True),
                                            (APPARATUS_COMMANDS, 'Indexes', 'RibbonReferences', True),
                                            (APPARATUS_COMMANDS, 'Footnotes', 'Edit', True),
                                            (APPARATUS_COMMANDS, 'Removal', 'Footnote', True),
                                            (APPARATUS_COMMANDS, 'Numbering', 'Footnote', False),
                                            (APPARATUS_COMMANDS, 'Endnotes', 'Insert', True),
                                            (APPARATUS_COMMANDS, 'Entries', 'Insert', True),
                                            (MARKER_COMMANDS, 'Pages', 'Edit', True),
                                            (MARKER_COMMANDS, 'Breaks', 'Insert', True),
                                            (MARKER_COMMANDS, 'Targets', 'Insert', True),
                                            (CONTENTS_COMMANDS, 'Pages', 'EPUB', True),
                                            (CONTENTS_COMMANDS, 'Editing', 'EPUB', True),
                                            (CONTENTS_COMMANDS, 'Structure', 'EPUB', False),
                                            (CONTENTS_COMMANDS, 'Generation', 'EPUB', True),
                                            (PACKAGE_COMMANDS, 'Assets', 'EPUB', False),
                                            (PACKAGE_COMMANDS, 'Description', 'EPUB', False),
                                            (LINK_COMMANDS, 'Editing', 'Edit', False),
                                            (LINK_COMMANDS, 'References', 'Insert', False),
                                            (IMAGE_COMMANDS, 'Editing', 'Edit', False),
                                            (IMAGE_COMMANDS, 'Layout', 'Image', False),
                                            (STYLE_COMMANDS, 'Editing', 'Styles', False),
                                            (STYLE_COMMANDS, 'Library', 'Styles', False),
                                            (INLINE_COMMANDS, 'Removal', 'Edit', False),
                                            (FONT_COMMANDS, 'Definitions', 'Font', False),
                                            (INK_COMMANDS, 'Definitions', 'RibbonAnnotations', False),
                                            (INLINE_COMMANDS, 'Painter', 'Edit', False),
                                            (INLINE_COMMANDS, 'Scripts', 'Font', False),
                                            (TYPOGRAPHY_COMMANDS, 'Corrections', 'Edit', False),
                                            (TYPOGRAPHY_COMMANDS, 'Tools', 'TypographyGroup', False),
                                            (TYPOGRAPHY_COMMANDS, 'Characters', 'Edit', False),
                                            (DRAFT_COMMANDS, 'Selection', 'EPUB', True),
                                            (DRAFT_COMMANDS, 'List', 'Source', False),
                                            (DRAFT_COMMANDS, 'Reset', 'EPUB', True),
                                            (SOURCE_TRANSFORMS, 'Formatting', 'EPUB', False),
                                            (SOURCE_TRANSFORMS, 'Tags', 'EPUB', False),
                                            (SOURCE_TRANSFORMS, 'Options', 'Source', False),
                                            (VIEW_COMMANDS, 'Wrap', 'Source', False),
                                            (VIEW_COMMANDS, 'Preferences', 'View', False),
                                            (VIEW_COMMANDS, 'Defaults', 'View', False),
                                            (FLOW_COMMANDS, 'Layout', 'View', False),
                                            (VIEW_COMMANDS, 'Editors', 'View', False),
                                            (TAB_COMMANDS, 'Pinning', 'Workspace', False),
                                            (PANE_COMMANDS, 'Definitions', 'Workspace', False),
                                            (BOOKMARK_COMMANDS, 'Definitions', 'View', True),
                                            (ANNOTATION_COMMANDS, 'Creation', 'RibbonAnnotations', True),
                                            (DISPLAY_COMMANDS, 'Visibility', 'RibbonAnnotations', False),
                                            (DISPLAY_COMMANDS, 'Margins', 'RibbonAnnotations', False),
                                            (BOOK_NAVIGATION, 'History', 'View', False),
                                            (BOOK_NAVIGATION, 'References', 'RibbonReferences', True),
                                            (BOOK_NAVIGATION, 'BookPanel', 'Panels', False),
                                            (BOOK_NAVIGATION, 'NotesPanel', 'RibbonReferences', False),
                                            (SOURCE_PAGES, 'Definitions', 'View', False),
                                            (READING_NAVIGATION, 'Definitions', 'RibbonReading', False),
                                            (ANNOTATION_COMMANDS, 'Selection', 'RibbonAnnotations', True),
                                            (CORRECTION_COMMANDS, 'Exclusions', 'Review', False),
                                            (CORRECTION_COMMANDS, 'Actions', 'Review', False),
                                            (PROOFING_SCAN, 'Cleanup', 'Review', False),
                                            (PROOFING_SCAN, 'Providers', 'Review', False),
                                            (PROOFING_SETTINGS, 'Preferences', 'Review', False),
                                            (PROOFING_SETTINGS, 'Files', 'RibbonDictionaries', False),
                                            (PROOFING_SETTINGS, 'Terms', 'Review', False),
                                            (PROOFING_SETTINGS, 'Exceptions', 'Review', False),
                                            (PROOFING_COMMANDS, 'Panel', 'Review', False),
                                            (PROOFING_COMMANDS, 'Steps', 'Review', False)):
        group = f'{owner.stem}.{table}'
        argument = ', true' if refresh else ''
        marker = f'.. FeatureEntries( {group}, {CATEGORY_CATALOGS.get(category, "UiText")}.{category}{argument} ),'
        yield marker, (group, [(identifier, category) for identifier in portable_commands(owner, table)])


def projected_commands():
    """Read the ID lists used by the picker and menu adapters, including the named category reset."""
    layouts = without_comments(WORKSPACES.read_text(encoding='utf-8'))
    adapter = without_comments(WORKSPACE_ADAPTER.read_text(encoding='utf-8'))
    entries = layouts.split('[] WorkspaceCommands =', 1)[1].split('];', 1)[0]
    if 'WorkspaceRegistry.Definitions.Select( entry =>' not in adapter or 'Array.AsReadOnly( WorkspaceCommands )' not in layouts:
        entries = ''
    workspaces = re.findall(r'^\s*\( WorkspaceKind\.\w+, "([a-z0-9-]+)", "[a-z0-9-]+" \)', entries, re.MULTILINE)
    actions = TABLE_ACTIONS.read_text(encoding='utf-8')
    commands = without_comments(FILTER_COMMANDS.read_text(encoding='utf-8'))
    severities = re.findall(r'^\s*\( "([a-z0-9-]+)", (?:null|FindingLevel\.\w+), "\w+", "[a-z0-9-]+" \)', commands, re.MULTILINE)
    menu = CATEGORY_MENU.read_text(encoding='utf-8')
    constants = dict(CONSTANT.findall(commands))
    table_source = without_comments(TABLE_COMMANDS.read_text(encoding='utf-8'))
    tables = re.findall(r'^\s*new\( "([a-z0-9-]+)", TableOperation\.', table_source, re.MULTILINE)
    navigation = without_comments(SOURCE_COMMANDS.read_text(encoding='utf-8'))
    source_ids = re.findall(r'^\s*new\( "([a-z0-9-]+)", SourceAction\.', navigation, re.MULTILINE)
    if 'TableCommands.Actions.Select( command => new TableAction( command ) )' not in without_comments(actions):
        tables = []
    choices = re.findall(r'^\s*\( ("[a-z0-9-]+"|\w+), (?:null|ValidationRuleFamily\.\w+) \)', commands, re.MULTILINE)
    filters = [key.strip('"') if key.startswith('"') else constants[key] for key in choices]

    def projection(source, ids):
        category = re.search(r'(?:UiText|ControlsText|DocumentSurfacesText|ReadingText|ShellText)\.(\w+),\s*(?:ProblemShortcut\( command\.Id \), )?Icon:', source)[1]
        return [(key, category) for key in ids]

    return {
        **dict(draft_entries()),
        **dict(file_entries()),
        **dict(format_entries()),
        **dict(panel_entries()),
        **dict(feature_entries()),
        '.. StudioWorkspaces.Definitions,': (WORKSPACE_IDS, projection(adapter, workspaces)),
        AUTOMATION_PROJECTION: ('AutomationCommands.Definitions', projection(AUTOMATION_PROJECTION, portable_commands(AUTOMATION_COMMANDS))),
        REFERENCE_PROJECTION: ('ReferenceSourceCommands.Definitions', projection(REFERENCE_PROJECTION, portable_commands(REFERENCE_SOURCES))),
        '.. TableEditingCommands.Definitions,': (TABLE_IDS, projection(actions, tables)),
        COMPLETION_PROJECTION: ('SourceCompletionCommands.Manual', [(key, 'EPUB') for key in portable_commands(SOURCE_COMPLETION, 'Manual')]),
        SOURCE_PROJECTION: (SOURCE_IDS, [(key, 'Source') for key in source_ids]),
        QUEUE_PROJECTION: ('ChangeQueueCommands.Navigation', [(key, 'Compare') for key in portable_commands(QUEUE_COMMANDS, 'Navigation')]),
        SCAN_PROJECTION: ('ProofingScanCommands.Combined', [(key, 'Review') for key in portable_commands(PROOFING_SCAN, 'Combined')]),
        REVIEW_PROJECTION: ('ReviewCommands.Acceptance', [(key, 'Compare') for key in portable_commands(REVIEW_COMMANDS, 'Acceptance')]),
        SYNC_PROJECTION: ('SyncCommands.Alignment', [(key, 'Synchronization') for key in portable_commands(SYNC_COMMANDS, 'Alignment')]),
        TAB_PROJECTION: ('DocumentTabCommands.Navigation', [(key, 'Documents') for key in portable_commands(TAB_COMMANDS, 'Navigation')]),
        PROBLEM_PROJECTION: ('ProblemNavigationCommands.Definitions', projection(PROBLEM_PROJECTION, portable_commands(PROBLEM_NAVIGATION))),
        SEVERITY_PROJECTION: (SEVERITY_IDS, projection(SEVERITY_PROJECTION, severities)),
        '.. ValidationCategoryMenu.Definitions(),': (CATEGORY_IDS, projection(menu, filters)),
        RUN_PROJECTION: ('ValidationRunCommands.Definitions', projection(RUN_PROJECTION, portable_commands(VALIDATION_RUNS))),
    }


def catalog(module_definitions, projections=None):
    """The identifiers of the catalog in its order, each with the name of its category resource."""
    source = CATALOG.read_text(encoding='utf-8')
    for marker, path in CATALOG_PARTS.items():
        source = source.replace(marker, path.read_text(encoding='utf-8'))
    source = source.replace(MODULE_DEFINITIONS, module_definitions)
    if projections is None:
        projections = projected_commands()
    # Expand at the spread site. Appending at the end would change the palette's order.
    split = '(' + '|'.join(map(re.escape, projections)) + ')'
    result = []
    for part in re.split(split, source):
        result.extend(projections[part][1] if part in projections else DEFINITION.findall(part))
    return result


# Only flat, typed data declarations are evidence. Leave expressions we cannot prove to the coverage check.
TUPLE_TABLE = re.compile(
    r'^\s*(?:(?:private|internal) static readonly |public static )'
    r'(?:ImmutableArray<)?\(([\w ,]+)\)(?:\[\]|>) (\w+)(?: \{ get; \})? =\s*\[([^;\[\]]*)\];',
    re.MULTILINE)
REGISTER_LOOP = re.compile(
    r'^\s*foreach \( var \( ([\w ,]+) \) in (\w+) \)\s*\{\s*_commandRouter\.Register\( (\w+),', re.MULTILINE)
SELECT_IDS = re.compile(r'([\w.]+)\.Select\( (\w+) => \2\.(Id|Command) \)')


class CommandTable(NamedTuple):
    column: str
    index: int
    ids: set[str]


def tuple_commands(source):
    """Pair the exact ID field with its position and the literal IDs of its table."""
    for columns, name, body in TUPLE_TABLE.findall(source):
        fields = [field.strip() for field in columns.split(',')]
        values = [[value.strip() for value in row.split(',')] for row in re.findall(r'\(([^()]+)\)', body)]
        if not values or re.sub(r'\([^()]+\)', '', body).strip(' ,\n\t'):
            continue
        for index, field in enumerate(fields):
            if field not in ('string Command', 'string Id'):
                continue
            if all(len(row) == len(fields) and re.fullmatch(r'"[a-z0-9-]+"', row[index]) for row in values):
                yield name, CommandTable(field.split()[1], index, {row[index] for row in values})


def table_keys(source, spreads, shared):
    """A local table must reach this file's router, using the complete table and the actual ID column."""
    tables = dict(tuple_commands(source))
    for variables, table, key in REGISTER_LOOP.findall(source):
        if table not in tables:
            continue
        entry = tables[table]
        fields = [field.strip() for field in variables.split(',')]
        if entry.index < len(fields) and fields[entry.index] == key and key != '_':
            yield from entry.ids

    for name, body in re.findall(r'^\s*private static readonly Dictionary<string, [\w?]+> (\w+) = new\([^;]*?\)\s*\{([^{}]+)\};',
                                 source, re.MULTILINE):
        if name + '.Keys' in spreads:
            yield from re.findall(r'^\s*\[ ("[a-z0-9-]+") \] = ', body, re.MULTILINE)

    for name, body in re.findall(r'^\s*private static readonly ImmutableArray<string> (\w+) = \[([^;\[\]]+)\];',
                                 source, re.MULTILINE):
        if name not in spreads:
            continue
        constants = dict(CONSTANT.findall(source))
        for value in body.split(','):
            key = value.strip()
            if re.fullmatch(r'"[a-z0-9-]+"', key):
                yield key
            elif key in constants:
                yield f'"{constants[key]}"'

    for spread in spreads:
        if selected := SELECT_IDS.fullmatch(spread):
            name, _, column = selected.groups()
            target = tables.get(name) or shared.get(name)
            if target and target.column == column:
                yield from target.ids


def registration_keys(source, shared=None):
    """Only literal, constant or complete projected key lists in the first argument prove registration."""
    keys = set()
    spreads = set()
    if '_commandRouter.Register(' not in source:
        return keys
    for argument in REGISTER.findall(source):
        for value in argument.strip('[]').split(','):
            key = value.strip()
            if COMMAND_KEY.fullmatch(key):
                keys.add(key)
            elif key.startswith('.. '):
                spreads.add(key[3:])
    keys.update(spreads.intersection((CATEGORY_IDS,)))
    keys.update(table_keys(source, spreads, shared or {}))
    # A single declaration may contain several constants. Resolve additional names in their own file only.
    for declaration in re.findall(r'^\s*private const string ([^;]+);', source, re.MULTILINE):
        for name, literal in re.findall(r',\s*(\w+) = ("[a-z0-9-]+")', declaration):
            if name in keys:
                keys.add(literal)
    # A tuple list proves its literal keys only if the loop registers its first field under that same variable.
    for _, pairs in REGISTER_PAIRS.findall(source):
        keys.update(re.findall(r'^\s*\(\s*("[a-z0-9-]+")\s*,', pairs, re.MULTILINE))
    return keys


def without_comments(source):
    return re.sub(r'//[^\n]*|/\*.*?\*/', '', source, flags=re.DOTALL)


def ribbon_targets(source):
    """A portable button names the command first. Localized menu choices name it after the caption."""
    if 'RibbonButton' not in source and 'RibbonChoiceMenu' not in source:
        return set()
    code = without_comments(source)
    keys = set(re.findall(r'\bnew\s+RibbonButton\(\s*("[a-z0-9-]+"|\w+\.\w+)\s*,', code))
    choice = r'\(\s*text\(\s*"\w+"\s*\)\s*,\s*("[a-z0-9-]+"|\w+\.\w+)\s*\)'
    menu = r'\bnew\s+RibbonChoiceMenu\(\s*text\(\s*"\w+"\s*\)\s*,\s*"[\w-]+"\s*,\s*'
    for match in re.finditer(menu + '(' + choice + r'(?:\s*,\s*' + choice + r')*)\s*\)', code):
        keys.update(re.findall(choice, match[1]))
    return keys


def placement_targets(source):
    """Menu and panel registrations name the destination first, then the command. Never count the label."""
    if 'PanelPlacement' not in source and 'MenuPlacement' not in source:
        return set()
    code = without_comments(source)
    return set(re.findall(r'\bnew\s+(?:Menu|Panel)Placement\(\s*(?:"[^"]*"|[\w.]+)\s*,\s*("[a-z0-9-]+"|\w+\.\w+)\s*,', code))


def workspace_registered(sources):
    """The complete module loop must reach the host through the same adapter as the palette."""
    return (WORKSPACE_BINDING.search(without_comments(sources[WORKSPACES])) is not None
            and 'WorkspaceRegistry.Register( router, open, unavailable );' in without_comments(sources[WORKSPACE_ADAPTER])
            and WORKSPACE_REGISTRATION.search(without_comments(sources[WORKSPACE_HOST])) is not None)


def workspace_picker_bound(sources):
    """Follow the installed descriptor choices to the actual picker, ignoring icons in the command list."""
    return ('Choices => WorkspaceCommands.Where( choice => Contains( choice.Kind ) )' in without_comments(sources[WORKSPACES])
            and 'Choices => _registry.Choices;' in without_comments(sources[WORKSPACE_ADAPTER])
            and re.search(r'foreach \( var \( kind, command, icon \) in Workspaces\.Choices \)\s*\{\s*'
                          r'var row = WorkspaceChoice\( command, StudioWorkspaces\.Title\( kind \), icon, flyout \);',
                          without_comments(sources[WORKSPACE_PICKER])) is not None)


def relative(path):
    return path.relative_to(ROOT).as_posix()


def command_test_text(code):
    """A portable command's title and icon can name unrelated commands. Keep just the IDs in definition patterns."""
    def identifiers(pattern):
        return re.sub(r'\( ("[a-z0-9-]+"), "\w+", "[a-z0-9-]+" \)', r'\1', pattern[0])

    return re.sub(r'\b\w+Commands\.(?:Definitions|Creation|Selection|Panel|Steps|Preferences|Files|Terms|Exceptions) is \[[^\]]*\]', identifiers, code)


def rows():
    sources = {path: path.read_text(encoding='utf-8') for path in files(SOURCES) if path != CATALOG and path not in CATALOG_PARTS.values()}
    tests = {path: command_test_text(path.read_text(encoding='utf-8')) for path in files(TESTS)}
    coverage = {path: path.read_text(encoding='utf-8') for path in COVERAGE}
    constants = {}
    registrations = {}
    shared = {'StudioThemes.' + name: table for name, table in tuple_commands(sources[THEMES])}
    for path, text in sources.items():
        if keys := registration_keys(text, shared):
            registrations[path] = keys
        for name, value in CONSTANT.findall(text):
            constants.setdefault(value, set()).update((name, f'{path.stem}.{name}'))
    if commands := bound_automation_commands(sources):
        registrations.setdefault(AUTOMATION_COMMANDS, set()).update(commands)
    if commands := bound_problem_navigation(sources):
        registrations.setdefault(PROBLEM_NAVIGATION, set()).update(commands)
    if ('RegisterBookNavigation();' in without_comments(sources[EDITING_STARTUP])
            and shared_router(sources, BOOK_NAVIGATION, BOOK_EXPLORER)):
        registrations.setdefault(BOOK_NAVIGATION, set()).update(exact_module_bindings(BOOK_NAVIGATION, sources))
    if ('_sessionCommands = _commandRouter.RegisterGroup( RegisterSessionCommands );' in without_comments(sources[EDITING_STARTUP])
            and 'RegisterProjectCommands();' in without_comments(sources[FILE_PANEL])
            and shared_router(sources, PROJECT_MENU, APPLICATION_MENU)):
        registrations.setdefault(PROJECT_MENU, set()).update(exact_module_bindings(PROJECT_MENU, sources))
    for owner, commands in bound_reading_controls(sources):
        registrations.setdefault(owner, set()).update(commands)
    for owner, commands in bound_reading_commands(sources):
        registrations.setdefault(owner, set()).update(commands)
    if commands := bound_apparatus_commands(sources):
        registrations.setdefault(APPARATUS_COMMANDS, set()).update(commands)
    if commands := bound_marker_commands(sources):
        registrations.setdefault(MARKER_COMMANDS, set()).update(commands)
    if commands := bound_contents_commands(sources):
        registrations.setdefault(CONTENTS_COMMANDS, set()).update(commands)
    if commands := bound_package_commands(sources):
        registrations.setdefault(PACKAGE_COMMANDS, set()).update(commands)
    for owner, commands in bound_object_commands(sources):
        registrations.setdefault(owner, set()).update(commands)
    if commands := bound_style_commands(sources):
        registrations.setdefault(STYLE_COMMANDS, set()).update(commands)
    for owner, panel in ((INK_COMMANDS, INK_PANEL), (FONT_COMMANDS, FONT_PANEL),
                         (INLINE_COMMANDS, INLINE_PANEL), (LIST_COMMANDS, LIST_PANEL)):
        if commands := bound_editing_commands(sources, owner, panel):
            registrations.setdefault(owner, set()).update(commands)
    if commands := bound_typography_commands(sources):
        registrations.setdefault(TYPOGRAPHY_COMMANDS, set()).update(commands)
    if commands := bound_proofing_commands(sources):
        registrations.setdefault(PROOFING_COMMANDS, set()).update(commands)
    if commands := bound_proofing_corrections(sources):
        registrations.setdefault(CORRECTION_COMMANDS, set()).update(commands)
    if commands := bound_proofing_scans(sources):
        registrations.setdefault(PROOFING_SCAN, set()).update(commands)
    if commands := bound_proofing_settings(sources):
        registrations.setdefault(PROOFING_SETTINGS, set()).update(commands)
    if bound_table_commands(sources):
        registrations.setdefault(TABLE_COMMANDS, set()).add(TABLE_IDS)
    for owner in (SOURCE_COMPLETION, SOURCE_LANGUAGE):
        if commands := bound_source_bindings(sources, owner):
            registrations.setdefault(owner, set()).update(commands)
    if commands := bound_source_transforms(sources):
        registrations.setdefault(SOURCE_TRANSFORMS, set()).update(commands)
    if bound_source_commands(sources):
        registrations.setdefault(SOURCE_COMMANDS, set()).add(SOURCE_IDS)
    if commands := bound_pdf_commands(sources):
        registrations.setdefault(PDF_COMMANDS, set()).update(commands)
    if commands := bound_queue_commands(sources):
        registrations.setdefault(QUEUE_COMMANDS, set()).update(commands)
    if commands := bound_layout_commands(sources):
        registrations.setdefault(LAYOUT_COMMANDS, set()).update(commands)
    if commands := bound_comparison_tools(sources):
        registrations.setdefault(COMPARISON_TOOLS, set()).update(commands)
    if commands := bound_comparison_commands(sources):
        registrations.setdefault(COMPARISON_COMMANDS, set()).update(commands)
    if commands := bound_review_commands(sources):
        registrations.setdefault(REVIEW_COMMANDS, set()).update(commands)
    if commands := bound_sync_commands(sources):
        registrations.setdefault(SYNC_COMMANDS, set()).update(commands)
    if commands := bound_epub_file_commands(sources):
        registrations.setdefault(EPUB_COMMANDS, set()).update(commands)
    if commands := bound_document_views(sources, FLOW_COMMANDS):
        registrations.setdefault(FLOW_COMMANDS, set()).update(commands)
    if commands := bound_document_views(sources):
        registrations.setdefault(VIEW_COMMANDS, set()).update(commands)
    if ('RegisterDocumentPaneCommands();' in without_comments(sources[EDITING_STARTUP])
            and 'DocumentPaneCommands PaneCommands => field ??= new(' in without_comments(sources[PANE_HOST])
            and 'PaneCommands.Register( _commandRouter );' in without_comments(sources[PANE_HOST])):
        registrations.setdefault(PANE_COMMANDS, set()).update(exact_module_bindings(PANE_COMMANDS, sources))
    if commands := bound_tab_commands(sources):
        registrations.setdefault(TAB_COMMANDS, set()).update(commands)
    if commands := bound_validation_runs(sources):
        registrations.setdefault(VALIDATION_RUNS, set()).update(commands)
    if groups := bound_filter_commands(sources):
        registrations.setdefault(FILTER_COMMANDS, set()).update(groups)
    if workspace_registered(sources):
        registrations.setdefault(WORKSPACES, set()).add(WORKSPACE_IDS)
    if commands := bound_reference_commands(sources):
        registrations.setdefault(REFERENCE_BINDINGS, set()).update(commands)
    if commands := bound_zotero_commands(sources):
        registrations.setdefault(ZOTERO_STATE, set()).update(commands)
    if history_registered(sources):
        registrations.setdefault(HISTORY_COMMAND, set()).add('"history"')
    if commands := bound_draft_commands(sources):
        registrations.setdefault(DRAFT_COMMANDS, set()).update(commands)
    for owner in (PROJECT_FILES, REPORT_COMMANDS):
        if commands := bound_project_files(sources, owner):
            registrations.setdefault(owner, set()).update(commands)
    if commands := bound_panel_layout(sources):
        registrations.setdefault(PANEL_LAYOUT, set()).update(commands)
    if groups := bound_focus_groups(sources):
        registrations.setdefault(PANEL_FOCUS, set()).update(groups)
    definitions, module_handlers, surfaces = module_catalog(sources)
    typed_placements = {path: keys for path, text in sources.items() if (keys := ribbon_targets(text) | placement_targets(text))}
    # #654 and #677. The editor can omit formatting. Only count groups actually supplied by its host.
    if 'SourceFormattingMenu.Entries( UiText.Lookup )' in without_comments(sources.get(SOURCE_PANEL, '')):
        entries = without_comments(sources.get(SOURCE_FORMATTING_MENU, ''))
        typed_placements[SOURCE_FORMATTING_MENU] = set(re.findall(r'\.\. ((?:InlineFormatting|Typography)Commands\.\w+)', entries))
    if workspace_picker_bound(sources):
        typed_placements.setdefault(WORKSPACE_PICKER, set()).add(WORKSPACE_IDS)
    # A project such as BookProof.Workspaces.Compare also holds command logic. Only its UI files place commands.
    placement_sources = {path: text for path, text in sources.items()
                         if path == HISTORY_PANEL or any(part in '/'.join(path.relative_to(ROOT / 'src').parts[1:]) for part in PLACEMENT_PARTS)}
    placement_surfaces = {path: set(re.findall(r'StudioCommandSurface\.\w+', text)) for path, text in placement_sources.items()}
    projections = projected_commands()
    owners = {identifier: owner for owner, group in projections.values() for identifier, _ in group}
    category_menus = {path for path, text in placement_sources.items() if CATEGORY_PLACEMENT.search(text)}
    for identifier, category in catalog(definitions, projections):
        literal = f'"{identifier}"'
        # Each typed handler owns its CommandId. A bare CommandId in another class cannot register this one.
        names = {literal} | (constants.get(identifier, set()) - {'CommandId'})
        if owner := owners.get(identifier):
            names.add(owner)
        placements = [path for path, text in placement_sources.items()
                      if literal in text or not placement_surfaces[path].isdisjoint(surfaces.get(identifier, ()))
                      or (owner == CATEGORY_IDS and path in category_menus)]
        placements.extend(path for path, keys in typed_placements.items() if path not in placements and not keys.isdisjoint(names))
        handlers = [path for path, keys in registrations.items() if not keys.isdisjoint(names)]
        handlers.extend(module_handlers.get(identifier, ()))
        yield {
            'id': identifier,
            'category': category,
            'registered': bool(handlers),
            'handlers': [relative(path) for path in handlers],
            'placements': [relative(path) for path in placements],
            'tests': [relative(path) for path, text in tests.items() if literal in text],
            'coverage': [path.parent.name for path, text in coverage.items() if f'`{identifier}`' in text],
        }


def short(paths):
    return '<br>'.join(f'`{Path(path).name}`' for path in paths) if paths else '—'


def render():
    table = list(rows())
    without = {key: [row['id'] for row in table if not row[key]] for key in ('handlers', 'placements', 'tests', 'coverage')}
    lines = [
        '# Command matrix',
        '',
        'Regenerate this file with `python3 scripts/command_matrix.py` after changing commands or tests.',
        'Use `--check` to check that it matches the sources.',
        '`tests/ci/test_command_matrix.py` computes the same matrix from the sources on every run and fails when a command',
        'loses its registration, drops out of the matrix or increases the untested total.',
        'For [#471](https://github.com/VasoliChatGPTOrg/BookProof/issues/471), each row links a command to the file that',
        'registers its handler, the ribbon, menu or workspace files that place it, the test files that name it and the',
        'coverage documents (`docs/design/*/command-coverage.md`) that describe it. The router and GUI tests check runtime behavior.',
        '',
        '## Summary',
        '',
        f'- Commands in the catalog: {len(table)}',
        f'- Router registration found for {sum(row["registered"] for row in table)} commands',
        f'- Placed in no ribbon, menu or workspace file (reachable through the command search and shortcuts): {len(without["placements"])}',
        f'- Named by no test: {len(without["tests"])}',
        f'- Described by no coverage document: {len(without["coverage"])}',
        '',
    ]
    for title, key in (('Commands without registration evidence', 'handlers'), ('Commands named by no test', 'tests'), ('Commands described by no coverage document', 'coverage')):
        lines += [f'### {title}', '', ', '.join(f'`{identifier}`' for identifier in without[key]) or 'None.', '']
    lines += ['## Matrix', '', '| Command | Category | Handler | Placement | Tests | Coverage |', '| --- | --- | --- | --- | --- | --- |']
    lines += [f'| `{row["id"]}` | {row["category"]} | {short(row["handlers"])} | {short(row["placements"])} | {short(row["tests"])} | {", ".join(row["coverage"]) or "—"} |' for row in table]
    return '\n'.join(lines) + '\n'


def main(arguments):
    text = render()
    if '--check' in arguments:
        if not MATRIX.exists() or MATRIX.read_text(encoding='utf-8') != text:
            print(f'{relative(MATRIX)} is out of date; run python3 scripts/command_matrix.py')
            return 1
        return 0
    MATRIX.write_text(text, encoding='utf-8')
    print(f'Wrote {relative(MATRIX)}')
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
