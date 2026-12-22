namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// A command of the print ribbons: what it does with the print profile (<see cref="PrintRibbonBinding"/>), its full title
/// and icon. A labelled ribbon control shows the short label where the group already says what it belongs to; the title
/// stays its name.
/// </summary>
public sealed record PrintRibbonCommand( PrintRibbonBinding Binding, string Title, string Icon, string? ShortLabel = null )
{
    public string Id => Binding.Id;

    public int Issue => Binding.Issue;

    public string Label => ShortLabel ?? Title;

    public bool Checkable => Binding.Checkable;

    /// <summary>Why the command cannot run whatever the project holds: the part it waits for and the issue that builds it.</summary>
    public string? Waiting => Binding.Prerequisite switch
    {
        PrintRibbonPrerequisite.Printer => ControlsText.Format( PrintSetupText.PrintCommandNeedsPrinter, Title, Issue ),
        PrintRibbonPrerequisite.Preparation => ControlsText.Format( PrintSetupText.PrintCommandNeedsPreparation, Title, Issue ),
        _ => null
    };
}

/// <summary>
/// The interface of the commands the Core print ribbons place (<see cref="PrintRibbons.Commands"/>): each command's title,
/// icon and short label, in the order of that list.
/// </summary>
public static class PrintRibbonCommands
{
    private sealed record Presentation( string Id, string Title, string Icon, string? ShortLabel = null );

    public static PrintRibbonCommand[] Create()
    {
        var shown = Presentations().ToDictionary( presentation => presentation.Id, StringComparer.Ordinal );
        return [ .. PrintRibbons.Commands.Select( binding => Present( binding, shown[ binding.Id ] ) ) ];
    }

    /// <summary>The title of the command that edits a setting, for what that command opens.</summary>
    public static string TitleOf( PrintSettingDefinition setting ) => Create().First( command => command.Binding.Key == setting.Key ).Title;

    private static PrintRibbonCommand Present( PrintRibbonBinding binding, Presentation presentation ) =>
        new( binding, presentation.Title, presentation.Icon, presentation.ShortLabel );

    private static Presentation[] Presentations() =>
    [
        new( "print-profile", PrintSetupText.PrintCommandProfile, "print-profile" ),
        new( "print-profile-save", PrintSetupText.PrintCommandProfileSave, "save" ),
        new( "print-profile-new", PrintSetupText.PrintCommandProfileNew, "plus" ),
        new( "print-profile-duplicate", PrintSetupText.PrintCommandProfileDuplicate, "copy" ),
        new( "print-profile-export", PrintSetupText.PrintCommandProfileExport, "upload" ),
        new( "print-paper", PrintSetupText.PrintCommandPaper, "print-paper", PrintSetupText.PrintLabelPaper ),
        new( "print-margins", PrintSetupText.PrintCommandMargins, "print-margins" ),
        new( "print-orientation", PrintSetupText.PrintCommandOrientation, "print-orientation" ),
        new( "print-page-setup", PrintSetupText.PrintCommandPageSetup, "settings" ),
        new( "print-sections", PrintSetupText.PrintCommandSections, "section-break", PrintSetupText.PrintLabelSections ),
        new( "print-binding-edge", PrintSetupText.PrintCommandBindingEdge, "book", PrintSetupText.PrintLabelBindingEdge ),
        new( "print-gutter", PrintSetupText.PrintCommandGutter, "print-gutter" ),
        new( "print-columns", PrintSetupText.PrintCommandColumns, "print-columns" ),
        new( "print-column-gap", PrintSetupText.PrintCommandColumnGap, "ruler" ),
        new( "print-view-single", PrintSetupText.PrintCommandViewSingle, "print-single" ),
        new( "print-view-facing", PrintSetupText.PrintCommandViewFacing, "print-spread" ),
        new( "print-view-multiple", PrintSetupText.PrintCommandViewMultiple, "print-grid" ),
        new( "print-fit-page", PrintSetupText.PrintCommandFitPage, "fit-page" ),
        new( "print-previous-page", PrintSetupText.PrintCommandPreviousPage, "previous" ),
        new( "print-next-page", PrintSetupText.PrintCommandNextPage, "next" ),
        new( "print-actual-size", PrintSetupText.PrintCommandActualSize, "zoom-in" ),
        new( "print-margin-guides", PrintSetupText.PrintCommandMarginGuides, "ruler" ),
        new( "print-page-offsets", PrintSetupText.PrintCommandPageOffsets, "print-gutter", PrintSetupText.PrintLabelPageOffsets ),
        new( "print-inspector", PrintSetupText.PrintCommandInspector, "inspector", PrintSetupText.PrintLabelInspector ),
        new( "print-font-family", PrintSetupText.PrintCommandFontFamily, "typography", PrintSetupText.PrintLabelFontFamily ),
        new( "print-font-size", PrintSetupText.PrintCommandFontSize, "font-size-increase", PrintSetupText.PrintLabelFontSize ),
        new( "print-font-grow", PrintSetupText.PrintCommandFontGrow, "font-size-increase" ),
        new( "print-font-shrink", PrintSetupText.PrintCommandFontShrink, "font-size-decrease" ),
        new( "print-font-options", PrintSetupText.PrintCommandFontOptions, "settings", PrintSetupText.PrintLabelFontOptions ),
        new( "print-align-left", PrintSetupText.PrintCommandAlignLeft, "align-left" ),
        new( "print-align-center", PrintSetupText.PrintCommandAlignCenter, "align-center" ),
        new( "print-align-right", PrintSetupText.PrintCommandAlignRight, "align-right" ),
        new( "print-align-justify", PrintSetupText.PrintCommandAlignJustify, "justify" ),
        new( "print-first-line-indent", PrintSetupText.PrintCommandFirstLineIndent, "indent", PrintSetupText.PrintLabelFirstLineIndent ),
        new( "print-paragraph-settings", PrintSetupText.PrintCommandParagraphSettings, "paragraph" ),
        new( "print-line-height", PrintSetupText.PrintCommandLineHeight, "line-spacing", PrintSetupText.PrintLabelLineHeight ),
        new( "print-space-before", PrintSetupText.PrintCommandSpaceBefore, "print-space-before" ),
        new( "print-space-after", PrintSetupText.PrintCommandSpaceAfter, "print-space-after" ),
        new( "print-hyphenation", PrintSetupText.PrintCommandHyphenation, "hyphen", PrintSetupText.PrintLabelHyphenation ),
        new( "print-keep-with-next", PrintSetupText.PrintCommandKeepWithNext, "lock", PrintSetupText.PrintLabelKeepWithNext ),
        new( "print-keep-together", PrintSetupText.PrintCommandKeepTogether, "layers" ),
        new( "print-break-long-words", PrintSetupText.PrintCommandBreakLongWords, "dash" ),
        new( "print-widows-orphans", PrintSetupText.PrintCommandWidowsOrphans, "paragraph" ),
        new( "print-css", PrintSetupText.PrintCommandCss, "stylesheet" ),
        new( "print-source-styles", PrintSetupText.PrintCommandSourceStyles, "design", PrintSetupText.PrintLabelSourceStyles ),
        new( "print-filter-styles", PrintSetupText.PrintCommandFilterStyles, "filter" ),
        new( "print-compare", PrintSetupText.PrintCommandCompare, "compare" ),
        new( "print-punctuation", PrintSetupText.PrintCommandPunctuation, "quote", PrintSetupText.PrintLabelPunctuation ),
        new( "print-transliterate", PrintSetupText.PrintCommandTransliterate, "languages", PrintSetupText.PrintLabelTransliterate ),
        new( "print-input-encoding", PrintSetupText.PrintCommandInputEncoding, "globe" ),
        new( "print-normalize-text", PrintSetupText.PrintCommandNormalizeText, "unicode" ),
        new( "print-heuristics", PrintSetupText.PrintCommandHeuristics, "spelling", PrintSetupText.PrintLabelHeuristics ),
        new( "print-heuristics-enable", PrintSetupText.PrintCommandHeuristicsEnable, "accept", PrintSetupText.PrintLabelHeuristicsEnable ),
        new( "print-unwrap-lines", PrintSetupText.PrintCommandUnwrapLines, "continuous", PrintSetupText.PrintLabelUnwrapLines ),
        new( "print-dehyphenate", PrintSetupText.PrintCommandDehyphenate, "hyphen", PrintSetupText.PrintLabelDehyphenate ),
        new( "print-detect-headings", PrintSetupText.PrintCommandDetectHeadings, "heading", PrintSetupText.PrintLabelDetectHeadings ),
        new( "print-detect-chapters", PrintSetupText.PrintCommandDetectChapters, "tree", PrintSetupText.PrintLabelDetectChapters ),
        new( "print-page-break-rules", PrintSetupText.PrintCommandPageBreakRules, "page-break", PrintSetupText.PrintLabelPageBreakRules ),
        new( "print-first-image", PrintSetupText.PrintCommandFirstImage, "image" ),
        new( "print-fake-margins", PrintSetupText.PrintCommandFakeMargins, "outdent" ),
        new( "print-text-rules", ControlsText.PrintCommandTextRules, "search", PrintSetupText.PrintLabelTextRules ),
        new( "print-css-rules", ControlsText.PrintCommandCssRules, "stylesheet-rule", PrintSetupText.PrintLabelCssRules ),
        new( "print-html-rules", ControlsText.PrintCommandHtmlRules, "code", PrintSetupText.PrintLabelHtmlRules ),
        new( "print-move-elements", ControlsText.MoveElements, "indent", PrintSetupText.MoveElementsLabel ),
        new( "print-add-rule", PrintSetupText.PrintCommandAddRule, "plus", PrintSetupText.PrintLabelAddRule ),
        new( "print-all-rules", PrintSetupText.PrintCommandAllRules, "list" ),
        new( "print-compare-changes", PrintSetupText.PrintCommandCompareChanges, "compare", PrintSetupText.PrintLabelCompareChanges ),
        new( "print-inspect-changes", PrintSetupText.PrintCommandInspectChanges, "report" ),
        new( "print-reset-preparation", PrintSetupText.PrintCommandResetPreparation, "undo" ),
        new( "print-diagnostics", PrintSetupText.PrintCommandDiagnostics, "statistics" ),
        new( "print-cover", PrintSetupText.PrintCommandCover, "image", PrintSetupText.PrintLabelCover ),
        new( "print-cover-mode", PrintSetupText.PrintCommandCoverMode, "layers" ),
        new( "print-metadata-overrides", PrintSetupText.PrintCommandMetadataOverrides, "metadata", PrintSetupText.PrintLabelMetadataOverrides ),
        new( "print-metadata-page", PrintSetupText.PrintCommandMetadataPage, "document" ),
        new( "print-contents", PrintSetupText.PrintCommandContents, "outline", PrintSetupText.PrintLabelContents ),
        new( "print-toc-placement", PrintSetupText.PrintCommandTocPlacement, "list", PrintSetupText.PrintLabelTocPlacement ),
        new( "print-toc-detection", PrintSetupText.PrintCommandTocDetection, "tree", PrintSetupText.PrintLabelTocDetection ),
        new( "print-index", PrintSetupText.PrintCommandIndex, "ordered-list" ),
        new( "print-header", PrintSetupText.PrintCommandHeader, "print-header", PrintSetupText.PrintLabelHeader ),
        new( "print-footer", PrintSetupText.PrintCommandFooter, "print-footer", PrintSetupText.PrintLabelFooter ),
        new( "print-running-templates", PrintSetupText.PrintCommandRunningTemplates, "edit", PrintSetupText.PrintLabelRunningTemplates ),
        new( "print-page-numbering", PrintSetupText.PrintCommandPageNumbering, "page-number" ),
        new( "print-footnotes", PrintSetupText.PrintCommandFootnotes, "footnote" ),
        new( "print-document", PrintSetupText.PrintCommandDocument, "print" ),
        new( "print-export-pdf", PrintSetupText.PrintCommandExportPdf, "pdf-export" ),
        new( "print-pdf-format", PrintSetupText.PrintCommandPdfFormat, "pdf-source" ),
        new( "print-pdf-options", PrintSetupText.PrintCommandPdfOptions, "settings" ),
        new( "print-sheet-size", PrintSetupText.PrintCommandSheetSize, "print-sheet" ),
        new( "print-imposition", PrintSetupText.PrintCommandImposition, "print-grid" ),
        new( "print-duplex", PrintSetupText.PrintCommandDuplex, "sync" ),
        new( "print-sheet-orientation", PrintSetupText.PrintCommandSheetOrientation, "print-orientation", PrintSetupText.PrintLabelSheetOrientation ),
        new( "print-sheet-settings", PrintSetupText.PrintCommandSheetSettings, "settings" ),
        new( "print-page-range", PrintSetupText.PrintCommandPageRange, "pages" ),
        new( "print-copies", PrintSetupText.PrintCommandCopies, "copy" ),
        new( "print-crop-marks", PrintSetupText.PrintCommandCropMarks, "crop-marks" ),
        new( "print-bleed", PrintSetupText.PrintCommandBleed, "print-margins" ),
        new( "print-printer-offsets", PrintSetupText.PrintCommandPrinterOffsets, "ruler" ),
        new( "print-view-logical", PrintSetupText.PrintCommandViewLogical, "print-spread" ),
        new( "print-view-sheet", PrintSetupText.PrintCommandViewSheet, "print-sheet" ),
        new( "print-preflight", PrintSetupText.PrintCommandPreflight, "print-preflight" ),
        new( "print-conversion-report", PrintSetupText.PrintCommandConversionReport, "download" ),
        new( "print-mark-links", PrintSetupText.PrintCommandMarkLinks, "link" ),
        new( "print-advanced-pdf", PrintSetupText.PrintCommandAdvancedPdf, "settings" )
    ];
}
