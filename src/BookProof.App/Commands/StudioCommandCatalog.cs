using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia.Input;
using Vipl.BookProof.Automation;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Proofing;
using Vipl.BookProof.Reading;
using Vipl.BookProof.RichContent;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Compare;

namespace Vipl.BookProof.App.Commands;

internal static class StudioCommandCatalog
{
    private static readonly ConditionalWeakTable<CultureInfo, CommandDefinition[]> Catalogs = new();
    private static readonly ImmutableArray<( StudioCommandSurface Surface, string Id )> ModulePlacements =
        [ .. FullStudioModules.Modules.OfType<IStudioCommandModule>().SelectMany( module => module.Placements ) ];

    internal static CommandDefinition[] Definitions => Catalogs.GetValue( CultureInfo.CurrentUICulture, _ => CreateDefinitions() );

    internal static IEnumerable<CommandDefinition> On( StudioCommandSurface surface ) =>
        ModulePlacements.Where( placement => placement.Surface == surface )
            .Select( placement => Definitions.Single( definition => definition.Id == placement.Id ) );

    internal static void VerifyModuleCatalog( IReadOnlyList<CommandDefinition> definitions ) => VerifyModuleCatalog( definitions, ModulePlacements );

    /// <summary>Validates command definitions and contributed placements before any workspace creates controls.</summary>
    internal static void VerifyModuleCatalog( IReadOnlyList<CommandDefinition> definitions, IEnumerable<( StudioCommandSurface Surface, string Id )> placements )
    {
        CommandRouter.VerifyDefinitions( definitions );
        CommandCatalog.VerifyPlacements( definitions, placements );
    }

    private static IEnumerable<CommandDefinition> FeatureEntries( ImmutableArray<( string Id, string TitleKey, string Icon )> entries, string category,
        bool refreshOnContentChange = false ) =>
        entries.Select( entry => new CommandDefinition( entry.Id, UiText.Lookup( entry.TitleKey ), category, Icon: entry.Icon, RefreshOnContentChange: refreshOnContentChange ) );

    private static CommandShortcut TabShortcut( string id )
    {
        var ( key, shift ) = DocumentTabCommands.Shortcut( id );
        var modifiers = shift ? ShortcutKeys.Command | ShortcutKeys.Shift : ShortcutKeys.Command;
        return new( Enum.Parse<Key>( key.ToString() ), modifiers );
    }

    private static CommandShortcut? EditorShortcut( SourceShortcut? shortcut )
    {
        if ( shortcut is null )
            return null;
        var modifiers = shortcut.Command ? ShortcutKeys.Command : ShortcutKeys.None;
        if ( shortcut.Shift )
        {
            modifiers |= ShortcutKeys.Shift;
        }
        return new( Enum.Parse<Key>( shortcut.Key.ToString() ), modifiers, ShortcutScope.Source );
    }

    private static CommandShortcut ProblemShortcut( string id ) => new( Key.F8, id == ProblemNavigationCommands.Previous ? ShortcutKeys.Shift : ShortcutKeys.None );

    private static CommandDefinition[] CreateDefinitions() => [
        new( "bold", UiText.Bold, UiText.Font, new( Key.B, ShortcutKeys.Command ), Icon: "bold" ),
        new( "italic", UiText.Italic, UiText.Font, new( Key.I, ShortcutKeys.Command ), Icon: "italic" ),
        new( "underline", UiText.Underline, UiText.Font, new( Key.U, ShortcutKeys.Command ), Icon: "underline" ),
        new( "strikethrough", UiText.Strikethrough, UiText.Font, Icon: "strikethrough" ),
        .. FeatureEntries( ListCommands.Definitions, UiText.Paragraph ),
        new( "insert-link", UiText.InsertOrEditLink, UiText.Edit, Icon: "link" ),
        new( "insert-image", UiText.InsertOrEditImage, UiText.Edit, Icon: "image" ),
        new( "insert-caption", UiText.RibbonInsertCaption, UiText.Insert, Icon: "comment" ),
        new( "list-of-figures", UiText.RibbonListOfFigures, UiText.RibbonReferences, Icon: "list" ),
        new( "insert-index", UiText.RibbonInsertIndex, UiText.RibbonReferences, Icon: "book", RefreshOnContentChange: true ),
        .. ReferenceCommands.Definitions,
        new( "accessibility-audit", UiText.RibbonAccessibilityAudit, UiText.Validation, Icon: "eye" ),
        new( "apply-selected-drafts", UiText.RibbonApplySelectedDrafts, UiText.EPUB, Icon: "accept", RefreshOnContentChange: true ),
        new( "image-align", UiText.RibbonImageAlignment, UiText.Image, Icon: "align-center" ),
        new( "insert-footnote", UiText.InsertOrEditFootnote, UiText.Edit, Icon: "footnote", RefreshOnContentChange: true ),
        new( "insert-page", UiText.InsertOrEditPageMarker, UiText.Edit, Icon: "page-anchor", RefreshOnContentChange: true ),
        new( "insert-thematic-break", UiText.RibbonThematicBreak, UiText.Insert, Icon: "thematic-break", RefreshOnContentChange: true ),
        new( "insert-section-break", UiText.RibbonSectionBreak, UiText.Insert, Icon: "section-break", RefreshOnContentChange: true ),
        new( "insert-page-break", UiText.RibbonPageBreak, UiText.Insert, Icon: "page-break" ),
        new( "insert-anchor", UiText.RibbonAnchor, UiText.Insert, Icon: "anchor", RefreshOnContentChange: true ),
        new( "page-auto-increment", UiText.RibbonAutoIncrementPrintedPage, UiText.Insert, Icon: "bookmark", RefreshOnContentChange: true ),
        new( "page-from-pdf", UiText.RibbonUsePdfPageForMarker, UiText.Insert, Icon: "bookmark", RefreshOnContentChange: true ),
        new( "paste", UiText.PasteWithOptions, UiText.Edit, Icon: "paste", RefreshOnContentChange: true ),
        new( "clear-formatting", UiText.ClearInlineFormatting, UiText.Edit, Icon: "clear-formatting" ),
        new( "font-size-increase", UiText.RibbonIncreaseFontSize, UiText.Font, Icon: "font-size-increase" ),
        new( "font-size-decrease", UiText.RibbonDecreaseFontSize, UiText.Font, Icon: "font-size-decrease" ),
        new( "small-caps", UiText.RibbonSmallCaps, UiText.Font, Icon: "change-case" ),
        new( "copy-formatting", UiText.CopyInlineFormatting, UiText.Edit, Icon: "copy" ),
        new( "apply-formatting", UiText.ApplyCopiedInlineFormatting, UiText.Edit, Icon: "typography" ),
        new( "typography", UiText.TypographyCorrections, UiText.Edit, Icon: "quote" ),
        new( "cleanup-ligatures", UiText.RibbonCleanUpLigaturesInScope, UiText.Review, Icon: "typography" ),
        new( "script-sub", UiText.RibbonSubscript, UiText.Font, Icon: "subscript" ),
        new( "script-super", UiText.RibbonSuperscript, UiText.Font, Icon: "superscript" ),
        new( "change-case", UiText.RibbonChangeCase, UiText.TypographyGroup, Icon: "change-case" ),
        new( "insert-symbol", UiText.RibbonSpecialCharacter, UiText.TypographyGroup, Icon: "symbol" ),
        new( "insert-dash", UiText.RibbonDash, UiText.TypographyGroup, Icon: "dash" ),
        new( "dash-variants", UiText.RibbonDashVariants, UiText.TypographyGroup, Icon: "dash" ),
        new( "quote-pairs", UiText.RibbonQuotePairs, UiText.TypographyGroup, Icon: "quote" ),
        new( "insert-nbsp", UiText.InsertNonbreakingSpace, UiText.Edit, Icon: "typography" ),
        new( "insert-soft-hyphen", UiText.InsertSoftHyphen, UiText.Edit, Icon: "typography" ),
        .. TableEditingCommands.Definitions,
        .. SourceCommands.Definitions.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Source, EditorShortcut( command.Shortcut ), Icon: command.Icon ) ),
        new( "element-language", UiText.SetSelectedXHTMLElementLanguage, UiText.Language, Icon: "typography" ),
        new( "detect-language", UiText.RibbonDetectLanguage, UiText.Review, Icon: "globe", RefreshOnContentChange: true ),
        new( "proof-no-language", UiText.RibbonExcludeSelectionFromProofing, UiText.Review, Icon: "languages" ),
        new( "proof-ocr", UiText.RibbonOcrChecks, UiText.Review, Icon: "eye" ),
        new( "proof-spelling", UiText.RibbonSpelling, UiText.Review, Icon: "spelling" ),
        new( "proof-grammar", UiText.RibbonGrammar, UiText.Review, Icon: "grammar" ),
        new( "proof-typography", UiText.RibbonTypographyChecks, UiText.Review, Icon: "change-case" ),
        .. FeatureEntries( ProofingSettingsCommands.Preferences, UiText.Review ),
        .. FullStudioModules.Modules.OfType<IStudioCommandModule>().SelectMany( module => module.Definitions ),
        .. FeatureEntries( ProofingSettingsCommands.Files, UiText.RibbonDictionaries ),
        .. FeatureEntries( ProofingSettingsCommands.Terms, UiText.Review ),
        new( "proof-check", UiText.RibbonCheck, UiText.Review, Tone: CommandTone.Success, Icon: "spelling" ),
        .. FeatureEntries( ProofingCommands.Panel, UiText.Review ),
        new( "ignore-once", UiText.RibbonIgnoreOnce, UiText.Review, Icon: "skip" ),
        new( "ignore-all", UiText.RibbonIgnoreAll, UiText.Review, Icon: "skip" ),
        new( "replace-proof-issue", UiText.RibbonReplaceProofingSuggestion, UiText.Review, Icon: "replace" ),
        new( "replace-all-proof", UiText.RibbonReplaceAllMatchingFindings, UiText.Review, Icon: "replace" ),
        new( "replace-listed-proof", UiText.RibbonAcceptListedSuggestions, UiText.Review, Icon: "replace" ),
        .. FeatureEntries( ProofingSettingsCommands.Exceptions, UiText.Review ),
        .. FeatureEntries( ProofingCommands.Steps, UiText.Review ),
        new( "document-language", UiText.SetCurrentHTMLDocumentLanguage, UiText.Language, Icon: "typography" ),
        new( "layout-edit", UiText.LoadSavedEditWorkspaceLayout, UiText.Workspace, Icon: "edit" ),
        new( "layout-compare", UiText.LoadSavedCompareWorkspaceLayout, UiText.Workspace, Icon: "compare" ),
        new( "layout-pdf", UiText.LoadSavedPDF3WayWorkspaceLayout, UiText.Workspace, Icon: "three-way" ),
        new( "layout-save", UiText.SaveCurrentWorkspaceLayoutInThisProject, UiText.Workspace, Icon: "save" ),
        new( "layout-reset", UiText.ResetCurrentWorkspaceLayoutToDefaults, UiText.Workspace, Icon: "reset-layout" ),
        .. DocumentTabCommands.Navigation.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.Documents, TabShortcut( command.Id ), Icon: command.Icon ) ),
        new( "tool-docking", UiText.DockFloatPinOrHideWorkspaceTools, UiText.Panels, Icon: "dock" ),
        new( "report", UiText.ExportValidationJSONReport, UiText.EPUB, Icon: "report" ),
        new( "show-blocking-error", UiText.GoToBlockingSaveOrExportError, UiText.Validation, Icon: "error" ),
        new( "pdf-night-colors", UiText.TogglePDFNightColorsDisplayOnly, UiText.PDF, Icon: "pdf-source" ),
        new( "licenses", UiText.LicensesAndThirdPartyNotices, UiText.Help, Icon: "help" ),
        new( "format-source", UiText.FormatXHTMLAttributesWithoutChangingText, UiText.EPUB, Icon: "format-source" ),
        new( "source-scope", UiText.RibbonSourceOperationScope, UiText.EPUB, Icon: "document" ),
        new( "clean-html", UiText.PreviewCleanHTMLTransformations, UiText.EPUB, Icon: "clean-html" ),
        new( "source-complete", UiText.CompleteXHTMLNamesClassesIDsLinksAndResources, UiText.EPUB, new( Key.Space, ShortcutKeys.Command, Scope: ShortcutScope.Source ), Icon: "code" ),
        new( "source-wrap", UiText.WrapSourceSelectionInAnInlineTag, UiText.EPUB, Icon: "code" ),
        new( "source-unwrap", UiText.UnwrapContainingSourceInlineElement, UiText.EPUB, Icon: "code" ),
        new( "source-rename", UiText.RenameContainingSourceTag, UiText.EPUB, Icon: "edit" ),
        new( "verify-pdf", UiText.ToggleManualVerificationOfSelectedChangeAgainstPDF, UiText.Compare, Icon: "reviewed" ),
        new( "pdf-reference-region", UiText.SetPDFReferenceRectangle, UiText.PDF, Icon: "page-anchor" ),
        new( "pdf-clear-region", UiText.ClearPDFReferenceRectangle, UiText.PDF ),
        new( "group-changes-file", UiText.ToggleChangesGroupingByFile, UiText.Compare, Icon: "filter" ),
        new( "source-diff", UiText.CompareXhtmlAndCssSources, UiText.Compare, Icon: "code" ),
        new( "change-types", UiText.ChangeTypes, UiText.Compare, Icon: "validation" ),
        new( "source-format-options", UiText.SourceFormattingOptions, UiText.Source, Icon: "settings" ),
        new( "source-word-wrap", UiText.SourceWordWrapCommand, UiText.Source, Icon: "align-left" ),
        new( "source-auto-complete", UiText.CompleteWhileTypingCommand, UiText.Source, Icon: "code" ),
        new( "source-view-preferences", UiText.CodeAndSplitPreferences2, UiText.View, Icon: "settings" ),
        new( "document-view-preferences", UiText.DocumentViewPreferences2, UiText.View, Icon: "settings" ),
        new( "reset-document-view", UiText.ResetDocumentPaperAndZoom, UiText.View ),
        .. FeatureEntries( BookmarkCommands.Definitions, UiText.View, true ),
        .. FeatureEntries( AnnotationCommands.Creation, UiText.RibbonAnnotations, true ),
        new( "ink-pen", UiText.InkPenCommandTitle, UiText.RibbonAnnotations, Icon: "edit" ),
        new( "ink-pencil", UiText.InkPencilCommandTitle, UiText.RibbonAnnotations, Icon: "edit" ),
        new( "ink-marker", UiText.InkMarkerCommandTitle, UiText.RibbonAnnotations, Icon: "text-color" ),
        new( "ink-eraser", UiText.InkEraserCommandTitle, UiText.RibbonAnnotations, Icon: "trash" ),
        .. FeatureEntries( AnnotationCommands.Selection, UiText.RibbonAnnotations, true ),
        new( "annotations-show", UiText.RibbonShowAnnotations, UiText.RibbonAnnotations, Icon: "eye" ),
        new( "annotation-margin-none", UiText.AnnotationMarginNone, UiText.RibbonAnnotations ),
        new( "annotation-margin-left", UiText.AnnotationMarginLeft, UiText.RibbonAnnotations ),
        new( "annotation-margin-right", UiText.AnnotationMarginRight, UiText.RibbonAnnotations ),
        new( "annotation-margin-both", UiText.AnnotationMarginBoth, UiText.RibbonAnnotations ),
        new( "annotation-margin-wider", UiText.AnnotationMarginWider, UiText.RibbonAnnotations ),
        new( "annotation-margin-narrower", UiText.AnnotationMarginNarrower, UiText.RibbonAnnotations ),
        new( "source-page-previous", UiText.PreviousSourcePage, UiText.View, Icon: "previous" ),
        new( "source-page-next", UiText.NextSourcePage, UiText.View, Icon: "next" ),
        new( "source-page-go", UiText.GoToSourcePage, UiText.View, Icon: "page-anchor" ),
        new( "contents-back", UiText.ContentsBack, UiText.View, Icon: "previous" ),
        new( "contents-forward", UiText.ContentsForward, UiText.View, Icon: "next" ),
        new( "reading-clean", UiText.RibbonCleanScreen, UiText.RibbonReading, Icon: "fit-width" ),
        new( "read-first", UiText.ReadFirst, UiText.RibbonReading, Icon: "first" ),
        new( "read-last", UiText.ReadLast, UiText.RibbonReading, Icon: "last" ),
        new( "read-previous-screen", UiText.ReadPreviousScreen, UiText.RibbonReading, Icon: "chevron-up" ),
        new( "read-next-screen", UiText.ReadNextScreen, UiText.RibbonReading, Icon: "chevron-down" ),
        new( "read-previous-chapter", UiText.ReadPreviousChapter, UiText.RibbonReading, Icon: "previous" ),
        new( "read-next-chapter", UiText.ReadNextChapter, UiText.RibbonReading, Icon: "next" ),
        new( "reading-justify", UiText.Justify, UiText.RibbonReading, Icon: "justify" ),
        new( "hide-inspector", UiText.HideInspector, UiText.Panels, Icon: "close" ),
        new( "balance-source-columns", UiText.BalanceSourceColumns, UiText.Workspace, Icon: "split" ),
        new( "focus-source-divider", UiText.ResizeSourceColumnsWithKeyboard, UiText.Workspace, Icon: "split" ),
        new( "split-scroll-link", UiText.ToggleCodeAndDesignLinkedScrolling, UiText.Synchronization, Icon: "link" ),
        new( "sync-locked", UiText.LockedSynchronizationFollowNavigation, UiText.Synchronization, Icon: "lock" ),
        new( "sync-manual", UiText.ManualSynchronizationKeepIndependentPositions, UiText.Synchronization, Icon: "unlink" ),
        new( "sync-now", UiText.SyncNowFromTheActiveSource, UiText.Synchronization, new( Key.J, ShortcutKeys.Command | ShortcutKeys.Shift ), Icon: "sync" ),
        new( "sync-books", UiText.SyncGroupOriginalRevision, UiText.Synchronization, Icon: "sync" ),
        new( "sync-pdf-original", UiText.SyncGroupPDFOriginal, UiText.Synchronization, Icon: "sync" ),
        new( "sync-pdf-revision", UiText.SyncGroupPDFRevision, UiText.Synchronization, Icon: "sync" ),
        new( "sync-all", UiText.SyncGroupPDFOriginalRevision, UiText.Synchronization, Icon: "sync" ),
        new( "open-original", UiText.OpenOriginalBook, UiText.Compare, Icon: "open" ),
        new( "open-revision", UiText.OpenEpub, UiText.File, new( Key.O, ShortcutKeys.Command ), Tone: CommandTone.Accent, Icon: "open" ),
        new( "open-pdf", UiText.OpenOriginalPDF, UiText.Compare, Tone: CommandTone.Danger, Icon: "pdf-source" ),
        new( "application-menu", UiText.ApplicationMenu, UiText.File, new( Key.F, ShortcutKeys.Alt ), Icon: "folder" ),
        new( "new-project", UiText.NewProject, UiText.File, Icon: "plus" ),
        new( "close-project", UiText.CloseProject, UiText.File, Icon: "close" ),
        new( "save-project-as", UiText.SaveProjectAs, UiText.File, Icon: "save" ),
        new( "revert-project", UiText.RevertProject, UiText.File, Icon: "restore" ),
        new( "project-properties", UiText.ProjectProperties, UiText.File, Icon: "metadata" ),
        new( "open-project", UiText.OpenProject, UiText.File, Icon: "folder" ),
        new( "save", UiText.SaveProject, UiText.File, new( Key.S, ShortcutKeys.Command ), Icon: "save" ),
        new( "export", UiText.ExportEPUB, UiText.File, Icon: "export-epub" ),
        new( "publication-readiness", UiText.PublicationReadinessCommandTitle, UiText.File, Icon: "validation" ),
        .. AutomationCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.WorkspaceAutomationTitle, Icon: command.Icon ) ),
        new( "mode-edit", UiText.EditMode, UiText.Workspace, Icon: "edit" ),
        new( "maximize-editor", UiText.MaximizeEditor, UiText.Workspace, Icon: "fit-width" ),
        new( "split-document-right", UiText.SplitRight, UiText.Workspace, Icon: "split" ),
        new( "split-document-down", UiText.SplitDown, UiText.Workspace, Icon: "split" ),
        new( "close-document-split", UiText.CloseSecondView, UiText.Workspace, Icon: "close" ),
        new( "float-document", UiText.FloatDocument, UiText.Workspace, Icon: "document" ),
        new( "redock-document", UiText.RedockDocument, UiText.Workspace, Icon: "dock" ),
        new( "mode-compare", UiText.CompareMode, UiText.Workspace, Icon: "compare" ),
        .. StudioWorkspaces.Definitions,
        new( "two-way", UiText.TwoWayComparison, UiText.Compare, Icon: "compare" ),
        new( "swap-text-panes", UiText.SwapTextPanes, UiText.Compare, Icon: "sync", RefreshOnContentChange: true ),
        .. ReferenceSourceCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.Compare, Icon: "layers" ) ),
        new( "three-way", UiText.ThreeWayPDFComparison, UiText.Compare, Icon: "three-way" ),
        new( "uniform-typography", UiText.UniformTypography, UiText.Compare, Icon: "compare" ),
        new( "uniform-typography-settings", UiText.UniformTypographySettings, UiText.Compare, Icon: "settings" ),
        new( "view-code", UiText.CodeViewHTMLXMLCSS, UiText.View, Icon: "code" ),
        new( "view-split", UiText.SplitViewCodeAndDesign, UiText.View, Icon: "split" ),
        new( "view-design", UiText.DesignView, UiText.View, Icon: "design" ),
        new( "pages", UiText.Pages, UiText.View, Icon: "pages" ),
        new( "continuous", UiText.ContinuousLayout, UiText.View, Icon: "continuous" ),
        new( "page-breaks-zigzag", UiText.PageBreaksZigzag, UiText.View, Icon: "pages" ),
        new( "page-breaks-line", UiText.PageBreaksLine, UiText.View, Icon: "pages" ),
        new( "page-breaks-hidden", UiText.PageBreaksHidden, UiText.View, Icon: "continuous" ),
        new( "current-html", UiText.CurrentHTMLFile, UiText.View, Icon: "document" ),
        new( "entire-epub", UiText.EntireEPUBView, UiText.View, Icon: "book" ),
        new( "ruler", UiText.ToggleDocumentRuler, UiText.View, Icon: "ruler" ),
        new( "formatting-marks", UiText.FormattingMarks, UiText.View, Icon: "paragraph" ),
        new( "whitespace", UiText.Whitespace, UiText.View, Icon: "typography" ),
        new( "ignore-whitespace", UiText.ToggleIgnoringWhitespaceInComparison, UiText.Compare ),
        new( "ignore-soft-hyphens", UiText.ToggleIgnoringSoftHyphensInComparison, UiText.Compare ),
        new( "include-hidden", UiText.ToggleIncludingHiddenTextInComparison, UiText.Compare ),
        new( "compare-main", UiText.CompareMainText, UiText.Compare, Icon: "paragraph" ),
        new( "compare-notes", UiText.CompareFootnotesAndEndnotes, UiText.Compare, Icon: "footnote" ),
        new( "compare-all", UiText.CompareMainTextAndFootnotes, UiText.Compare, Icon: "book" ),
        new( "previous", UiText.PreviousChange, UiText.Compare, new( Key.Up, ShortcutKeys.Alt ), Tone: CommandTone.Accent, Icon: "previous" ),
        new( "next", UiText.NextChange, UiText.Compare, new( Key.Down, ShortcutKeys.Alt ), Tone: CommandTone.Accent, Icon: "next" ),
        new( "reviewed", UiText.ToggleReviewedStatus, UiText.Compare, Tone: CommandTone.Accent, Icon: "reviewed" ),
        new( "skip-change", UiText.RibbonSkipChange, UiText.Compare, Icon: "next" ),
        new( "remove-pdf-source", UiText.RibbonRemoveScannedPdf, UiText.Compare, Icon: "trash" ),
        new( "remove-original-source", UiText.RibbonRemoveOriginalOcrSource, UiText.Compare, Icon: "trash" ),
        new( "remove-revision-source", UiText.RibbonRemoveCurrentEpubSource, UiText.Compare, Icon: "trash" ),
        new( "diff-granularity", UiText.RibbonTextGranularity, UiText.Compare ),
        new( "batch-selected", UiText.RibbonReviewSelectedChanges, UiText.Compare ),
        new( "review-report", UiText.RibbonComparisonReviewReport, UiText.Compare, Icon: "export-epub" ),
        new( "footnote-remove", UiText.RibbonRemoveFootnote, UiText.Footnote, Icon: "trash", RefreshOnContentChange: true ),
        new( "footnote-renumber", UiText.RibbonRenumberFootnotes, UiText.Footnote, Icon: "ordered-list" ),
        new( "page-list", UiText.RibbonPageList, UiText.EPUB, Icon: "bookmark", RefreshOnContentChange: true ),
        new( "book-cover", UiText.RibbonBookCover, UiText.EPUB, Icon: "image" ),
        new( "edit-manifest", UiText.RibbonManifest, UiText.EPUB, Icon: "list" ),
        new( "rename-book-design", UiText.RibbonRenameBookDesign, UiText.Design, Icon: "edit" ),
        new( "export-book-design", UiText.RibbonExportBookDesign, UiText.Design, Icon: "upload" ),
        new( "import-book-design", UiText.RibbonImportBookDesign, UiText.Design, Icon: "download" ),
        new( "table-from-clipboard", UiText.RibbonTableFromClipboard, UiText.Insert, Icon: "table", RefreshOnContentChange: true ),
        new( "insert-endnote", UiText.RibbonEndnote, UiText.Insert, Icon: "footnote", RefreshOnContentChange: true ),
        new( "next-note", UiText.RibbonNextNote, UiText.RibbonReferences, Icon: "next", RefreshOnContentChange: true ),
        new( "previous-note", UiText.RibbonPreviousNote, UiText.RibbonReferences, Icon: "previous", RefreshOnContentChange: true ),
        new( "insert-cross-reference", UiText.RibbonCrossReference, UiText.Insert, Icon: "link" ),
        new( "insert-index-entry", UiText.RibbonIndexEntry, UiText.Insert, Icon: "bookmark", RefreshOnContentChange: true ),
        new( "book-colors", UiText.RibbonApplyBookColors, UiText.Design, Icon: "text-color" ),
        new( "use-design-colors", UiText.RibbonUseDesignColors, UiText.Design, Icon: "restore" ),
        new( "custom-book-colors", UiText.RibbonCustomizeBookColors, UiText.Design, Icon: "edit" ),
        new( "restore-book-design", UiText.RibbonRestoreOriginalBookDesign, UiText.Design, Icon: "restore" ),
        new( "mark-unresolved", UiText.RibbonMarkUnresolved, UiText.Compare, Icon: "undo" ),
        new( "accept", UiText.AcceptSelectedRevision, UiText.Compare, Tone: CommandTone.Success, Icon: "accept" ),
        new( "accept-file", UiText.AcceptVisibleInFile, UiText.Compare, Tone: CommandTone.Success, Icon: "accept" ),
        new( "accept-visible", UiText.AcceptVisibleQueue, UiText.Compare, Tone: CommandTone.Success, Icon: "accept" ),
        new( "restore", UiText.RestoreOriginalTextForSelectedChange, UiText.Compare, Icon: "restore" ),
        new( "apply-next", UiText.ApplyCorrectionAndNext, UiText.Compare, Icon: "apply-next" ),
        new( "undo", UiText.UndoActiveDraftOrCommittedTransaction, UiText.Edit, new( Key.Z, ShortcutKeys.Command ), Icon: "undo" ),
        new( "redo", UiText.RedoActiveDraftOrCommittedTransaction, UiText.Edit, new( Key.Z, ShortcutKeys.Command | ShortcutKeys.Shift ), Icon: "redo" ),
        new( "history", UiText.History, UiText.Edit, Icon: "history" ),
        new( "drafts", UiText.PendingDrafts, UiText.Source, Icon: "document" ),
        new( "apply-drafts", UiText.ApplyAllSourceDrafts, UiText.EPUB, new( Key.Enter, ShortcutKeys.Command ), Icon: "merge" ),
        new( "discard-draft", UiText.DiscardActiveDraft, UiText.EPUB, Icon: "restore", RefreshOnContentChange: true ),
        new( "validation", UiText.ValidateCommittedRevision, UiText.EPUB, Tone: CommandTone.Success, Icon: "validation" ),
        new( "validation-profile", UiText.EditValidationProfile, UiText.EPUB, Icon: "settings" ),
        .. ProblemNavigationCommands.Definitions.Select( command => new CommandDefinition( command.Id,
            UiText.Lookup( command.TitleKey ), UiText.EPUB, ProblemShortcut( command.Id ), Icon: command.Icon ) ),
        .. ProblemFilterCommands.Severities.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.Validation, Icon: command.Icon ) ),
        .. ValidationCategoryMenu.Definitions(),
        .. ValidationRunCommands.Definitions.Select( command => new CommandDefinition( command.Id, UiText.Lookup( command.TitleKey ), UiText.Validation, Icon: command.Icon ) ),
        new( "replace-resource", UiText.ReplaceTheSelectedImageOrFont, UiText.EPUB, Icon: "replace" ),
        new( "metadata", UiText.EditBookMetadata, UiText.EPUB, Icon: "metadata" ),
        new( "toc", UiText.EditTableOfContents, UiText.EPUB, Icon: "outline", RefreshOnContentChange: true ),
        new( "structure-overview", UiText.StructureOverviewCommandTitle, UiText.EPUB, Icon: "layers" ),
        new( "generate-toc", UiText.RibbonGenerateToc, UiText.EPUB, Icon: "refresh", RefreshOnContentChange: true ),
        new( "element-attributes", UiText.EditAttributesOfTheSelectedElement, UiText.EPUB, Icon: "code" ),
        new( "file-add-document", UiText.AddADocumentAfterTheSelection, UiText.EPUB, Icon: "plus" ),
        new( "file-rename", UiText.RenameTheSelectedFile, UiText.EPUB, Icon: "edit" ),
        new( "file-references", UiText.FindReferencesToTheSelectedFile, UiText.EPUB, Icon: "search" ),
        new( "file-remove", UiText.RemoveTheSelectedFile, UiText.EPUB, Icon: "reject" ),
        new( "file-move-up", UiText.MoveTheSelectedDocumentEarlier, UiText.EPUB, Icon: "previous" ),
        new( "file-move-down", UiText.MoveTheSelectedDocumentLater, UiText.EPUB, Icon: "next" ),
        new( "modify-style", UiText.ModifyNamedStyle, UiText.Styles, Icon: "stylesheet-rule" ),
        new( "update-style-from-selection", UiText.UpdateStyleFromSelection, UiText.Styles, Icon: "stylesheet" ),
        new( "paragraph-properties", UiText.DirectParagraphFormatting, UiText.Paragraph, Icon: "settings" ),
        new( "new-style", UiText.CreateNamedStyle, UiText.Styles, Icon: "plus" ),
        new( "duplicate-style", UiText.DuplicateStyle, UiText.Styles, Icon: "copy" ),
        new( "delete-style", UiText.DeleteStyle, UiText.Styles, Icon: "close" ),
        new( "book-themes", UiText.BookThemes, UiText.Styles, Icon: "stylesheet" ),
        new( "optimize-styles", UiText.OptimizeStyles, UiText.Styles, Icon: "stylesheet" ),
        new( "stylesheet", UiText.OpenStylesheetSource, UiText.EPUB, Icon: "stylesheet", RefreshOnContentChange: true ),
        .. PanelFocusCommands.Navigation,
        new( "book-contents", UiText.ShowBookContents, UiText.Panels, Icon: "tree" ),
        new( "show-notes", UiText.RibbonShowNotes, UiText.RibbonReferences, Icon: "list" ),
        .. FeatureEntries( DocumentTabCommands.Pinning, UiText.Workspace ),
        new( "layout-save-as", UiText.SaveCurrentLayoutCommand, UiText.Workspace, Icon: "save" ),
        new( "layout-manage", UiText.ManageLayoutsCommand, UiText.Workspace, Icon: "settings" ),
        new( "workspace-customize", UiText.CustomizeRibbonCommand, UiText.Workspace, Icon: "panels" ),
        new( "workspace-import", UiText.ImportWorkspaceCommand, UiText.Workspace, Icon: "open" ),
        new( "workspace-export", UiText.ExportWorkspaceCommand, UiText.Workspace, Icon: "save" ),
        new( "refresh-outline", UiText.RefreshBookOutline, UiText.Panels, new( Key.F5, Scope: ShortcutScope.Explorer ), Icon: "structure" ),
        .. PanelFocusCommands.Tools,
        new( "auto-panels", UiText.AutomaticPanelLayout, UiText.Panels, Icon: "panels" ),
        new( "theme-light", UiText.LightTheme, UiText.Appearance, Icon: "light" ),
        new( "theme-dark", UiText.DarkTheme, UiText.Appearance, Icon: "dark" ),
        new( "theme-graphite", UiText.Graphite, UiText.Appearance, Icon: "dark" ),
        new( "theme-warm-light", UiText.WarmLight, UiText.Appearance, Icon: "light" ),
        new( "theme-system", UiText.SystemTheme, UiText.Appearance, Icon: "system-theme" ),
        new( "paper-theme", UiText.ToggleDarkDocumentPaper, UiText.Appearance ),
        new( "interface-language-system", UiText.SystemInterfaceLanguage, UiText.InterfaceLanguageTitle ),
        new( "interface-language-english", UiText.EnglishInterfaceLanguage, UiText.InterfaceLanguageTitle ),
        new( "interface-language-serbian", UiText.SerbianInterfaceLanguage, UiText.InterfaceLanguageTitle ),
        new( "interface-language-serbian-cyrillic", UiText.SerbianCyrillicInterfaceLanguage, UiText.InterfaceLanguageTitle ),
        new( "collapse-ribbon", UiText.CollapseOrExpandRibbon, UiText.View, new( Key.F1, ShortcutKeys.Command ), Icon: "chevron-down" ),
        new( "pdf-previous", UiText.PreviousPDFPage, UiText.PDF, Icon: "previous" ),
        new( "pdf-next", UiText.NextPDFPage, UiText.PDF, Icon: "next" ),
        new( "pdf-fit", UiText.FitPDFWidth, UiText.PDF, Icon: "fit-width" ),
        new( "pdf-fit-page", UiText.FitPDFPage, UiText.PDF, Icon: "pages" ),
        new( "pdf-continuous", UiText.ContinuousPdfView, UiText.PDF, Icon: "continuous" ),
        new( "sync-smooth", UiText.SmoothSynchronizedScrolling, UiText.Sync, Icon: "sync" ),
        new( "pdf-zoom-in", UiText.ZoomInPDF, UiText.PDF, Icon: "zoom-in" ),
        new( "pdf-zoom-out", UiText.ZoomOutPDF, UiText.PDF, Icon: "zoom-out" ),
        new( "pdf-retry", UiText.RenderThisPDFPageAgain, UiText.PDF, Icon: "redo" ),
        new( "set-anchor", UiText.CalibratePDFPageAnchor, UiText.PDF, Icon: "page-anchor" ),
        new( "remove-anchor", UiText.RemovePDFPageAnchor, UiText.PDF ),
        new( "reset-anchors", UiText.ResetPDFPageAnchors, UiText.PDF )
    ];

    /// <summary>The emphasis of every control placed for a command; commands outside the catalog are neutral.</summary>
    internal static CommandTone ToneOf( string id ) => Definitions.FirstOrDefault( definition => definition.Id == id )?.Tone ?? CommandTone.Neutral;

    /// <summary>
    /// Ribbon, header and inspector controls placed for features that are not implemented yet. Startup verification
    /// rejects any other placement without a handler and requires removing an ID here once its feature registers one.
    /// </summary>
    internal static readonly ImmutableHashSet<string> PendingPlacements = [];
}
