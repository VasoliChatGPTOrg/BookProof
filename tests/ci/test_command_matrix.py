"""The command matrix of issue #471 covers every catalog command, and commands without a test do not grow.

Issue #471 ("Build auditable coverage matrix with actual native evidence, all command IDs/fields and owners, ... and
tests"): scripts/command_matrix.py derives the matrix from the sources. These checks keep it complete and keep the
number of commands that no test names from growing; they do not pin the generated file, which is a snapshot.
"""
from pathlib import Path
import importlib.util
import re
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('command_matrix', ROOT / 'scripts/command_matrix.py')
command_matrix = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(command_matrix)

# Commands that no test file names: 28 when the matrix was introduced (#471), 27 since `file-move-down` is tested,
# 18 since the annotation underline, edit, remove, show and margin commands are tested (#604), 13 since the
# document tab commands are, 7 since the folding, warning and suggestion filter, warm light theme, system language and
# PDF zoom out commands are, and none since change case, grammar check, tool docking, licenses, source scope, the
# Workspace Designer and refresh outline are (#604).
# The limit may only be lowered:
# a new command needs a test that names it, and a newly tested command lowers the limit.
UNTESTED_LIMIT = 0

# Commands that no coverage document describes: 51 when #604 audited them, none since its table of commands outside the
# workspace tables names each with its handler and test. The limit may only be lowered.
UNDESCRIBED_LIMIT = 0


class CommandMatrixTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.rows = list(command_matrix.rows())

    def test_every_catalog_definition_is_a_row(self):
        # #471 "all command IDs": the catalog parser must not silently skip a definition written in another shape.
        # #659: include feature-owned declarations even if their insertion into the shell catalog goes missing.
        sources = [command_matrix.CATALOG, *command_matrix.CATALOG_PARTS.values()]
        definitions = [line for path in sources for line in path.read_text(encoding='utf-8').splitlines()
                       if re.match(r'^\s*new\( "', line)]
        # #646: count the declared command list independently of discovery through FullStudioModules.
        # #653. Dictionary lives outside the host. Count every module declaration even if an edition drops its hook.
        for path in (ROOT / 'src').rglob('*Module.cs'):
            text = path.read_text(encoding='utf-8')
            if 'IStudioCommandModule' in text:
                commands = text.split('IEnumerable<CommandDefinition> Definitions =>', 1)[1].split(';', 1)[0]
                definitions.extend(re.findall(r'\bnew\(', commands))
        # #646/#471: table rows do not contain a literal CommandDefinition. Count them even when
        # the host drops the spread or when a projected ID stops matching the matrix parser.
        # #646 and #433. The two independent source commands also have a portable declaration table.
        for owner, start in (('BookProof.RichContent/TableCommands', 'new('),
                             ('BookProof.Formatting/TypographyCommands', '('),
                             ('BookProof.Formatting/InlineFormattingCommands', '('),
                             # #646, #654, #655 and #684. Count every feature table even when its adapter is missing.
                             ('BookProof.Formatting/FontCommands', '('),
                             ('BookProof.DocumentSurfaces/InkCommands', '('),
                             ('BookProof.DocumentSurfaces/DocumentPaneCommands', '('),
                             ('BookProof.Shell/Projects/ProjectLifecycleCommands', '('),
                             ('BookProof.Reading/SourcePageCommands', '('),
                             ('BookProof.Navigation/BookNavigationCommands', '('),
                             ('BookProof.Shell/DraftCommands', '('),
                             ('BookProof.Shell/Projects/ProjectFileCommands', '('),
                             ('BookProof.Findings/Reports/ValidationReportCommands', '('),
                             ('BookProof.SourceEditing/SourceTransformCommands', '('),
                             ('BookProof.SourceEditing/SourceLanguageCommands', '('),
                             ('BookProof.SourceEditing/SourceCompletionCommands', '('),
                             ('BookProof.SourceEditing/SourceCommands', 'new('),
                             ('BookProof.PdfEvidence/PdfCommands', '('),
                             ('BookProof.Review/ChangeQueueCommands', '('),
                             ('BookProof.Shell/LayoutCommands', '('),
                             ('BookProof.Review/ComparisonTools', '('),
                             ('BookProof.Review/ComparisonCommands', '('),
                             ('BookProof.Review/ReviewCommands', '('),
                             ('BookProof.Synchronization/SyncCommands', '('),
                             ('BookProof.EpubStructure/EpubFileCommands', '('),
                             ('BookProof.DocumentSurfaces/DocumentFlowCommands', '('),
                             ('BookProof.DocumentSurfaces/DocumentViewCommands', '('),
                             ('BookProof.DocumentSurfaces/DocumentTabCommands', '('),
                             ('BookProof.RichContent/ListCommands', '('),
                             ('BookProof.RichContent/ApparatusCommands', '('),
                             ('BookProof.RichContent/MarkerCommands', '('),
                             ('BookProof.RichContent/LinkCommands', '('),
                             ('BookProof.RichContent/ImageCommands', '('),
                             ('BookProof.EpubStructure/ContentsCommands', '('),
                             ('BookProof.EpubStructure/PackageCommands', '('),
                             ('BookProof.Formatting/StyleCommands', '('),
                             ('BookProof.Proofing/ProofingCorrectionCommands', '('),
                             ('BookProof.Proofing/ProofingScanCommands', '('),
                             ('BookProof.Proofing/ProofingSettingsCommands', '('),
                             # #646 and #598. The four actions must survive removal of the optional layout.
                             ('BookProof.Automation/AutomationCommands', '('),
                             ('BookProof.Workspaces.Compare/ReferenceSourceCommands', '('),
                             ('BookProof.Reading/BookmarkCommands', '('),
                             ('BookProof.Reading/AnnotationDisplayCommands', '('),
                             ('BookProof.Reading/ReadingNavigationCommands', '('),
                             ('BookProof.Reading/AnnotationCommands', '('),
                             ('BookProof.Findings/Navigation/ProblemNavigationCommands', '('),
                             ('BookProof.Findings/Navigation/ValidationRunCommands', '('),
                             ('BookProof.Findings/ProblemFilterCommands', '(')):
            source = (ROOT / 'src' / (owner + '.cs')).read_text(encoding='utf-8')
            # #646 and #470. The filter owner contributes both severity and category rows.
            for table in source.split(' = [')[1:]:
                entries = table.split('];', 1)[0]
                definitions.extend(line for line in entries.splitlines() if line.strip().startswith(start))
        # #647: count every workspace independently of the projection, including disabled layouts.
        layouts = command_matrix.WORKSPACES.read_text(encoding='utf-8').split('[] WorkspaceCommands =', 1)[1].split('];', 1)[0]
        definitions.extend(line for line in layouts.splitlines() if line.strip().startswith('('))
        # #646: count both focus groups even if one is missing from the palette.
        focus = command_matrix.PANEL_FOCUS.read_text(encoding='utf-8')
        definitions.extend(re.findall(r'^\s*new\( "', focus, re.MULTILINE))
        # #646. Read the individual panel controls even if the host drops one of the six projections.
        panel_layout = command_matrix.PANEL_LAYOUT.read_text(encoding='utf-8')
        definitions.extend(re.findall(r'new\( \w+, "\w+"', panel_layout))
        # #646 and #602. Count the proofing palette tables separately from the six ribbon-only category choices.
        proofing = command_matrix.PROOFING_COMMANDS.read_text(encoding='utf-8')
        definitions.extend(re.findall(r'^\s*\( \w+, "\w+", "[a-z0-9-]+" \)', proofing, re.MULTILINE))
        identifiers = [row['id'] for row in self.rows]
        self.assertEqual(len(definitions), len(identifiers))
        self.assertEqual(len(identifiers), len(set(identifiers)), 'A command identifier is defined twice')

    def test_projected_definitions_keep_their_actual_handlers_and_order(self):
        # #647: workspace handlers remain registered when the picker omits an optional layout.
        # #646/#471: the missing 20 rows include the All constant and the dialog's header-column choice.
        for category, first, last, size, handler in (
                ('Workspace', 'workspace-edit', 'workspace-designer', 12, 'BookProof.Shell/WorkspaceRegistry.cs'),
                ('Compare', 'reference-original', 'reference-pdf', 2, 'BookProof.App/Studio/Review/StudioWindow.ReferenceSources.cs'),
                ('View', 'bookmark-add', 'bookmark-rename', 4, 'BookProof.Reading/BookmarkCommands.cs'),
                ('RibbonAnnotations', 'annotate-highlight', 'annotate-note', 3, 'BookProof.Reading/AnnotationCommands.cs'),
                ('RibbonAnnotations', 'annotations-show', 'annotation-margin-narrower', 7, 'BookProof.Reading/AnnotationDisplayCommands.cs'),
                ('RibbonReading', 'reading-clean', 'reading-justify', 8, 'BookProof.Reading/ReadingNavigationCommands.cs'),
                ('View', 'source-page-previous', 'source-page-go', 3, 'BookProof.Reading/SourcePageCommands.cs'),
                ('View', 'contents-back', 'contents-forward', 2, 'BookProof.Navigation/BookNavigationCommands.cs'),
                ('RibbonReferences', 'next-note', 'previous-note', 2, 'BookProof.Navigation/BookNavigationCommands.cs'),
                ('Panels', 'book-contents', 'book-contents', 1, 'BookProof.Navigation/BookNavigationCommands.cs'),
                ('RibbonReferences', 'show-notes', 'show-notes', 1, 'BookProof.Navigation/BookNavigationCommands.cs'),
                ('RibbonAnnotations', 'ink-pen', 'ink-eraser', 4, 'BookProof.DocumentSurfaces/InkCommands.cs'),
                ('Workspace', 'split-document-right', 'redock-document', 5, 'BookProof.DocumentSurfaces/DocumentPaneCommands.cs'),
                ('File', 'new-project', 'project-properties', 5, 'BookProof.Shell/Projects/ProjectLifecycleCommands.cs'),
                ('Font', 'font-size-increase', 'small-caps', 3, 'BookProof.Formatting/FontCommands.cs'),
                ('RibbonAnnotations', 'annotation-edit', 'annotation-go', 3, 'BookProof.Reading/AnnotationCommands.cs'),
                ('Review', 'proof-no-language', 'proof-no-language', 1, 'BookProof.Proofing/ProofingCorrectionCommands.cs'),
                ('Review', 'ignore-once', 'replace-listed-proof', 5, 'BookProof.Proofing/ProofingCorrectionCommands.cs'),
                ('Review', 'cleanup-ligatures', 'cleanup-ligatures', 1, 'BookProof.Proofing/ProofingScanCommands.cs'),
                ('Review', 'proof-ocr', 'proof-typography', 4, 'BookProof.Proofing/ProofingScanCommands.cs'),
                ('Review', 'proof-check', 'proof-check', 1, 'BookProof.Proofing/ProofingScanCommands.cs'),
                ('Review', 'issue-navigation', 'issue-navigation', 1, 'BookProof.Proofing/ProofingCommands.cs'),
                ('Review', 'proof-options', 'manage-dictionaries', 7, 'BookProof.Proofing/ProofingSettingsCommands.cs'),
                ('RibbonDictionaries', 'import-dictionary', 'export-dictionary', 2, 'BookProof.Proofing/ProofingSettingsCommands.cs'),
                ('Review', 'add-project-word', 'add-personal-word', 2, 'BookProof.Proofing/ProofingSettingsCommands.cs'),
                ('Review', 'manage-ignore', 'manage-ignore', 1, 'BookProof.Proofing/ProofingSettingsCommands.cs'),
                ('Review', 'proof-issue-previous', 'proof-issue-next', 2, 'BookProof.Proofing/ProofingCommands.cs'),
                ('Paragraph', 'list', 'outdent-list', 4, 'BookProof.RichContent/ListCommands.cs'),
                ('EPUB', 'page-list', 'page-list', 1, 'BookProof.EpubStructure/ContentsCommands.cs'),
                ('EPUB', 'toc', 'generate-toc', 3, 'BookProof.EpubStructure/ContentsCommands.cs'),
                ('EPUB', 'book-cover', 'edit-manifest', 2, 'BookProof.EpubStructure/PackageCommands.cs'),
                ('EPUB', 'metadata', 'metadata', 1, 'BookProof.EpubStructure/PackageCommands.cs'),
                ('Edit', 'insert-link', 'insert-link', 1, 'BookProof.RichContent/LinkCommands.cs'),
                ('Edit', 'insert-image', 'insert-image', 1, 'BookProof.RichContent/ImageCommands.cs'),
                ('Image', 'image-align', 'image-align', 1, 'BookProof.RichContent/ImageCommands.cs'),
                ('Insert', 'insert-cross-reference', 'insert-cross-reference', 1, 'BookProof.RichContent/LinkCommands.cs'),
                ('Edit', 'insert-page', 'insert-page', 1, 'BookProof.RichContent/MarkerCommands.cs'),
                ('Insert', 'insert-thematic-break', 'insert-thematic-break', 1, 'BookProof.RichContent/MarkerCommands.cs'),
                ('Insert', 'insert-anchor', 'page-from-pdf', 3, 'BookProof.RichContent/MarkerCommands.cs'),
                ('RibbonReferences', 'insert-index', 'insert-index', 1, 'BookProof.RichContent/ApparatusCommands.cs'),
                ('Edit', 'insert-footnote', 'insert-footnote', 1, 'BookProof.RichContent/ApparatusCommands.cs'),
                ('Footnote', 'footnote-remove', 'footnote-renumber', 2, 'BookProof.RichContent/ApparatusCommands.cs'),
                ('Insert', 'insert-endnote', 'insert-endnote', 1, 'BookProof.RichContent/ApparatusCommands.cs'),
                ('Insert', 'insert-index-entry', 'insert-index-entry', 1, 'BookProof.RichContent/ApparatusCommands.cs'),
                ('Table', 'insert-table', 'table-split-cell', 12, 'BookProof.RichContent/TableCommands.cs'),
                ('EPUB', 'format-source', 'clean-html', 3, 'BookProof.SourceEditing/SourceTransformCommands.cs'),
                ('EPUB', 'source-wrap', 'source-rename', 3, 'BookProof.SourceEditing/SourceTransformCommands.cs'),
                ('Source', 'source-format-options', 'source-format-options', 1, 'BookProof.SourceEditing/SourceTransformCommands.cs'),
                ('Font', 'bold', 'strikethrough', 4, 'BookProof.Formatting/InlineFormattingCommands.cs'),
                ('Edit', 'clear-formatting', 'clear-formatting', 1, 'BookProof.Formatting/InlineFormattingCommands.cs'),
                ('Edit', 'copy-formatting', 'apply-formatting', 2, 'BookProof.Formatting/InlineFormattingCommands.cs'),
                ('Font', 'script-sub', 'script-super', 2, 'BookProof.Formatting/InlineFormattingCommands.cs'),
                ('Edit', 'typography', 'typography', 1, 'BookProof.Formatting/TypographyCommands.cs'),
                ('TypographyGroup', 'change-case', 'quote-pairs', 5, 'BookProof.Formatting/TypographyCommands.cs'),
                ('Edit', 'insert-nbsp', 'insert-soft-hyphen', 2, 'BookProof.Formatting/TypographyCommands.cs'),
                ('Edit', 'undo', 'redo', 2, 'BookProof.Shell/DraftCommands.cs'),
                ('EPUB', 'apply-drafts', 'discard-draft', 2, 'BookProof.Shell/DraftCommands.cs'),
                ('EPUB', 'apply-selected-drafts', 'apply-selected-drafts', 1, 'BookProof.Shell/DraftCommands.cs'),
                ('Source', 'drafts', 'drafts', 1, 'BookProof.Shell/DraftCommands.cs'),
                ('EPUB', 'report', 'report', 1, 'BookProof.Findings/Reports/ValidationReportCommands.cs'),
                ('Compare', 'open-original', 'open-original', 1, 'BookProof.Shell/Projects/ProjectFileCommands.cs'),
                ('File', 'open-revision', 'open-revision', 1, 'BookProof.Shell/Projects/ProjectFileCommands.cs'),
                ('Compare', 'open-pdf', 'open-pdf', 1, 'BookProof.Shell/Projects/ProjectFileCommands.cs'),
                ('File', 'open-project', 'publication-readiness', 4, 'BookProof.Shell/Projects/ProjectFileCommands.cs'),
                ('Compare', 'remove-original-source', 'remove-revision-source', 2, 'BookProof.Shell/Projects/ProjectFileCommands.cs'),
                ('Panels', 'tool-docking', 'tool-docking', 1, 'BookProof.Shell/PanelLayoutCommands.cs'),
                ('Panels', 'hide-inspector', 'hide-inspector', 1, 'BookProof.Shell/PanelLayoutCommands.cs'),
                ('Workspace', 'balance-source-columns', 'focus-source-divider', 2, 'BookProof.Shell/PanelLayoutCommands.cs'),
                ('Panels', 'refresh-outline', 'refresh-outline', 1, 'BookProof.Shell/PanelLayoutCommands.cs'),
                ('Panels', 'auto-panels', 'auto-panels', 1, 'BookProof.Shell/PanelLayoutCommands.cs'),
                ('View', 'collapse-ribbon', 'collapse-ribbon', 1, 'BookProof.Shell/PanelLayoutCommands.cs'),
                ('Language', 'element-language', 'element-language', 1, 'BookProof.SourceEditing/SourceLanguageCommands.cs'),
                ('Language', 'document-language', 'document-language', 1, 'BookProof.SourceEditing/SourceLanguageCommands.cs'),
                ('Review', 'detect-language', 'detect-language', 1, 'BookProof.SourceEditing/SourceLanguageCommands.cs'),
                ('EPUB', 'source-complete', 'source-complete', 1, 'BookProof.SourceEditing/SourceCompletionCommands.cs'),
                ('Source', 'source-auto-complete', 'source-auto-complete', 1, 'BookProof.SourceEditing/SourceCompletionCommands.cs'),
                ('EPUB', 'stylesheet', 'stylesheet', 1, 'BookProof.SourceEditing/SourceCompletionCommands.cs'),
                ('Styles', 'modify-style', 'update-style-from-selection', 2, 'BookProof.Formatting/StyleCommands.cs'),
                ('Styles', 'new-style', 'optimize-styles', 5, 'BookProof.Formatting/StyleCommands.cs'),
                ('Source', 'source-toggle-fold', 'source-replace', 9, 'BookProof.SourceEditing/SourceCommands.cs'),
                ('Source', 'source-word-wrap', 'source-word-wrap', 1, 'BookProof.DocumentSurfaces/DocumentViewCommands.cs'),
                ('View', 'source-view-preferences', 'reset-document-view', 3, 'BookProof.DocumentSurfaces/DocumentViewCommands.cs'),
                ('View', 'pages', 'whitespace', 10, 'BookProof.DocumentSurfaces/DocumentFlowCommands.cs'),
                ('View', 'view-code', 'view-design', 3, 'BookProof.DocumentSurfaces/DocumentViewCommands.cs'),
                ('Documents', 'previous-document-tab', 'close-document', 5, 'BookProof.DocumentSurfaces/DocumentTabCommands.cs'),
                ('Workspace', 'pin-document-tab', 'pin-document-tab', 1, 'BookProof.DocumentSurfaces/DocumentTabCommands.cs'),
                ('Validation', 'problem-filter-all', 'problem-filter-suggestions', 4,
                 'BookProof.Findings/ProblemFilterCommands.cs'),
                ('Validation', 'problem-category-all', 'problem-category-original-audit', 8,
                 'BookProof.Findings/ProblemFilterCommands.cs')):
            with self.subTest(first=first):
                ids = [row['id'] for row in self.rows]
                self.assertIn(first, ids)
                group = self.rows[ids.index(first):ids.index(last) + 1]
                self.assertEqual(size, len(group))
                for row in group:
                    self.assertEqual(category, row['category'])
                    self.assertTrue(row['registered'], row['id'])
                    self.assertEqual(['src/' + handler], row['handlers'])
                    if category == 'Validation':
                        placement = ('src/BookProof.Ribbon/ValidationRibbons.cs' if first == 'problem-filter-all'
                                     else 'src/BookProof.App/Studio/Ribbon/Validation/StudioWindow.ValidationRibbon.cs')
                        self.assertIn(placement, row['placements'])
        header = next(row for row in self.rows if row['id'] == 'table-header-column')
        self.assertFalse(any('Ribbon' in path for path in header['placements']))

    def test_reading_commands_need_both_startup_and_exact_bindings(self):
        # #655, #646, #471 and #632. A stale panel, a commented host call or an open prefix cannot prove a handler.
        bookmarks, annotations = command_matrix.BOOKMARK_COMMANDS, command_matrix.ANNOTATION_COMMANDS
        panel, notes, startup = command_matrix.BOOKMARK_PANEL, command_matrix.READING_TOOLS, command_matrix.READING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (bookmarks, annotations, panel, notes, startup)}
        ids = [row['id'] for row in self.rows]
        self.assertEqual(['annotate-note', 'ink-pen', 'ink-pencil', 'ink-marker', 'ink-eraser', 'annotation-edit'],
                         ids[ids.index('annotate-note'):ids.index('annotation-edit') + 1])
        expected = dict(command_matrix.bound_reading_commands(sources))
        self.assertEqual({'BookmarkCommands.Add', 'BookmarkCommands.Remove', 'BookmarkCommands.Go', 'BookmarkCommands.Rename'},
                         expected[bookmarks])
        self.assertEqual(6, len(expected[annotations]))
        for path, old, new, remaining in (
                (startup, 'RegisterBookmarkCommands();', '// RegisterBookmarkCommands();', {}),
                (panel, 'Reader.RegisterCommands( _commandRouter,', 'Reader.RegisterCommands( other,', {}),
                (notes, 'CommandRegistry<T> router,', 'CommandRegistry<T> other,', {}),
                (notes, 'bookmarks.Register( router,', 'bookmarks.Register( other,', {annotations: expected[annotations]}),
                (notes, 'annotations.Register(', '// annotations.Register(', {bookmarks: expected[bookmarks]}),
                (bookmarks, 'router.Register( Go,', 'router.RegisterPrefix( Go,',
                 {**expected, bookmarks: expected[bookmarks] - {'BookmarkCommands.Go'}}),
                (annotations, 'router.Register( Go,', 'router.RegisterPrefix( Go,',
                 {**expected, annotations: expected[annotations] - {'AnnotationCommands.Go'}})):
            with self.subTest(path=path, change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(remaining, dict(command_matrix.bound_reading_commands(edited)))

    def test_list_commands_require_the_exact_handler_and_the_shared_editing_subscription(self):
        # #646 and #632. Preserve the ordered-list mutation from the local list test after c6cc7615 moved.
        owner, panel = command_matrix.LIST_COMMANDS, command_matrix.LIST_PANEL
        start, editing = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing)}
        expected = {'ListCommands.' + name for name in ('Bulleted', 'Numbered', 'Indent', 'Outdent')}
        self.assertEqual(expected, command_matrix.bound_editing_commands(sources, owner, panel))
        self.assertEqual(['list', 'ordered-list', 'indent-list', 'outdent-list'], command_matrix.portable_commands(owner, 'Definitions'))
        for path, old, new, remaining in (
                (start, 'RegisterContentGroup( RegisterEditingCommands', 'RegisterContentGroup( RegisterOther', set()),
                (editing, 'RegisterListCommands();', '// RegisterListCommands();', set()),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,', set()),
                (owner, 'router.Register( Numbered,', 'router.Register( Other,', expected - {'ListCommands.Numbered'}),
                (owner, 'router.Register( Indent,', 'router.RegisterPrefix( Indent,', expected - {'ListCommands.Indent'})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(remaining, command_matrix.bound_editing_commands(edited, owner, panel))

    def test_scan_actions_have_exact_handlers_without_the_compare_layout(self):
        # #646, #471 and #632. Removing one registration must never pass through a namespace fallback.
        owner, panel, start = command_matrix.PDF_COMMANDS, command_matrix.PDF_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        expected = {'PdfCommands.' + name for name in (
            'Night', 'Verify', 'Region', 'ClearRegion', 'Detach', 'Previous', 'Next', 'FitWidth', 'FitPage',
            'Continuous', 'ZoomIn', 'ZoomOut', 'Retry', 'SetAnchor', 'RemoveAnchor', 'ResetAnchors')}
        self.assertEqual(expected, command_matrix.bound_pdf_commands(sources))
        for path, old, new, remaining in (
                (start, 'RegisterPdfCommands();', '// RegisterPdfCommands();', set()),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,', set()),
                (owner, 'router.Register( Detach,', 'router.RegisterPrefix( Detach,', expected - {'PdfCommands.Detach'})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(remaining, command_matrix.bound_pdf_commands(edited))

    def test_queue_actions_require_the_exact_bindings_and_availability_group(self):
        # #646, #471 and #632. Include both ribbon-only endpoints and all six palette actions.
        owner, panel, start = command_matrix.QUEUE_COMMANDS, command_matrix.PROBLEM_STARTUP, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Group', 'First', 'Last', 'Previous', 'Next', 'Skip', 'Unresolved', 'Reviewed')
        expected = {'ChangeQueueCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_queue_commands(sources))
        for name in names:
            with self.subTest(name=name):
                edited = sources[owner].replace('router.Register( ' + name + ',', 'router.Register( Other,')
                bound = command_matrix.bound_queue_commands({**sources, owner: edited})
                self.assertEqual(expected - {'ChangeQueueCommands.' + name}, bound)
        for path, old in ((start, 'RegisterComparisonCommands();'), (panel, 'RegisterChangeNavigation();'),
                          (panel, '_changeNavigationCommands ='), (panel, 'commands.Register( _commandRouter,')):
            with self.subTest(old=old):
                edited = sources[path].replace(old, '// ' + old)
                self.assertFalse(command_matrix.bound_queue_commands({**sources, path: edited}))

    def test_comparison_tools_bind_only_the_current_startup_and_exact_actions(self):
        # #646, #471 and #632. Analysis, appearance and report commands are independently removable.
        owner, panel = command_matrix.COMPARISON_TOOLS, command_matrix.TOOL_PANEL
        start, comparison = command_matrix.EDITING_STARTUP, command_matrix.PROBLEM_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, comparison)}
        ids = ('Sources', 'Types', 'Uniform', 'Settings', 'Report')
        expected = {'ComparisonTools.' + key for key in ids}
        self.assertEqual(expected, command_matrix.bound_comparison_tools(sources))
        for key in ids:
            with self.subTest(key=key):
                other = sources[owner].replace('router.Register( ' + key + ',', 'router.RegisterPrefix( ' + key + ',')
                self.assertEqual(expected - {'ComparisonTools.' + key},
                                 command_matrix.bound_comparison_tools({**sources, owner: other}))
        for path, call in ((start, 'RegisterComparisonCommands();'), (comparison, 'RegisterComparisonTools();'),
                           (panel, 'commands.Register( _commandRouter,')):
            edited = sources[path].replace(call, '// ' + call)
            self.assertEqual(set(), command_matrix.bound_comparison_tools({**sources, path: edited}), call)

    def test_comparison_settings_keep_exact_scope_and_normalization_actions(self):
        # #646, #471 and #632. The f2f414a9 command list now has individual registrations.
        owner, panel = command_matrix.COMPARISON_COMMANDS, command_matrix.COMPARISON_PANEL
        start, comparison = command_matrix.EDITING_STARTUP, command_matrix.PROBLEM_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, comparison)}
        names = ('Whitespace', 'Hyphens', 'Hidden', 'Main', 'Notes', 'All', 'Granularity')
        expected = {'ComparisonCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_comparison_commands(sources))
        for key in names:
            with self.subTest(key=key):
                source = sources[owner].replace('router.Register( ' + key + ',', 'router.RegisterPrefix( ' + key + ',')
                self.assertEqual(expected - {'ComparisonCommands.' + key},
                                 command_matrix.bound_comparison_commands({**sources, owner: source}))
        for path, marker in ((start, 'RegisterComparisonCommands();'), (comparison, 'RegisterComparisonOptionCommands();'),
                             (panel, 'commands.Register( _commandRouter,')):
            with self.subTest(path=path):
                edited = {**sources, path: sources[path].replace(marker, '// ' + marker)}
                self.assertEqual(set(), command_matrix.bound_comparison_commands(edited))

    def test_review_actions_and_batches_require_current_comparison_registration(self):
        # #646 and #632. Replace each action key from 2019c944 and the batch key from f2f414a9 on real bindings.
        owner, panel = command_matrix.REVIEW_COMMANDS, command_matrix.REVIEW_PANEL
        start, comparison = command_matrix.EDITING_STARTUP, command_matrix.PROBLEM_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, comparison)}
        names = ('Accept', 'Restore', 'Apply', 'File', 'Visible', 'Selected', 'WholeBook')
        expected = {'ReviewCommands.' + key for key in names}
        self.assertEqual(expected, command_matrix.bound_review_commands(sources))
        for key in names:
            with self.subTest(key=key):
                source = sources[owner].replace('router.Register( ' + key + ',', 'router.Register( other,')
                self.assertEqual(expected - {'ReviewCommands.' + key},
                                 command_matrix.bound_review_commands({**sources, owner: source}))
        for path, old, new in (
                (start, 'RegisterComparisonCommands();', '// RegisterComparisonCommands();'),
                (comparison, 'RegisterDecisionCommands();', '// RegisterDecisionCommands();'),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,')):
            with self.subTest(change=new):
                self.assertEqual(set(), command_matrix.bound_review_commands({**sources, path: sources[path].replace(old, new)}))

    def test_sync_choices_require_complete_mode_and_group_bindings(self):
        # #646, #471 and #632. Retain the f2f414a9 truncated list test against the live owner and cover both loops.
        owner, panel, start = command_matrix.SYNC_COMMANDS, command_matrix.SYNC_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        modes = {'SyncCommands.Locked', 'SyncCommands.Manual'}
        groups = {'SyncCommands.Books', 'SyncCommands.PdfOriginal', 'SyncCommands.PdfRevision', 'SyncCommands.All'}
        expected = modes | groups | {'SyncCommands.Now', 'SyncCommands.Smooth'}
        self.assertEqual(expected, command_matrix.bound_sync_commands(sources))
        for path, old, new, remaining in (
                (start, 'RegisterSynchronizationCommands();', '// RegisterSynchronizationCommands();', set()),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,', set()),
                (owner, 'in Modes )', 'in Modes.Take( 1 ) )', expected - modes),
                (owner, 'in Groups )', 'in Groups.Take( 2 ) )', expected - groups),
                (owner, 'Register( group.Id,', 'Register( group.LabelKey,', expected - groups),
                (owner, 'new( PdfOriginal,', 'new( Books,', expected - {'SyncCommands.PdfOriginal'}),
                (owner, 'router.Register( Now,', 'router.RegisterPrefix( Now,', expected - {'SyncCommands.Now'})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(remaining, command_matrix.bound_sync_commands(edited))

    def test_epub_file_actions_require_exact_bindings_even_without_the_structure_layout(self):
        # #646, #471 and #632. Removing one registration must never pass through a namespace fallback.
        owner, panel, start = command_matrix.EPUB_COMMANDS, command_matrix.EPUB_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        expected = {'EpubFileCommands.' + name for name in (
            'SectionBreak', 'Add', 'Rename', 'References', 'Remove', 'MoveUp', 'MoveDown')}
        self.assertEqual(expected, command_matrix.bound_epub_file_commands(sources))
        for path, old, new, remaining in (
                (start, 'RegisterFileStructureCommands();', '// RegisterFileStructureCommands();', set()),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,', set()),
                (owner, 'router.Register( References,', 'router.Register( other,', expected - {'EpubFileCommands.References'}),
                (owner, 'router.Register( Rename,', 'router.RegisterPrefix( Rename,', expected - {'EpubFileCommands.Rename'})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(remaining, command_matrix.bound_epub_file_commands(edited))

    def test_layout_commands_require_exact_ids_and_their_own_router(self):
        # #646 and #632 (f2f414a9). Neither the toggle state table nor registering editor modes supplies a flow handler.
        owner, panel, start = command_matrix.FLOW_COMMANDS, command_matrix.VIEW_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Pages', 'Continuous', 'Zigzag', 'Line', 'Hidden', 'Ruler', 'Chapter', 'Book', 'Marks', 'Whitespace')
        expected = {'DocumentFlowCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_document_views(sources, owner))
        for name in names:
            call = 'router.Register( ' + name + ','
            edited = {**sources, owner: sources[owner].replace(call, '// ' + call)}
            self.assertEqual(expected - {'DocumentFlowCommands.' + name}, command_matrix.bound_document_views(edited, owner))
        for path, call in ((start, 'RegisterDocumentViewCommands();'), (panel, 'flow.Register( _commandRouter,')):
            with self.subTest(call=call):
                edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                self.assertEqual(set(), command_matrix.bound_document_views(edited, owner))

    def test_view_preferences_require_the_editor_startup_and_exact_keys(self):
        # #646 and #647 (94b02abd). The Source toggle still has a ribbon placement if the document subscription goes missing.
        owner, panel, start = command_matrix.VIEW_COMMANDS, command_matrix.VIEW_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Source', 'Document', 'Reset', 'WordWrap', 'Code', 'Split', 'Design')
        expected = {'DocumentViewCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_document_views(sources))
        for name in names:
            call = 'router.Register( ' + name + ','
            edited = {**sources, owner: sources[owner].replace(call, 'router.RegisterPrefix( ' + name + ',')}
            self.assertEqual(expected - {'DocumentViewCommands.' + name}, command_matrix.bound_document_views(edited))
        for path, call in ((start, 'RegisterDocumentViewCommands();'), (panel, 'commands.Register( _commandRouter,')):
            with self.subTest(call=call):
                edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                self.assertEqual(set(), command_matrix.bound_document_views(edited))

    def test_document_tabs_require_the_workspace_registration_and_exact_ids(self):
        # #646, #471 and #632. Dropping Pin loses exactly one handler while removing the shared route loses all six.
        owner, panel = command_matrix.TAB_COMMANDS, command_matrix.TAB_PANEL
        start, layout = command_matrix.EDITING_STARTUP, command_matrix.WORKSPACE_HOST
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, layout)}
        expected = {'DocumentTabCommands.' + name for name in ('Previous', 'Next', 'Left', 'Right', 'Close', 'Pin')}
        self.assertEqual(expected, command_matrix.bound_tab_commands(sources))
        for path, old, new, remaining in (
                (start, 'RegisterWorkspaceCommands();', '// RegisterWorkspaceCommands();', set()),
                (layout, 'RegisterDocumentTabCommands();', '// RegisterDocumentTabCommands();', set()),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,', set()),
                (owner, 'router.Register( Pin,', 'router.RegisterPrefix( Pin,', expected - {'DocumentTabCommands.Pin'})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(remaining, command_matrix.bound_tab_commands(edited))

    def test_source_completion_and_language_need_exact_bindings_and_the_active_source_router(self):
        # #646 and #632. A ribbon placement alone cannot activate a menu, a toggle or an editor shortcut.
        panel, start = command_matrix.SOURCE_PANEL, command_matrix.EDITING_STARTUP
        for owner, instance, names in ((command_matrix.SOURCE_COMPLETION, 'completion', ('Complete', 'Automatic', 'Stylesheet')),
                                       (command_matrix.SOURCE_LANGUAGE, 'languages', ('Menu', 'Document', 'Element', 'Detect'))):
            sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
            expected = {owner.stem + '.' + key for key in names}
            self.assertEqual(expected, command_matrix.bound_source_bindings(sources, owner))
            for name in names:
                with self.subTest(handler=name):
                    call = 'router.Register( ' + name + ','
                    broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                    self.assertEqual(expected - {owner.stem + '.' + name},
                                     command_matrix.bound_source_bindings({**sources, owner: broken}, owner))
            for path, call in ((start, 'RegisterSourceCommands();'), (panel, instance + '.Register( _commandRouter,')):
                with self.subTest(call=call):
                    edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                    self.assertEqual(set(), command_matrix.bound_source_bindings(edited, owner))

    def test_source_transforms_need_their_own_handler_and_an_active_source_router(self):
        # #646 and #632. Navigation is on the same startup path but cannot supply the transform handlers.
        owner, panel, start = command_matrix.SOURCE_TRANSFORMS, command_matrix.SOURCE_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Format', 'Configure', 'Clean', 'Wrap', 'Unwrap', 'Rename', 'Scope')
        expected = {'SourceTransformCommands.' + key for key in names}
        self.assertEqual(expected, command_matrix.bound_source_transforms(sources))
        for name in names:
            with self.subTest(handler=name):
                call = 'router.Register( ' + name + ','
                broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'SourceTransformCommands.' + name},
                                 command_matrix.bound_source_transforms({**sources, owner: broken}))
        for path, call in ((start, 'RegisterSourceCommands();'), (panel, 'transforms.Register( _commandRouter,')):
            with self.subTest(call=call):
                edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                self.assertEqual(set(), command_matrix.bound_source_transforms(edited))

    def test_source_actions_require_the_window_startup_and_all_exact_bindings(self):
        # #646, #471 and #632. Code shortcuts must use the same router as the source menu.
        owner, panel, start = command_matrix.SOURCE_COMMANDS, command_matrix.SOURCE_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        self.assertTrue(command_matrix.bound_source_commands(sources))
        for path, old, new in (
                (start, 'RegisterSourceCommands();', '// RegisterSourceCommands();'),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,'),
                (owner, 'in Definitions )', 'in Definitions.Take( 1 ) )'),
                (owner, 'router.Register( command.Id,', 'router.RegisterPrefix( command.Id,')):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertFalse(command_matrix.bound_source_commands(edited))

    def test_table_commands_require_the_entire_action_list_and_the_shared_editing_subscription(self):
        # #646, #471 and #632 (3b1c0de4). A subset, prefix or disconnected dialog cannot claim the action table.
        owner, panel = command_matrix.TABLE_COMMANDS, command_matrix.TABLE_PANEL
        start, editing = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing)}
        self.assertTrue(command_matrix.bound_table_commands(sources))
        for path, old, new in (
                (start, 'RegisterContentGroup( RegisterEditingCommands', 'RegisterGroup( RegisterEditingCommands'),
                (editing, 'RegisterTableCommands();', '// RegisterTableCommands();'),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,'),
                (owner, 'in Actions )', 'in Actions.Take( 1 ) )'),
                (owner, 'router.Register( action.Id,', 'router.RegisterPrefix( action.Id,')):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertFalse(command_matrix.bound_table_commands(edited))

    def test_correction_actions_require_the_shared_router_and_individual_registration(self):
        # #646, #632 and #464. Corrections must not inherit a registration from a menu callback or the findings table.
        owner, panel = command_matrix.CORRECTION_COMMANDS, command_matrix.CORRECTION_PANEL
        start, editing, typography = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL, command_matrix.TYPOGRAPHY
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing, typography)}
        names = ('IgnoreOnce', 'IgnoreAll', 'Replace', 'ReplaceAll', 'ReplaceListed', 'Exclude')
        expected = {'ProofingCorrectionCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_proofing_corrections(sources))
        for name in names:
            call = 'router.Register( ' + name + ','
            edited = {**sources, owner: sources[owner].replace(call, 'other.Register( ' + name + ',')}
            self.assertEqual(expected - {'ProofingCorrectionCommands.' + name}, command_matrix.bound_proofing_corrections(edited))
        for path, call in ((start, '_commandRouter.RegisterContentGroup( RegisterEditingCommands );'),
                           (editing, 'RegisterTypographyCommands();'), (typography, 'RegisterProofingCorrections();'),
                           (panel, 'commands.Register( _commandRouter,')):
            with self.subTest(call=call):
                edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                self.assertEqual(set(), command_matrix.bound_proofing_corrections(edited))

    def test_scan_commands_require_the_shared_router_and_each_exact_provider_key(self):
        # #646, #632 and #285–287. A combined run cannot substitute for a provider-specific action.
        owner, panel = command_matrix.PROOFING_SCAN, command_matrix.SCAN_PANEL
        start, editing, typography = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL, command_matrix.TYPOGRAPHY
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing, typography)}
        names = ('Check', 'Ocr', 'Spelling', 'Grammar', 'Typography', 'Ligatures')
        expected = {'ProofingScanCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_proofing_scans(sources))
        for name in names:
            call = 'router.Register( ' + name + ','
            edited = {**sources, owner: sources[owner].replace(call, '// ' + call)}
            self.assertEqual(expected - {'ProofingScanCommands.' + name}, command_matrix.bound_proofing_scans(edited))
        for path, call in ((start, '_commandRouter.RegisterContentGroup( RegisterEditingCommands );'),
                           (editing, 'RegisterTypographyCommands();'), (typography, 'RegisterProofingScans();'),
                           (panel, 'commands.Register( _commandRouter,')):
            with self.subTest(call=call):
                edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                self.assertEqual(set(), command_matrix.bound_proofing_scans(edited))

    def test_proofing_settings_require_their_own_subscription_and_exact_bindings(self):
        # #646/#471 and #297 (42e8bd88). A dictionary prefix cannot register either of the two word scopes.
        owner, panel = command_matrix.PROOFING_SETTINGS, command_matrix.PROOFING_OPTIONS
        start, editing, typography = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL, command_matrix.TYPOGRAPHY
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing, typography)}
        expected = {'ProofingSettingsCommands.' + name for name in (
            'Options', 'Live', 'Rules', 'Replacements', 'Autocorrect', 'Languages', 'Dictionaries', 'Import', 'Export',
            'ProjectWord', 'PersonalWord', 'Ignores')}
        self.assertEqual(expected, command_matrix.bound_proofing_settings(sources))
        for path, old, new, remaining in (
                (start, 'RegisterContentGroup( RegisterEditingCommands', 'RegisterContentGroup( Other', set()),
                (editing, 'RegisterTypographyCommands();', '// RegisterTypographyCommands();', set()),
                (typography, 'RegisterProofingSettings();', 'RegisterProofingNavigation();', set()),
                (panel, 'commands.Register( _commandRouter,', 'tools.Register( _commandRouter,', set()),
                (owner, 'router.Register( PersonalWord,', 'router.RegisterPrefix( PersonalWord,',
                 expected - {'ProofingSettingsCommands.PersonalWord'})):
            with self.subTest(change=new):
                self.assertEqual(remaining, command_matrix.bound_proofing_settings({**sources, path: sources[path].replace(old, new)}))

    def test_proofing_navigation_follows_the_editing_subscription(self):
        # #646 and #464 (b89563e3). Reveal is an exact panel command independent of the palette.
        owner, panel = command_matrix.PROOFING_COMMANDS, command_matrix.PROOFING_PANEL
        start, editing, typography = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL, command_matrix.TYPOGRAPHY
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing, typography)}
        expected = {'ProofingCommands.' + name for name in ('Show', 'Previous', 'Next', 'Reveal')}
        self.assertEqual(expected, command_matrix.bound_proofing_commands(sources))
        for path, old, new, remaining in (
                (start, 'RegisterContentGroup( RegisterEditingCommands', 'RegisterGroup( RegisterEditingCommands', set()),
                (editing, 'RegisterTypographyCommands();', 'Other();', set()),
                (typography, 'RegisterProofingNavigation();', '// RegisterProofingNavigation();', set()),
                (panel, 'ProofingTools.Register( _commandRouter,', 'ProofingTools.Register( other,', set()),
                (owner, 'router.Register( Previous,', 'router.RegisterPrefix( Previous,', expected - {'ProofingCommands.Previous'})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(remaining, command_matrix.bound_proofing_commands(edited))

    def test_problem_navigation_needs_the_content_group_and_exact_shared_router_handlers(self):
        # #471, #646 and #470 (ce2f3dd1, ad637116). A placement or a similarly named prefix cannot navigate.
        ids = [row['id'] for row in self.rows]
        start = ids.index('problem-previous')
        self.assertEqual(['problem-previous', 'problem-next', 'problem-filter-all'], ids[start:start + 3])
        owner, panel = command_matrix.PROBLEM_NAVIGATION, command_matrix.PROBLEM_PANEL
        startup = command_matrix.PROBLEM_STARTUP
        for row in self.rows[start:start + 2]:
            self.assertEqual('EPUB', row['category'])
            self.assertEqual(['src/BookProof.Findings/Navigation/ProblemNavigationCommands.cs'], row['handlers'])
            self.assertIn('src/BookProof.Ribbon/ValidationRibbons.cs', row['placements'])
            self.assertIn('tests/BookProof.Findings.Tests/FindingsSuite.Commands.cs', row['tests'])
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, startup)}
        for path, old, new, expected in (
                (startup, 'RegisterContentGroup( RegisterProblemNavigation', 'RegisterContentGroup( Other', set()),
                (panel, 'commands.Register( _commandRouter,', 'commands.Register( other,', set()),
                (panel, 'commands.Register(', '// commands.Register(', set()),
                (owner, 'router.Register( Next,', 'router.RegisterPrefix( Next,', {'ProblemNavigationCommands.Previous'})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(expected, command_matrix.bound_problem_navigation(edited))

    def test_validation_run_controls_require_exact_bindings_on_the_active_ribbon(self):
        # #646, #470 and #632 (914ca121). A placement or a cancellation shortcut alone cannot provide the handler.
        ids = [row['id'] for row in self.rows]
        start = ids.index('validation-epubcheck')
        self.assertEqual(['problem-category-original-audit', 'validation-epubcheck', 'validation-cancel', 'replace-resource'],
                         ids[start - 1:start + 3])
        owner, ribbon = command_matrix.VALIDATION_RUNS, command_matrix.FILTER_RIBBON
        startup, panel = command_matrix.PROBLEM_STARTUP, command_matrix.PROBLEM_PANEL
        for row in self.rows[start:start + 2]:
            self.assertEqual('Validation', row['category'])
            self.assertEqual(['src/BookProof.Findings/Navigation/ValidationRunCommands.cs'], row['handlers'])
            self.assertIn('src/BookProof.Ribbon/ValidationRibbons.cs', row['placements'])
            self.assertIn('tests/BookProof.Findings.Tests/FindingsSuite.Commands.cs', row['tests'])
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, ribbon, panel, startup)}
        for path, old, new, expected in (
                (startup, 'RegisterContentGroup( RegisterProblemNavigation', 'RegisterContentGroup( Other', set()),
                (panel, 'RegisterValidationRibbonCommands();', '// RegisterValidationRibbonCommands();', set()),
                (ribbon, 'ValidationRunCommands.Register( _commandRouter,', 'ValidationRunCommands.Register( other,', set()),
                (owner, 'router.Register( EpubCheck,', 'router.RegisterPrefix( EpubCheck,', {'ValidationRunCommands.CancelValidation'}),
                (owner, 'router.Register( CancelValidation,', '// router.Register( CancelValidation,', {'ValidationRunCommands.EpubCheck'})):
            with self.subTest(change=old):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(expected, command_matrix.bound_validation_runs(edited))

    def test_problem_filters_require_the_shared_router_and_each_complete_id_column(self):
        # #646, #470 and #632 (e271000b, 0615b97b). Menu choices and partial lists cannot supply handlers.
        review = ROOT / 'src/BookProof.App/Studio/Review'
        problems = review / 'StudioWindow.Problems.cs'
        startup = review / 'StudioWindow.Review.cs'
        owner, ribbon = command_matrix.FILTER_COMMANDS, command_matrix.FILTER_RIBBON
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, ribbon, problems, startup)}
        severity, category = command_matrix.SEVERITY_IDS, command_matrix.CATEGORY_IDS
        self.assertEqual({severity, category}, command_matrix.bound_filter_commands(sources))
        for path, old, new, expected in (
                (startup, 'RegisterContentGroup( RegisterProblemNavigation', 'RegisterContentGroup( Other', set()),
                (problems, 'RegisterValidationRibbonCommands();', '// RegisterValidationRibbonCommands();', set()),
                (ribbon, 'Register( _commandRouter,', 'Register( other,', set()),
                (owner, 'router.Register(', 'router.RegisterPrefix(', set()),
                (owner, 'in Severities )', 'in Severities.Take( 1 ) )', {category}),
                (owner, 'command.Id, () => target.Filter', 'command.TitleKey, () => target.Filter', {category}),
                (owner, 'in ValidationCategoryCommands.Commands )', 'in ValidationCategoryCommands.Ids )', {severity})):
            with self.subTest(change=new):
                edited = {**sources, path: sources[path].replace(old, new)}
                self.assertEqual(expected, command_matrix.bound_filter_commands(edited))

    def test_edit_contributes_buttons_menus_and_split_choices_without_owning_their_handlers(self):
        # #471 and #647 (d61c4aa8, 941f04da, 833969a2). Order and command routing survive the move.
        rows = {row['id']: row for row in self.rows}
        for command in ('paste', 'small-caps', 'insert-table', 'table-from-clipboard', 'page-from-pdf'):
            with self.subTest(command=command):
                row = rows[command]
                self.assertTrue(row['registered'])
                self.assertIn('src/BookProof.Workspaces.Edit/EditRibbon.cs', row['placements'])
                self.assertNotIn('src/BookProof.App/Studio/Ribbon/StudioWindow.AuthoringRibbon.cs', row['placements'])
                self.assertNotIn('src/BookProof.Workspaces.Edit/EditRibbon.cs', row['handlers'])

        # #647, #355 and #466. These actions are registered directly by the editor
        # outside the palette catalog. Verify their placements and their exact bindings.
        ribbon = (ROOT / 'src/BookProof.Workspaces.Edit/EditRibbon.cs').read_text(encoding='utf-8')
        studio = ROOT / 'src/BookProof.App/Studio'
        for command, owner, argument in (
                ('paste-plain', 'Editing/Clipboard/StudioWindow.Paste.cs', '"paste-plain"'),
                ('apply-book-design', 'Ribbon/StudioWindow.DesignGallery.cs', '"apply-book-design"')):
            with self.subTest(command=command):
                handler = (studio / owner).read_text(encoding='utf-8')
                self.assertIn(f'"{command}"', ribbon)
                self.assertIn(argument, command_matrix.registration_keys(handler))
                if not argument.startswith('"'):
                    self.assertEqual(command, dict(command_matrix.CONSTANT.findall(handler))[argument])

        # #646 moved the style library to Formatting. The same two ribbon actions (8cf24e30, #647) now need an exact
        # registration of the module's constant, reached through the window's startup adapter.
        owner = command_matrix.STYLE_COMMANDS
        paths = (owner, command_matrix.STYLE_PANEL, command_matrix.EDITING_STARTUP)
        bound = command_matrix.bound_style_commands({path: path.read_text(encoding='utf-8') for path in paths})
        constants = dict(command_matrix.CONSTANT.findall(owner.read_text(encoding='utf-8')))
        for command, constant in (('style-inventory', 'Inventory'), ('merge-styles', 'Merge')):
            with self.subTest(command=command):
                self.assertIn(f'"{command}"', ribbon)
                self.assertIn('StyleCommands.' + constant, bound)
                self.assertEqual(command, constants[constant])

    def test_automation_commands_use_the_session_module_and_only_actual_router_bindings(self):
        # #646 and #471 (9a429d0c). The original palette slot and the two separate ribbon groups
        # remain stable when ownership moves out of Print. Registration requires the host call.
        ids = [row['id'] for row in self.rows]
        start = ids.index('publication-readiness')
        self.assertEqual(['publication-readiness', 'automation-dry-run', 'automation-apply', 'automation-import',
                          'automation-export', 'mode-edit'], ids[start:start + 6])
        for row in self.rows[start + 1:start + 5]:
            self.assertEqual('WorkspaceAutomationTitle', row['category'])
            self.assertEqual(['src/BookProof.Automation/AutomationCommands.cs'], row['handlers'])
            self.assertEqual(['src/BookProof.Workspaces.Automation/AutomationRibbon.cs'], row['placements'])
        named = [row['id'] for row in self.rows if 'tests/BookProof.Automation.Tests/AutomationSuite.Commands.cs' in row['tests']]
        self.assertEqual(ids[start + 1:start + 5], named)

        owner, panel = command_matrix.AUTOMATION_COMMANDS, command_matrix.AUTOMATION_PANEL
        ribbon = command_matrix.ROOT / 'src/BookProof.App/Studio/Ribbon/StudioWindow.RibbonCommands.cs'
        code = {path: path.read_text(encoding='utf-8') for path in (owner, panel)}
        self.assertFalse(command_matrix.bound_automation_commands(code))
        code[ribbon] = ribbon.read_text(encoding='utf-8')
        without_host = {**code, panel: code[panel].replace('commands.Register( _commandRouter,', 'commands.Register( other,')}
        self.assertFalse(command_matrix.bound_automation_commands(without_host))
        prefix = {**code, owner: code[owner].replace('router.Register( Apply,', 'router.RegisterPrefix( Apply,')}
        self.assertEqual({'AutomationCommands.DryRun', 'AutomationCommands.Import', 'AutomationCommands.Export'},
                         command_matrix.bound_automation_commands(prefix))

    def test_reference_choices_use_their_command_constants_at_the_original_palette_position(self):
        # #646, #433, #471. A localized menu choice is a placement, not a registration.
        ids = [row['id'] for row in self.rows]
        start = ids.index('swap-text-panes')
        self.assertEqual(['swap-text-panes', 'reference-original', 'reference-pdf', 'three-way'], ids[start:start + 4])
        for row in self.rows[start + 1:start + 3]:
            self.assertEqual(['src/BookProof.Workspaces.Compare/CompareRibbon.cs'], row['placements'])
        menu = 'new RibbonChoiceMenu( text( "Sources" ), "layers", ( text( "PDF" ), Source.Scan ) )'
        outside = '( text( "Other" ), Source.Unrelated )'
        self.assertEqual({'Source.Scan'}, command_matrix.ribbon_targets(menu + ';\n' + outside))
        self.assertEqual(set(), command_matrix.ribbon_targets('// ' + menu + '\n' + outside))

    def test_ribbon_buttons_with_constant_ids_are_placements_only(self):
        # #647/#471 (94b02abd): the portable Source toggles keep their qualified targets.
        # Rendering a button in the package must never count as registering its command.
        placement = 'src/BookProof.Ribbon/ContextRibbons.cs'
        targets = command_matrix.ribbon_targets((command_matrix.ROOT / placement).read_text(encoding='utf-8'))
        self.assertIn('SourceViewCommands.SourceWordWrapCommand', targets)
        self.assertIn('SourceViewCommands.AutomaticCompletionCommand', targets)
        for name in ('source-word-wrap', 'source-auto-complete'):
            row = next(row for row in self.rows if row['id'] == name)
            self.assertIn(placement, row['placements'])
            self.assertNotIn('src/BookProof.App/Shell/Ribbon/ContextRibbons.cs', row['placements'])
            self.assertNotIn(placement, row['handlers'])

        button = 'new RibbonButton( Source.Wrap, UiText.Wrap, "code", RibbonCommandSize.Small )'
        self.assertEqual({'Source.Wrap'}, command_matrix.ribbon_targets(button))
        self.assertEqual({'"source-word-wrap"'}, command_matrix.ribbon_targets(button.replace('Source.Wrap', '"source-word-wrap"')))
        self.assertFalse(command_matrix.ribbon_targets('// ' + button))
        self.assertFalse(command_matrix.ribbon_targets('/* ' + button + ' */'))

    def test_layout_actions_require_exact_shell_registration(self):
        # #646, #647 and #632. The layout gallery and mode shortcuts must reach the same shared router.
        owner, panel, start = command_matrix.LAYOUT_COMMANDS, command_matrix.LAYOUT_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Edit', 'Compare', 'Pdf', 'Save', 'Reset', 'EditMode', 'CompareMode', 'TwoWay', 'ThreeWay')
        expected = {'LayoutCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_layout_commands(sources))
        for name in names:
            alternate = sources[owner].replace('router.Register( ' + name + ',', 'router.RegisterPrefix( ' + name + ',')
            self.assertEqual(expected - {'LayoutCommands.' + name},
                             command_matrix.bound_layout_commands({**sources, owner: alternate}), name)
        for path, call in ((start, 'RegisterWorkspaceCommands();'), (panel, 'RegisterLayoutCommands();'),
                           (panel, 'commands.Register( _commandRouter,')):
            edited = sources[path].replace(call, '// ' + call)
            self.assertEqual(set(), command_matrix.bound_layout_commands({**sources, path: edited}), call)

    def test_layout_choices_place_commands_without_taking_over_their_handlers(self):
        # #471, #647. The #357 picker (1a50e28a) offers saved slots in the shared
        # package. #646 moves the exact handler assertion from the window to Shell.
        # Reset still belongs to the same group as the three preset commands.
        # #647 and #651. The picker and Shell use one definition from Ribbon.Contracts.
        slots = 'src/BookProof.Ribbon.Contracts/Workspaces/WorkspaceLayoutChoice.cs'
        handler = 'src/BookProof.Shell/LayoutCommands.cs'
        for name in ('layout-edit', 'layout-compare', 'layout-pdf', 'layout-reset'):
            row = next(row for row in self.rows if row['id'] == name)
            self.assertEqual([handler], row['handlers'])
            if name == 'layout-reset':
                self.assertEqual(['src/BookProof.App/Studio/Ribbon/StudioWindow.WorkspaceRibbon.cs'], row['placements'])
            else:
                self.assertIn(slots, row['placements'])

    def test_panel_and_menu_registrations_place_only_the_routed_target(self):
        # #647/#646/#471: packages outside the shell can contribute actions without owning the command.
        panel = 'new PanelPlacement( "source", Source.Wrap, 10, () => UiText.Wrap )'
        menu = 'new MenuPlacement( ApplicationMenuLayout.Settings, "view-code", 20, () => UiText.Code )'
        self.assertEqual({'Source.Wrap', '"view-code"'}, command_matrix.placement_targets(panel + '\n' + menu))
        self.assertFalse(command_matrix.placement_targets('// ' + panel + '\n/* ' + menu + ' */'))
        row = next(row for row in self.rows if row['id'] == 'view-code')
        # #647. The source owner places view-code. The shared panel layout validates the contributions.
        location = 'src/BookProof.SourceEditing/SourceEditingModule.cs'
        self.assertNotIn('src/BookProof.App/Shell/Ribbon/ToolPanels.cs', row['placements'])
        self.assertIn(location, row['placements'])
        self.assertNotIn(location, row['handlers'])

    def test_workspace_table_requires_both_the_router_binding_and_the_host_call(self):
        # #647, #646 and #471: a visible picker label alone cannot prove correct command dispatch.
        owner = command_matrix.WORKSPACES
        host, adapter = command_matrix.WORKSPACE_HOST, command_matrix.WORKSPACE_ADAPTER
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, host, adapter)}
        self.assertTrue(command_matrix.workspace_registered(sources))
        for path, before, after in (
                (host, 'StudioWorkspaces.Register(', '// StudioWorkspaces.Register('),
                (adapter, 'WorkspaceRegistry.Register( router,', 'WorkspaceRegistry.Register( other,'),
                (adapter, 'WorkspaceRegistry.Register(', '// WorkspaceRegistry.Register('),
                (owner, 'in WorkspaceCommands )', 'in Choices )'),
                (owner, 'router.Register( command,', 'router.Register( other,'),
                (owner, 'open( kind )', 'open( WorkspaceKind.Edit )'),
                (owner, 'unavailable( kind )', 'unavailable( WorkspaceKind.Compare )')):
            with self.subTest(replacement=after):
                self.assertFalse(command_matrix.workspace_registered({**sources, path: sources[path].replace(before, after)}))

    def test_workspace_placement_reaches_the_picker_without_counting_icons_as_commands(self):
        # #646/#647 and #471. The stylesheet icon in the Styles row of fdbeb901 was not a stylesheet action.
        owner, adapter, picker = command_matrix.WORKSPACES, command_matrix.WORKSPACE_ADAPTER, command_matrix.WORKSPACE_PICKER
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, adapter, picker)}
        self.assertTrue(command_matrix.workspace_picker_bound(sources))
        for path, before, after in (
                (owner, 'Choices => WorkspaceCommands.Where', 'Choices => Other.Where'),
                (adapter, 'Choices => _registry.Choices;', 'Choices => [];'),
                (picker, 'WorkspaceChoice( command,', 'WorkspaceChoice( icon,')):
            with self.subTest(change=after):
                self.assertFalse(command_matrix.workspace_picker_bound({**sources, path: sources[path].replace(before, after)}))
        for row in self.rows:
            if row['id'].startswith('workspace-') and row['handlers'] == [command_matrix.relative(owner)]:
                self.assertIn(command_matrix.relative(picker), row['placements'])
            if row['id'] == 'stylesheet':
                self.assertNotIn(command_matrix.relative(picker), row['placements'])

    def test_provider_commands_require_both_modules_and_the_exact_reference_delegate(self):
        # #659, #646, #632. Omitting Zotero leaves the five identities but no connected provider handler.
        owner, provider = command_matrix.ZOTERO_STATE, command_matrix.ZOTERO_PANEL
        panel, startup = command_matrix.REFERENCE_PANEL, command_matrix.EDITING_STARTUP
        # #659 and #646. The reusable connection workflow must forward the same delegate to the provider's state.
        workflow = command_matrix.ZOTERO_WORKFLOW
        sources = {p: p.read_text(encoding='utf-8') for p in (owner, provider, panel, startup, workflow)}
        names = ('Library', 'Desktop', 'ConnectWeb', 'RefreshWeb', 'DisconnectWeb')
        expected = {owner.stem + '.' + key for key in names}
        bound = command_matrix.bound_zotero_commands
        self.assertEqual(expected, bound(sources))
        self.assertEqual(set(), bound(sources, ROOT / 'src/BookProof.App/References/ZoteroFeature.targets'))
        with tempfile.TemporaryDirectory() as directory:
            offline = Path(directory) / 'References.targets'
            feature = ROOT / 'src/BookProof.App/References/ReferencesFeature.targets'
            offline.write_text(feature.read_text(encoding='utf-8').replace('<Import Project="ZoteroFeature.targets" />', ''), encoding='utf-8')
            self.assertIn('Vipl.BookProof.References.ReferencesModule', command_matrix.studio_modules(offline))
            self.assertEqual(set(), bound(sources, offline))
        for path, old, new in ((startup, 'RegisterReferenceCommands();', ''),
                               (panel, 'RegisterZoteroCommands();', '// RegisterZoteroCommands();'),
                               (provider, '_commandRouter.Register,', '_commandRouter.RegisterPrefix,'),
                               (workflow, 'State.Register( register,', 'State.Register( unrelated,')):
            with self.subTest(disconnected=old):
                self.assertIn(old, sources[path])
                self.assertEqual(set(), bound({**sources, path: sources[path].replace(old, new)}))
        for name in names:
            with self.subTest(handler=name):
                call = 'register( ' + name + ','
                changed = sources[owner].replace(call, 'registerPrefix( ' + name + ',')
                self.assertEqual(expected - {owner.stem + '.' + name}, bound({**sources, owner: changed}))
        handled = [row['id'] for row in self.rows if row['handlers'] == [command_matrix.relative(owner)]]
        self.assertEqual(['citation-library', 'zotero-connect', 'zotero-web-connect',
                          'zotero-web-refresh', 'zotero-web-disconnect'], handled)

    def test_offline_reference_bindings_require_the_optional_module_and_exact_router(self):
        # #659, #646 and #632. A disabled feature retains declaration metadata but supplies no executable bindings.
        owner, panel, start = command_matrix.REFERENCE_BINDINGS, command_matrix.REFERENCE_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        library = {'Import', 'Add', 'Link'}
        tools = {'Usage', 'Coordinates', 'Locators', 'Compare', 'Unlink', 'Edit', 'Style', 'Bibliography', 'Settings', 'Refresh'}
        expected = {owner.stem + '.' + key for key in library | tools}
        self.assertEqual(expected, command_matrix.bound_reference_commands(sources))
        omitted = ROOT / 'src/BookProof.App/Lexicon/LexiconFeature.targets'
        self.assertEqual(set(), command_matrix.bound_reference_commands(sources, omitted))
        self.assertEqual(set(), command_matrix.bound_reference_commands({**sources, start: ''}))
        for name in library | tools:
            with self.subTest(handler=name):
                call = 'register( ' + name + ','
                changed = sources[owner].replace(call, 'registerPrefix( ' + name + ',')
                self.assertEqual(expected - {owner.stem + '.' + name},
                                 command_matrix.bound_reference_commands({**sources, owner: changed}))
        for group, retained in (('RegisterLibrary', tools), ('RegisterTools', library)):
            with self.subTest(group=group):
                call = 'references.' + group + '( _commandRouter.Register,'
                changed = sources[panel].replace(call, call.replace('_commandRouter', 'another'))
                self.assertEqual({owner.stem + '.' + key for key in retained},
                                 command_matrix.bound_reference_commands({**sources, panel: changed}))
        bound = [row['id'] for row in self.rows if row['handlers'] == [command_matrix.relative(owner)]]
        self.assertEqual(['import-references', 'add-citation', 'link-citation', 'unlink-citations', 'edit-citation',
                          'citation-style', 'insert-bibliography', 'bibliography-settings', 'refresh-citations',
                          'reference-usage', 'source-coordinates', 'reference-locators', 'compare-editions'], bound)

    def test_typography_requires_exact_bindings_and_the_content_subscription(self):
        # #646, #471 and #632. An individual case menu item cannot substitute for the palette command.
        owner, panel = command_matrix.TYPOGRAPHY_COMMANDS, command_matrix.TYPOGRAPHY
        start, editing = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing)}
        names = ('ChangeCase', 'Symbol', 'Dash', 'Variants', 'Quotes', 'Review', 'Space', 'Hyphen')
        expected = {'TypographyCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_typography_commands(sources))
        for name in names:
            with self.subTest(handler=name):
                call = 'router.Register( ' + name + ','
                changed = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'TypographyCommands.' + name},
                                 command_matrix.bound_typography_commands({**sources, owner: changed}))
        for path, call in ((start, '_commandRouter.RegisterContentGroup( RegisterEditingCommands );'),
                           (editing, 'RegisterTypographyCommands();'), (panel, 'typography.Register( _commandRouter,')):
            with self.subTest(call=call):
                changed = sources[path].replace(call, '// ' + call)
                self.assertEqual(set(), command_matrix.bound_typography_commands({**sources, path: changed}))

    def test_formatting_and_ink_require_exact_bindings_and_the_content_subscription(self):
        # #646, #471, #439 and #632. Formatting and ink share a router but own their registrations independently.
        start, editing = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL
        cases = (
            (command_matrix.INLINE_COMMANDS, command_matrix.INLINE_PANEL, 'formatting',
             ('Bold', 'Italic', 'Underline', 'Strikethrough', 'Superscript', 'Subscript', 'Clear', 'Copy', 'Apply')),
            (command_matrix.FONT_COMMANDS, command_matrix.FONT_PANEL, 'commands', ('Increase', 'Decrease', 'SmallCaps')),
            (command_matrix.INK_COMMANDS, command_matrix.INK_PANEL, 'commands', ('Pen', 'Pencil', 'Marker', 'Eraser')),
        )
        for owner, panel, instance, names in cases:
            sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, editing)}
            expected = {f'{owner.stem}.{name}' for name in names}
            self.assertEqual(expected, command_matrix.bound_editing_commands(sources, owner, panel))
            for name in names:
                with self.subTest(owner=owner, handler=name):
                    call = f'router.Register( {name},'
                    changed = sources[owner].replace(call, f'router.RegisterPrefix( {name},')
                    self.assertEqual(expected - {f'{owner.stem}.{name}'},
                                     command_matrix.bound_editing_commands({**sources, owner: changed}, owner, panel))
            for path, call in ((start, '_commandRouter.RegisterContentGroup( RegisterEditingCommands );'),
                               (editing, f'Register{owner.stem}();'), (panel, f'{instance}.Register( _commandRouter,')):
                with self.subTest(owner=owner, call=call):
                    changed = sources[path].replace(call, '// ' + call)
                    self.assertEqual(set(), command_matrix.bound_editing_commands({**sources, path: changed}, owner, panel))

    # #646 and #651. A visible History panel does not prove an installed dialog handler.
    def test_history_requires_the_live_router_and_exact_binding(self):
        start, host, command = command_matrix.EDITING_STARTUP, command_matrix.HISTORY_HOST, command_matrix.HISTORY_COMMAND
        sources = {path: path.read_text(encoding='utf-8') for path in (start, host, command)}
        self.assertTrue(command_matrix.history_registered(sources))
        for path, old, new in ((start, 'RegisterHistoryCommands();', '// RegisterHistoryCommands();'),
                               (host, 'history.Register( _commandRouter );', 'history.Register( other );'),
                               (command, 'router.Register(', 'router.RegisterPrefix(')):
            with self.subTest(path=path):
                changed = {**sources, path: sources[path].replace(old, new)}
                self.assertFalse(command_matrix.history_registered(changed))

    def test_drafts_require_exact_handlers_in_the_session_refresh_group(self):
        # #646, #471 and #632. The Apply check introduced in 2019c944 follows the session owner.
        owner, panel = command_matrix.DRAFT_COMMANDS, command_matrix.DRAFT_PANEL
        start, files = command_matrix.EDITING_STARTUP, command_matrix.FILE_PANEL
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start, files)}
        names = ('Pending', 'Apply', 'Selected', 'Discard', 'Undo', 'Redo')
        expected = {'DraftCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_draft_commands(sources))
        for name in names:
            with self.subTest(handler=name):
                call = 'router.Register( ' + name + ','
                changed = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'DraftCommands.' + name},
                                 command_matrix.bound_draft_commands({**sources, owner: changed}))
        for path, call in ((start, '_sessionCommands = _commandRouter.RegisterGroup( RegisterSessionCommands );'),
                           (files, 'RegisterDraftActions();'), (panel, 'drafts.Register( _commandRouter,')):
            with self.subTest(call=call):
                edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                self.assertEqual(set(), command_matrix.bound_draft_commands(edited))

    def test_project_file_commands_require_exact_bindings_and_the_live_file_adapter(self):
        # #646, #471 and #632 (2019c944). A save callback or report format cannot stand in for an exact command key.
        blocking = next(row for row in self.rows if row['id'] == 'show-blocking-error')
        self.assertEqual(['src/BookProof.Shell/Projects/ProjectFileCommands.cs'], blocking['handlers'])
        self.assertTrue(blocking['registered'])
        self.assertEqual('Validation', blocking['category'])
        self.assertEqual([], blocking['placements'])
        owner, panel, start = command_matrix.PROJECT_FILES, command_matrix.FILE_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Save', 'Export', 'Readiness', 'OpenProject', 'Original', 'Revision', 'Pdf',
                 'RemoveOriginal', 'RemoveRevision', 'ShowBlock')
        expected = {'ProjectFileCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_project_files(sources))
        for name in names:
            with self.subTest(command=name):
                call = 'router.Register( ' + name + ','
                broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'ProjectFileCommands.' + name},
                                 command_matrix.bound_project_files({**sources, owner: broken}))
        for path, call in ((start, 'RegisterFileCommands();'), (panel, 'files.Register( _commandRouter,')):
            with self.subTest(adapter=call):
                self.assertFalse(command_matrix.bound_project_files({**sources, path: sources[path].replace(call, '// ' + call)}))

    def test_report_formats_require_individual_findings_handlers(self):
        # #646 and #681. A project file action cannot substitute for any of the three export handlers.
        owner, panel, start = command_matrix.REPORT_COMMANDS, command_matrix.FILE_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Report', 'Html', 'Text')
        expected = {'ValidationReportCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_project_files(sources, owner))
        for name in names:
            call = 'router.Register( ' + name + ','
            broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
            self.assertEqual(expected - {'ValidationReportCommands.' + name},
                             command_matrix.bound_project_files({**sources, owner: broken}, owner))
        for path, call in ((start, 'RegisterFileCommands();'), (panel, 'reports.Register( _commandRouter,')):
            self.assertFalse(command_matrix.bound_project_files({**sources, path: sources[path].replace(call, '// ' + call)}, owner))

    def test_notes_and_index_require_exact_bindings_and_the_startup_adapter(self):
        # #646, #471 and #632. The six handlers are direct RichContent registrations made once at window startup.
        owner, panel, start = command_matrix.APPARATUS_COMMANDS, command_matrix.APPARATUS_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Renumber', 'Footnote', 'Endnote', 'IndexEntry', 'Index', 'Remove')
        expected = {'ApparatusCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_apparatus_commands(sources))
        for name in names:
            with self.subTest(command=name):
                call = 'router.Register( ' + name + ','
                broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'ApparatusCommands.' + name},
                                 command_matrix.bound_apparatus_commands({**sources, owner: broken}))
        for path, call in ((start, 'RegisterFootnoteCommands();'), (panel, 'apparatus.Register( _commandRouter,')):
            with self.subTest(adapter=call):
                self.assertFalse(command_matrix.bound_apparatus_commands({**sources, path: sources[path].replace(call, '// ' + call)}))

    def test_markers_require_exact_bindings_and_the_startup_adapter(self):
        # #646, #471 and #632. The five page marker, break and anchor handlers are direct RichContent registrations.
        owner, panel, start = command_matrix.MARKER_COMMANDS, command_matrix.MARKER_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Page', 'NextPage', 'ScanPage', 'ThematicBreak', 'Anchor')
        expected = {'MarkerCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_marker_commands(sources))
        for name in names:
            with self.subTest(command=name):
                call = 'router.Register( ' + name + ','
                broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'MarkerCommands.' + name},
                                 command_matrix.bound_marker_commands({**sources, owner: broken}))
        for path, call in ((start, 'RegisterPageMarkerCommands();'), (panel, 'markers.Register( _commandRouter,')):
            with self.subTest(adapter=call):
                self.assertFalse(command_matrix.bound_marker_commands({**sources, path: sources[path].replace(call, '// ' + call)}))

    def test_contents_require_exact_bindings_and_the_startup_adapter(self):
        # #646, #471 and #632. The four contents and overview handlers are direct EpubStructure registrations.
        owner, panel, start = command_matrix.CONTENTS_COMMANDS, command_matrix.CONTENTS_PANEL, command_matrix.EDITING_STARTUP
        # #679. Disconnect the host and the editor separately. Neither hop alone binds a command.
        adapter = command_matrix.STRUCTURE_PANEL
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, adapter, panel, start)}
        names = ('Edit', 'Generate', 'PageList', 'Overview')
        expected = {'ContentsCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_contents_commands(sources))
        for name in names:
            with self.subTest(command=name):
                call = 'router.Register( ' + name + ','
                broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'ContentsCommands.' + name},
                                 command_matrix.bound_contents_commands({**sources, owner: broken}))
        for path, call in ((start, 'RegisterContentsCommands();'), (adapter, 'StructureEditor.RegisterContents( _commandRouter )'),
                           (panel, 'contents.Register( router,')):
            with self.subTest(adapter=call):
                self.assertFalse(command_matrix.bound_contents_commands({**sources, path: sources[path].replace(call, '// ' + call)}))

    def test_style_commands_require_exact_bindings_and_the_startup_adapter(self):
        # #646, #471 and #632. The fifteen library and two selection handlers are direct Formatting registrations.
        # The per-style namespaces are dynamic prefixes and never count as a fixed command.
        owner, panel, start = command_matrix.STYLE_COMMANDS, command_matrix.STYLE_PANEL, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        names = ('Modify', 'New', 'Duplicate', 'Delete', 'Usage', 'RemoveUnused', 'FindInstances', 'Inventory', 'Replace',
                 'Merge', 'Import', 'Export', 'Rename', 'Themes', 'Optimize', 'Update', 'FromSelection')
        expected = {'StyleCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_style_commands(sources))
        self.assertEqual(6, sources[owner].count('router.RegisterPrefix( '))
        for name in names:
            with self.subTest(command=name):
                call = 'router.Register( ' + name + ','
                broken = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'StyleCommands.' + name},
                                 command_matrix.bound_style_commands({**sources, owner: broken}))
        for path, call in ((start, 'RegisterStyleCommands();'), (panel, 'styles.Register( _commandRouter,')):
            with self.subTest(adapter=call):
                self.assertFalse(command_matrix.bound_style_commands({**sources, path: sources[path].replace(call, '// ' + call)}))

    def test_package_commands_require_exact_handlers_in_the_session_refresh_group(self):
        # #646, #471 and #632. Metadata, the cover and the manifest are direct EpubStructure registrations that
        # refresh with the session, as the host registrations did.
        owner, panel = command_matrix.PACKAGE_COMMANDS, command_matrix.PACKAGE_PANEL
        start, files = command_matrix.EDITING_STARTUP, command_matrix.FILE_PANEL
        # #679. Disconnect the host and the editor separately. Neither hop alone binds a command.
        adapter = command_matrix.STRUCTURE_PANEL
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, adapter, panel, start, files)}
        names = ('Metadata', 'Cover', 'Manifest')
        expected = {'PackageCommands.' + name for name in names}
        self.assertEqual(expected, command_matrix.bound_package_commands(sources))
        for name in names:
            with self.subTest(handler=name):
                call = 'router.Register( ' + name + ','
                changed = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                self.assertEqual(expected - {'PackageCommands.' + name},
                                 command_matrix.bound_package_commands({**sources, owner: changed}))
        for path, call in ((start, '_sessionCommands = _commandRouter.RegisterGroup( RegisterSessionCommands );'),
                           (files, 'RegisterMetadataCommands();'), (adapter, 'StructureEditor.RegisterPackage( _commandRouter )'),
                           (panel, 'package.Register( router,')):
            with self.subTest(call=call):
                edited = {**sources, path: sources[path].replace(call, '// ' + call)}
                self.assertEqual(set(), command_matrix.bound_package_commands(edited))

    def test_links_and_images_require_exact_bindings_and_the_content_subscription(self):
        # #646, #471 and #632. Two link and three image handlers are direct RichContent registrations in the editing
        # group. Remove image has no palette entry; only its exact registration makes the ribbon button work.
        start, editing = command_matrix.EDITING_STARTUP, command_matrix.EDITING_PANEL
        cases = ((command_matrix.LINK_COMMANDS, command_matrix.LINK_PANEL, ('Link', 'CrossReference'), 'links.Register( _commandRouter,'),
                 (command_matrix.IMAGE_COMMANDS, command_matrix.IMAGE_PANEL, ('Edit', 'Align', 'Remove'), 'images.Register( _commandRouter,'))
        paths = {start, editing, *(path for case in cases for path in case[:2])}
        sources = {path: path.read_text(encoding='utf-8') for path in paths}
        for owner, panel, names, adapter in cases:
            expected = {owner.stem + '.' + name for name in names}
            self.assertEqual(expected, dict(command_matrix.bound_object_commands(sources))[owner])
            for name in names:
                with self.subTest(handler=name):
                    call = 'router.Register( ' + name + ','
                    changed = sources[owner].replace(call, call.replace('Register(', 'RegisterPrefix('))
                    self.assertEqual(expected - {owner.stem + '.' + name},
                                     dict(command_matrix.bound_object_commands({**sources, owner: changed}))[owner])
            for path, call in ((start, '_commandRouter.RegisterContentGroup( RegisterEditingCommands );'),
                               (editing, 'Register' + owner.stem + '();'), (panel, adapter)):
                with self.subTest(call=call):
                    changed = sources[path].replace(call, '// ' + call)
                    self.assertNotIn(owner, dict(command_matrix.bound_object_commands({**sources, path: changed})))

    def test_panel_layout_does_not_inherit_focus_registrations(self):
        # #646 and #471. The panel startup, live adapter and all seven handlers must reach the window router.
        owner, panel, start = command_matrix.PANEL_LAYOUT, command_matrix.WORKSPACE_HOST, command_matrix.EDITING_STARTUP
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, panel, start)}
        expected = {'PanelLayoutCommands.' + key for key in ('Dock', 'Hide', 'Balance', 'Divider', 'Collapse', 'Automatic', 'Refresh')}
        self.assertEqual(expected, command_matrix.bound_panel_layout(sources))
        for key in expected:
            call = 'router.Register( ' + key.split('.')[1] + ','
            edited = {**sources, owner: sources[owner].replace(call, '// ' + call)}
            self.assertEqual(expected - {key}, command_matrix.bound_panel_layout(edited))
        for path, call in ((start, 'RegisterWorkspaceCommands();'), (panel, 'RegisterPanelCommands();'),
                           (panel, 'layout.Register( _commandRouter,')):
            with self.subTest(call=call):
                self.assertEqual(set(), command_matrix.bound_panel_layout({**sources, path: sources[path].replace(call, '// ' + call)}))

    def test_panel_focus_groups_require_exact_bindings_and_preserve_palette_slots(self):
        # #646/#632: only registered groups count. A prefix, unrelated action or unused table
        # must not restore a missing handler. #471 also preserves the palette order.
        owner = command_matrix.PANEL_FOCUS
        host = command_matrix.WORKSPACE_HOST
        sources = {path: path.read_text(encoding='utf-8') for path in (owner, host, command_matrix.EDITING_STARTUP)}
        commands = [row['id'] for row in self.rows]
        for previous, group, following in (
                ('stylesheet', ['focus-changes', 'focus-book'], 'book-contents'),
                ('refresh-outline', ['focus-inspector', 'focus-correction', 'focus-validation',
                                     'focus-find', 'focus-pdf-alignment'], 'auto-panels')):
            self.assertEqual(group, commands[commands.index(previous) + 1:commands.index(following)])
            for row in self.rows:
                if row['id'] in group:
                    self.assertEqual(['src/BookProof.Shell/PanelFocusCommands.cs'], row['handlers'])
                    self.assertEqual('Panels', row['category'])

        def replace(path, before, after):
            self.assertIn(before, sources[path])
            return command_matrix.bound_focus_groups({**sources, path: sources[path].replace(before, after)})

        self.assertEqual({'PanelFocusCommands.Navigation'}, replace(owner, 'Concat( Tools )', 'Concat( Navigation )'))
        for path, before, after in (
                (command_matrix.EDITING_STARTUP, 'RegisterWorkspaceCommands();', '// RegisterWorkspaceCommands();'),
                (host, 'RegisterPanelCommands();', '// RegisterPanelCommands();'),
                (host, 'PanelFocusCommands.Register(', '// PanelFocusCommands.Register('),
                (owner, 'router.Register( command.Id,', 'router.Register( command.Title,'),
                (owner, 'router.Register(', 'router.RegisterPrefix('),
                (owner, 'DefaultPane( command.Id )', 'DefaultPane( other )'),
                (owner, 'focus( pane )', 'focus( command.Id )'),
                (owner, 'Prefix = "focus-"', 'Prefix = "other-"')):
            with self.subTest(replacement=after):
                self.assertFalse(replace(path, before, after))

    def test_category_choices_have_to_reach_the_menu(self):
        # #646: building the choices in isolation or commenting out a menu is not evidence of placement.
        menu = 'RibbonIconMenu( UiText.RibbonProblemCategory, "layers", ValidationCategoryMenu.Choices() )'
        self.assertRegex(menu, command_matrix.CATEGORY_PLACEMENT)
        for wrong in ('// ' + menu, 'var unused = ValidationCategoryMenu.Choices();', menu.replace('Choices()', 'Ids')):
            self.assertNotRegex(wrong, command_matrix.CATEGORY_PLACEMENT)

    def test_only_a_complete_table_supplies_all_its_keys(self):
        # #646/#632: registration of an arbitrary subset must not stand in for a complete table.
        raw = '_commandRouter.Register( [ .. ValidationCategoryCommands.Ids ], Apply );'
        key = 'ValidationCategoryCommands.Ids'
        self.assertIn(key, command_matrix.registration_keys(raw))
        for wrong in ('// ' + raw, raw.replace('.Ids', '.Ids.Take( 1 )'), raw.replace('.Ids', '.Other'),
                      raw.replace('ValidationCategoryCommands', 'TableEditingCommands')):
            self.assertNotIn(key, command_matrix.registration_keys(wrong))

    def test_module_command_has_its_typed_handler_and_all_surfaces(self):
        # #653/#646: dictionary lookup disappeared from #471 when its metadata moved to the Lexicon module.
        row = next(row for row in self.rows if row['id'] == 'dictionary-lookup')
        self.assertEqual('Review', row['category'])
        self.assertTrue(row['registered'])
        self.assertEqual(['src/BookProof.Lexicon/DictionaryLookupCommand.cs'], row['handlers'])
        # #647, #653 and #671. Full Studio contributes the Reading group. Keep all three independent surfaces.
        self.assertCountEqual(['RibbonModule.cs', 'StudioWindow.WorkspaceRibbon.cs',
                               'StudioWindow.DesignContextMenu.cs'], [Path(path).name for path in row['placements']])

    def test_source_menu_tracks_the_installed_formatting_tables(self):
        # #654 and #677. Code supplies paste and completion itself. Formatting contributes six commands by table.
        placed = {row['id'] for row in self.rows if 'src/BookProof.Formatting/SourceFormattingMenu.cs' in row['placements']}
        self.assertEqual({'clear-formatting', 'copy-formatting', 'apply-formatting', 'typography',
                          'insert-nbsp', 'insert-soft-hyphen'}, placed)

    def test_module_definition_alone_does_not_prove_registration(self):
        # #646: a handler's constant may still be referenced by metadata after its registration disappears.
        directory = ROOT / 'src/BookProof.Lexicon'
        module = directory / 'DictionaryModule.cs'
        handler = directory / 'DictionaryLookupCommand.cs'
        sources = {path: path.read_text(encoding='utf-8') for path in (module, handler)}
        registration = 'services.AddSingleton<IStudioContentCommand, DictionaryLookupCommand>();'
        for replacement in ('', '// ' + registration):
            with self.subTest(replacement=replacement):
                edited = {**sources, module: sources[module].replace(registration, replacement)}
                definitions, handlers, _ = command_matrix.module_catalog(edited)
                self.assertIn(('dictionary-lookup', 'Review'), command_matrix.catalog(definitions))
                self.assertNotIn('dictionary-lookup', handlers)

    def test_only_the_command_router_can_register_a_catalog_id(self):
        # #646/#632: unrelated Register callbacks and action arguments falsely attributed these commands to dialogs.
        for identifier, path in (('save', 'BookProof.Shell/Projects/ProjectFileCommands.cs'),
                                 ('layout-save', 'BookProof.Shell/LayoutCommands.cs'),
                                 ('apply-drafts', 'BookProof.Shell/DraftCommands.cs')):
            with self.subTest(identifier=identifier):
                row = next(item for item in self.rows if item['id'] == identifier)
                self.assertTrue(row['registered'])
                self.assertEqual(['src/' + path], row['handlers'])

    def test_registration_uses_only_exact_router_keys(self):
        # #646/#632: a prefix, callback or spread expression cannot prove an exact command registration.
        source = '''
            _commandRouter.RegisterPrefix( "focus-", _ => Open( "focus-book" ) );
            Views.Register( () => Close( "save" ) );
            // _commandRouter.Register( "deleted", Undo );
            _commandRouter.Register( FileCommandRules.Apply, () => Show( "cancel" ) );
            _commandRouter.Register(
                [ "accept", "restore", EditCommand, .. actions.Select( x => x.Id ) ], Apply );
        '''
        self.assertEqual({'FileCommandRules.Apply', '"accept"', '"restore"', 'EditCommand'},
                         command_matrix.registration_keys(source))

    def test_omitted_feature_cannot_supply_a_handler_or_placement(self):
        # #645/#646: source still exists on disk when the manifest does not import the Lexicon feature.
        app = ROOT / 'src/BookProof.App'
        sources = {path: path.read_text(encoding='utf-8') for path in (ROOT / 'src/BookProof.Lexicon').glob('*.cs')}
        without_lexicon = app / 'References/ReferencesFeature.targets'
        self.assertEqual(('', {}, {}), command_matrix.module_catalog(sources, without_lexicon))

    def test_literal_review_actions_require_the_matching_loop_key(self):
        # #646: a table entry proves a handler only when the router receives the ID from that entry.
        # Keep 2019c944's original parser example after the move to exact bindings in ReviewCommands.
        source = '''
    private void RegisterReviewActionCommands()
    {
        foreach ( var ( id, action ) in new[]
        {
            ( "accept", ChangeReviewAction.AcceptRevision ),
            ( "restore", ChangeReviewAction.RestoreOriginal ),
            ( "apply-next", ChangeReviewAction.ApplyCorrection )
        } )
        {
            _commandRouter.Register( id, () => ApplyReviewActionAsync( action ),
                () => VisibleChangeUnavailable() ?? ( action != ChangeReviewAction.AcceptRevision ? DraftPolicy.RevisionChangeBlocked( Session.Buffers ) : null ) );
        }
    }
        '''
        review = {'"accept"', '"restore"', '"apply-next"'}
        self.assertTrue(review.issubset(command_matrix.registration_keys(source)))
        wrong_key = source.replace('_commandRouter.Register( id,', '_commandRouter.Register( other,')
        self.assertTrue(review.isdisjoint(command_matrix.registration_keys(wrong_key)))

    def test_every_catalog_command_has_a_router_registration(self):
        # #646 and #471: a ribbon or menu that mentions the command cannot serve as its handler.
        missing = [row['id'] for row in self.rows if not row['registered']]
        self.assertEqual([], missing)

    def test_local_command_lists_must_reach_the_router_intact(self):
        # #646 and #632: partial lists, accidental keys and menu references must leave missing IDs visible.
        # Inline formatting moved to exact Formatting bindings; its f2f414a9 spread stays here as a fixture.
        inline = '''
            private static readonly ImmutableArray<string> InlineCommandIds = [ "bold", "italic" ];
            _commandRouter.Register( [ .. InlineCommandIds ], ToggleInlineFormattingAsync, _ => InlineFormattingUnavailable() );
        '''
        # #439 and #654. Keep the 6ae88a46 tuple registration as a regression fixture after the ink move.
        ink = '''
            private static readonly ( InkMode Mode, string Command )[] InkCommands = [ ( InkMode.Marker, "ink-marker" ) ];
            foreach ( var ( mode, command ) in InkCommands )
            {
                _commandRouter.Register( command, () => InkInput.ToggleInkMode( mode ), DesignViewUnavailable );
            }
        '''
        for source, key, before, after in (
                (inline, 'italic', '.. InlineCommandIds', '.. InlineCommandIds.Take( 1 )'),
                (ink, 'ink-marker', '_commandRouter.Register( command,', '_commandRouter.Register( mode,')):
            with self.subTest(key=key):
                literal = f'"{key}"'
                self.assertIn(literal, command_matrix.registration_keys(source))
                self.assertNotIn(literal, command_matrix.registration_keys(source.replace(before, after)))

    def test_page_break_spread_requires_the_id_column(self):
        # #646 and #632. Retain the f2f414a9 projection test after DocumentFlowCommands adopted exact registrations.
        source = '''
            private static readonly ( string Id, PageBreakDisplay Display )[] PageBreakCommands =
            [
                ( "page-breaks-zigzag", PageBreakDisplay.Zigzag ),
                ( "page-breaks-line", PageBreakDisplay.Line ),
                ( "page-breaks-hidden", PageBreakDisplay.Hidden )
            ];
            _commandRouter.Register( [ .. PageBreakCommands.Select( command => command.Id ) ], ShowPageBreaksAsync, _ => BookViewUnavailable() );
        '''
        expected = {'"page-breaks-zigzag"', '"page-breaks-line"', '"page-breaks-hidden"'}
        self.assertEqual(expected, command_matrix.registration_keys(source))
        self.assertEqual(set(), command_matrix.registration_keys(source.replace('command => command.Id', 'command => command.Display')))

    def test_comparison_toggle_spread_requires_the_declared_list(self):
        # #646 and #632. Keep the original f2f414a9 spread fixture after the move to exact bindings.
        source = '''
            private const string IgnoreWhitespaceCommand = "ignore-whitespace";
            private const string IgnoreSoftHyphensCommand = "ignore-soft-hyphens";
            private const string IncludeHiddenCommand = "include-hidden";
            private static readonly ImmutableArray<string> ComparisonToggleCommands = [ IgnoreWhitespaceCommand, IgnoreSoftHyphensCommand, IncludeHiddenCommand ];
            _commandRouter.Register( [ .. ComparisonToggleCommands ], ToggleComparisonOptionAsync, _ => ComparisonContentUnavailable() );
        '''
        self.assertIn('"ignore-whitespace"', command_matrix.registration_keys(source))
        changed = source.replace('.. ComparisonToggleCommands', '.. OtherIds')
        self.assertNotIn('"ignore-whitespace"', command_matrix.registration_keys(changed))

    def test_review_batch_tuple_registration_uses_the_command_id(self):
        # #646 and #632. Retain f2f414a9's multi-entry row parser mutation alongside live module mutations.
        source = '''
    private static readonly ( string Id, ReviewBatchScope Scope )[] ReviewBatchCommands = [
        ( "accept-file", ReviewBatchScope.SelectedFile ), ( "accept-visible", ReviewBatchScope.VisibleQueue ),
        ( "batch-whole-book", ReviewBatchScope.WholeBook ), ( "batch-selected", ReviewBatchScope.SelectedChanges )
    ];
        foreach ( var ( id, scope ) in ReviewBatchCommands )
        {
            _commandRouter.Register( id, () => AcceptReviewBatchAsync( scope ), () => ReviewBatchUnavailable( scope ) );
        }
        '''
        self.assertIn('"batch-selected"', command_matrix.registration_keys(source))
        wrong = source.replace('Register( id,', 'Register( other,')
        self.assertNotIn('"batch-selected"', command_matrix.registration_keys(wrong))

    def test_local_tuple_registration_still_requires_complete_iteration(self):
        # #646 and #632. Preserve f2f414a9's original local parser case alongside the new module tests.
        source = '''
            private static readonly ( string Id, string Label, SynchronizationMode Value )[] SyncModes = [
                ( "sync-locked", UiText.SyncLockedMenu, SynchronizationMode.Locked ),
                ( "sync-manual", UiText.SyncManualMenu, SynchronizationMode.Manual ) ];
            foreach ( var ( id, _, mode ) in SyncModes )
            {
                _commandRouter.Register( id, () => SetSyncMode( mode ) );
            }
        '''
        self.assertIn('"sync-locked"', command_matrix.registration_keys(source))
        truncated = source.replace('in SyncModes )', 'in SyncModes.Take( 1 ) )')
        self.assertNotIn('"sync-locked"', command_matrix.registration_keys(truncated))

    def test_second_file_constant_requires_its_own_exact_registration(self):
        # #646 and #632. Preserve the multiple-constant parser case from f2f414a9. The actual file-references
        # registration moved to EpubFileCommands and its wrong-key mutation is checked against that live source.
        source = '''
            private const string SectionBreakCommand = "insert-section-break", FileReferencesCommand = "file-references";
            _commandRouter.Register( FileReferencesCommand, FindSelectedFileReferencesAsync, () => FileStructureUnavailable( true ) );
        '''
        literal = '"file-references"'
        self.assertIn(literal, command_matrix.registration_keys(source))
        changed = source.replace('Register( FileReferencesCommand,', 'Register( other,')
        self.assertNotIn(literal, command_matrix.registration_keys(changed))

    def test_dictionary_registration_rejects_values_in_place_of_ids(self):
        # #646 and #632. Retain the original e271000b dictionary case after Findings moved to typed rows.
        source = '''
            private static readonly Dictionary<string, FindingLevel?> ProblemFilterCommands = new( StringComparer.Ordinal )
            {
                [ "problem-filter-errors" ] = FindingLevel.Error
            };
            _commandRouter.Register( [ .. ProblemFilterCommands.Keys ], Apply );
        '''
        self.assertEqual({'"problem-filter-errors"'}, command_matrix.registration_keys(source))
        self.assertFalse(command_matrix.registration_keys(source.replace('.Keys', '.Values')))

    def test_theme_projection_registers_only_the_complete_command_column(self):
        # #646: theme selectors also use these names, but only the host projection supplies all theme handlers.
        shared = {'StudioThemes.' + name: entry for name, entry in command_matrix.tuple_commands(command_matrix.THEMES.read_text())}
        host = ROOT / 'src/BookProof.App/Studio/Shell/StudioWindow.WorkspaceLayout.cs'
        source = host.read_text(encoding='utf-8')
        for replacement in ('choice.Preference', 'other.Command', 'choice.Command ).Take( 1'):
            with self.subTest(replacement=replacement):
                self.assertIn('"theme-graphite"', command_matrix.registration_keys(source, shared))
                edited = source.replace('choice.Command', replacement)
                self.assertNotIn('"theme-graphite"', command_matrix.registration_keys(edited, shared))

    def test_annotation_margins_cover_the_complete_enum_and_need_every_exact_command(self):
        # #646 and #632 (f2f414a9). Exact registrations replace the enum loop. A subset, another key or a prefix must fail.
        path = ROOT / 'src/BookProof.Core/Workspace/ReadingAnnotations.cs'
        members = path.read_text(encoding='utf-8').split('public enum AnnotationMargin', 1)[1].split('{', 1)[1].split('}', 1)[0]
        sides = {item.strip().lower() for item in members.split(',') if item.strip()}
        self.assertEqual({'none', 'left', 'right', 'both'}, sides)
        owner = command_matrix.DISPLAY_COMMANDS
        self.assertEqual({'annotation-margin-' + side for side in sides} | {'annotation-margin-wider', 'annotation-margin-narrower'},
                         set(command_matrix.portable_commands(owner, 'Margins')))

    def test_reading_display_and_navigation_use_the_correct_groups_and_exact_router(self):
        # #655, #646, #441, #435 and #632. Follow all three registration paths through the bookmark adapter.
        start, group = command_matrix.READING_STARTUP, command_matrix.BOOKMARK_PANEL
        notes, ribbon = command_matrix.READING_TOOLS, command_matrix.READING_CONTROLS
        display, navigation = command_matrix.DISPLAY_COMMANDS, command_matrix.READING_NAVIGATION
        pages, picker = command_matrix.SOURCE_PAGES, command_matrix.PAGE_CONTROLS
        sources = {path: path.read_text(encoding='utf-8') for path in (start, group, notes, ribbon, display, navigation, pages, picker)}
        expected = dict(command_matrix.bound_reading_controls(sources))
        for owner, names in ((display, ('Show', 'None', 'Left', 'Right', 'Both', 'Wider', 'Narrower')),
                             (pages, ('Previous', 'Next', 'GoToPage')),
                             (navigation, ('Clean', 'First', 'Last', 'Previous', 'Next', 'ScreenBack', 'ScreenForward', 'Justify'))):
            self.assertEqual({owner.stem + '.' + name for name in names}, expected[owner])
            for name in names:
                call = 'router.Register( ' + name + ','
                for wrong in ('// ' + call, 'router.Register( Other,', 'router.RegisterPrefix( ' + name + ','):
                    with self.subTest(owner=owner, command=name, invalid=wrong):
                        changed = {**sources, owner: sources[owner].replace(call, wrong)}
                        remaining = expected[owner] - {owner.stem + '.' + name}
                        self.assertEqual({**expected, owner: remaining}, dict(command_matrix.bound_reading_controls(changed)))
        for path, call, owner in (
                (start, 'RegisterBookmarkCommands();', None),
                (group, 'Reader.RegisterCommands( _commandRouter, UiText.Lookup );', display),
                (group, '_commandRouter.RegisterContentGroup( RegisterReadingRibbonCommands );', navigation),
                (group, '_commandRouter.RegisterContentGroup( RegisterSourcePages );', pages),
                (notes, 'display.Register( router,', display),
                (picker, 'commands.Register( _commandRouter,', pages),
                (ribbon, 'navigation.Register( _commandRouter,', navigation)):
            with self.subTest(call=call):
                changed = {**sources, path: sources[path].replace(call, '// ' + call)}
                remaining = {} if owner is None else {key: value for key, value in expected.items() if key != owner}
                self.assertEqual(remaining, dict(command_matrix.bound_reading_controls(changed)))

    def test_every_row_has_a_category(self):
        self.assertEqual([], [row['id'] for row in self.rows if not row['category']])

    def test_commands_named_by_no_test_do_not_grow(self):
        # #471 "screenshot fixtures and tests": a command added to the catalog comes with a test that names it.
        untested = [row['id'] for row in self.rows if not row['tests']]
        self.assertLessEqual(len(untested), UNTESTED_LIMIT, 'Commands named by no test: ' + ', '.join(untested))

    def test_commands_described_by_no_coverage_document_do_not_grow(self):
        # #604 "update coverage docs with concrete test identifiers": a new command is described where it is placed.
        undescribed = [row['id'] for row in self.rows if not row['coverage']]
        self.assertLessEqual(len(undescribed), UNDESCRIBED_LIMIT, 'Commands described by no coverage document: ' + ', '.join(undescribed))

    def test_every_focus_command_is_registered_by_its_own_identifier(self):
        # TD-79 (proposed in #527), "the matrix then lists a handler for every focus-* ID": an open "focus-" prefix
        # registration left catalog focus commands without a handler of their own, so a renamed panel or command passed
        # startup verification and the matrix and failed only when a person clicked it.
        unregistered = [row['id'] for row in self.rows if row['id'].startswith('focus-') and not row['registered']]
        self.assertEqual([], unregistered, 'Focus commands without their own registration')

    def test_the_rendered_matrix_lists_every_command_once(self):
        text = command_matrix.render()
        for row in self.rows:
            self.assertEqual(1, text.count(f'| `{row["id"]}` |'), row['id'])


if __name__ == '__main__':
    unittest.main()
