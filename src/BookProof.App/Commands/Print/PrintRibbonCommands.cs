using Vipl.BookProof.Automation.Localization;

namespace Vipl.BookProof.App.Commands;

/// <summary>
/// A command of the print ribbons: what it does with the print profile (<see cref="PrintRibbonBinding"/>), its full title
/// and icon. A labelled ribbon control shows the short label where the group already says what it belongs to; the title
/// stays its name.
/// </summary>
internal sealed record PrintRibbonCommand( PrintRibbonBinding Binding, string Title, string Icon, string? ShortLabel = null )
{
    public string Id => Binding.Id;

    public int Issue => Binding.Issue;

    public string Label => ShortLabel ?? Title;

    public bool Checkable => Binding.Checkable;

    /// <summary>Why the command cannot run whatever the project holds: the part it waits for and the issue that builds it.</summary>
    public string? Waiting => Binding.Prerequisite switch
    {
        PrintRibbonPrerequisite.Printer => UiText.Format( UiText.PrintCommandNeedsPrinter, Title, Issue ),
        PrintRibbonPrerequisite.Preparation => UiText.Format( UiText.PrintCommandNeedsPreparation, Title, Issue ),
        _ => null
    };
}

/// <summary>
/// The interface of the commands the Core print ribbons place (<see cref="PrintRibbons.Commands"/>): each command's title,
/// icon and short label, in the order of that list.
/// </summary>
internal static class PrintRibbonCommands
{
    private sealed record Presentation( string Id, string Title, string Icon, string? ShortLabel = null );

    internal static PrintRibbonCommand[] Create()
    {
        var shown = Presentations().ToDictionary( presentation => presentation.Id, StringComparer.Ordinal );
        return [ .. PrintRibbons.Commands.Select( binding => Present( binding, shown[ binding.Id ] ) ) ];
    }

    private static PrintRibbonCommand Present( PrintRibbonBinding binding, Presentation presentation ) =>
        new( binding, presentation.Title, presentation.Icon, presentation.ShortLabel );

    private static Presentation[] Presentations() =>
    [
        new( "print-profile", UiText.PrintCommandProfile, "print-profile" ),
        new( "print-profile-save", UiText.PrintCommandProfileSave, "save" ),
        new( "print-profile-new", UiText.PrintCommandProfileNew, "plus" ),
        new( "print-profile-duplicate", UiText.PrintCommandProfileDuplicate, "copy" ),
        new( "print-profile-export", UiText.PrintCommandProfileExport, "upload" ),
        new( "print-paper", UiText.PrintCommandPaper, "print-paper", UiText.PrintLabelPaper ),
        new( "print-margins", UiText.PrintCommandMargins, "print-margins" ),
        new( "print-orientation", UiText.PrintCommandOrientation, "print-orientation" ),
        new( "print-page-setup", UiText.PrintCommandPageSetup, "settings" ),
        new( "print-sections", UiText.PrintCommandSections, "section-break", UiText.PrintLabelSections ),
        new( "print-binding-edge", UiText.PrintCommandBindingEdge, "book", UiText.PrintLabelBindingEdge ),
        new( "print-gutter", UiText.PrintCommandGutter, "print-gutter" ),
        new( "print-columns", UiText.PrintCommandColumns, "print-columns" ),
        new( "print-column-gap", UiText.PrintCommandColumnGap, "ruler" ),
        new( "print-view-single", UiText.PrintCommandViewSingle, "print-single" ),
        new( "print-view-facing", UiText.PrintCommandViewFacing, "print-spread" ),
        new( "print-view-multiple", UiText.PrintCommandViewMultiple, "print-grid" ),
        new( "print-fit-page", UiText.PrintCommandFitPage, "fit-page" ),
        new( "print-previous-page", UiText.PrintCommandPreviousPage, "previous" ),
        new( "print-next-page", UiText.PrintCommandNextPage, "next" ),
        new( "print-actual-size", UiText.PrintCommandActualSize, "zoom-in" ),
        new( "print-margin-guides", UiText.PrintCommandMarginGuides, "ruler" ),
        new( "print-page-offsets", UiText.PrintCommandPageOffsets, "print-gutter", UiText.PrintLabelPageOffsets ),
        new( "print-inspector", UiText.PrintCommandInspector, "inspector", UiText.PrintLabelInspector ),
        new( "print-font-family", UiText.PrintCommandFontFamily, "typography", UiText.PrintLabelFontFamily ),
        new( "print-font-size", UiText.PrintCommandFontSize, "font-size-increase", UiText.PrintLabelFontSize ),
        new( "print-font-grow", UiText.PrintCommandFontGrow, "font-size-increase" ),
        new( "print-font-shrink", UiText.PrintCommandFontShrink, "font-size-decrease" ),
        new( "print-font-options", UiText.PrintCommandFontOptions, "settings", UiText.PrintLabelFontOptions ),
        new( "print-align-left", UiText.PrintCommandAlignLeft, "align-left" ),
        new( "print-align-center", UiText.PrintCommandAlignCenter, "align-center" ),
        new( "print-align-right", UiText.PrintCommandAlignRight, "align-right" ),
        new( "print-align-justify", UiText.PrintCommandAlignJustify, "justify" ),
        new( "print-first-line-indent", UiText.PrintCommandFirstLineIndent, "indent", UiText.PrintLabelFirstLineIndent ),
        new( "print-paragraph-settings", UiText.PrintCommandParagraphSettings, "paragraph" ),
        new( "print-line-height", UiText.PrintCommandLineHeight, "line-spacing", UiText.PrintLabelLineHeight ),
        new( "print-space-before", UiText.PrintCommandSpaceBefore, "print-space-before" ),
        new( "print-space-after", UiText.PrintCommandSpaceAfter, "print-space-after" ),
        new( "print-hyphenation", UiText.PrintCommandHyphenation, "hyphen", UiText.PrintLabelHyphenation ),
        new( "print-keep-with-next", UiText.PrintCommandKeepWithNext, "lock", UiText.PrintLabelKeepWithNext ),
        new( "print-keep-together", UiText.PrintCommandKeepTogether, "layers" ),
        new( "print-break-long-words", UiText.PrintCommandBreakLongWords, "dash" ),
        new( "print-widows-orphans", UiText.PrintCommandWidowsOrphans, "paragraph" ),
        new( "print-css", UiText.PrintCommandCss, "stylesheet" ),
        new( "print-source-styles", UiText.PrintCommandSourceStyles, "design", UiText.PrintLabelSourceStyles ),
        new( "print-filter-styles", UiText.PrintCommandFilterStyles, "filter" ),
        new( "print-compare", UiText.PrintCommandCompare, "compare" ),
        new( "print-punctuation", UiText.PrintCommandPunctuation, "quote", UiText.PrintLabelPunctuation ),
        new( "print-transliterate", UiText.PrintCommandTransliterate, "languages", UiText.PrintLabelTransliterate ),
        new( "print-input-encoding", UiText.PrintCommandInputEncoding, "globe" ),
        new( "print-normalize-text", UiText.PrintCommandNormalizeText, "unicode" ),
        new( "print-heuristics", UiText.PrintCommandHeuristics, "spelling", UiText.PrintLabelHeuristics ),
        new( "print-heuristics-enable", UiText.PrintCommandHeuristicsEnable, "accept", UiText.PrintLabelHeuristicsEnable ),
        new( "print-unwrap-lines", UiText.PrintCommandUnwrapLines, "continuous", UiText.PrintLabelUnwrapLines ),
        new( "print-dehyphenate", UiText.PrintCommandDehyphenate, "hyphen", UiText.PrintLabelDehyphenate ),
        new( "print-detect-headings", UiText.PrintCommandDetectHeadings, "heading", UiText.PrintLabelDetectHeadings ),
        new( "print-detect-chapters", UiText.PrintCommandDetectChapters, "tree", UiText.PrintLabelDetectChapters ),
        new( "print-page-break-rules", UiText.PrintCommandPageBreakRules, "page-break", UiText.PrintLabelPageBreakRules ),
        new( "print-first-image", UiText.PrintCommandFirstImage, "image" ),
        new( "print-fake-margins", UiText.PrintCommandFakeMargins, "outdent" ),
        new( "print-text-rules", AutomationText.PrintCommandTextRules, "search", UiText.PrintLabelTextRules ),
        new( "print-css-rules", AutomationText.PrintCommandCssRules, "stylesheet-rule", UiText.PrintLabelCssRules ),
        new( "print-html-rules", AutomationText.PrintCommandHtmlRules, "code", UiText.PrintLabelHtmlRules ),
        new( "print-move-elements", AutomationText.MoveElements, "indent", UiText.MoveElementsLabel ),
        new( "print-add-rule", UiText.PrintCommandAddRule, "plus", UiText.PrintLabelAddRule ),
        new( "print-all-rules", UiText.PrintCommandAllRules, "list" ),
        new( "print-compare-changes", UiText.PrintCommandCompareChanges, "compare", UiText.PrintLabelCompareChanges ),
        new( "print-inspect-changes", UiText.PrintCommandInspectChanges, "report" ),
        new( "print-reset-preparation", UiText.PrintCommandResetPreparation, "undo" ),
        new( "print-diagnostics", UiText.PrintCommandDiagnostics, "statistics" ),
        new( "print-cover", UiText.PrintCommandCover, "image", UiText.PrintLabelCover ),
        new( "print-cover-mode", UiText.PrintCommandCoverMode, "layers" ),
        new( "print-metadata-overrides", UiText.PrintCommandMetadataOverrides, "metadata", UiText.PrintLabelMetadataOverrides ),
        new( "print-metadata-page", UiText.PrintCommandMetadataPage, "document" ),
        new( "print-contents", UiText.PrintCommandContents, "outline", UiText.PrintLabelContents ),
        new( "print-toc-placement", UiText.PrintCommandTocPlacement, "list", UiText.PrintLabelTocPlacement ),
        new( "print-toc-detection", UiText.PrintCommandTocDetection, "tree", UiText.PrintLabelTocDetection ),
        new( "print-index", UiText.PrintCommandIndex, "ordered-list" ),
        new( "print-header", UiText.PrintCommandHeader, "print-header", UiText.PrintLabelHeader ),
        new( "print-footer", UiText.PrintCommandFooter, "print-footer", UiText.PrintLabelFooter ),
        new( "print-running-templates", UiText.PrintCommandRunningTemplates, "edit", UiText.PrintLabelRunningTemplates ),
        new( "print-page-numbering", UiText.PrintCommandPageNumbering, "page-number" ),
        new( "print-footnotes", UiText.PrintCommandFootnotes, "footnote" ),
        new( "print-document", UiText.PrintCommandDocument, "print" ),
        new( "print-export-pdf", UiText.PrintCommandExportPdf, "pdf-export" ),
        new( "print-pdf-format", UiText.PrintCommandPdfFormat, "pdf-source" ),
        new( "print-pdf-options", UiText.PrintCommandPdfOptions, "settings" ),
        new( "print-sheet-size", UiText.PrintCommandSheetSize, "print-sheet" ),
        new( "print-imposition", UiText.PrintCommandImposition, "print-grid" ),
        new( "print-duplex", UiText.PrintCommandDuplex, "sync" ),
        new( "print-sheet-orientation", UiText.PrintCommandSheetOrientation, "print-orientation", UiText.PrintLabelSheetOrientation ),
        new( "print-sheet-settings", UiText.PrintCommandSheetSettings, "settings" ),
        new( "print-page-range", UiText.PrintCommandPageRange, "pages" ),
        new( "print-copies", UiText.PrintCommandCopies, "copy" ),
        new( "print-crop-marks", UiText.PrintCommandCropMarks, "crop-marks" ),
        new( "print-bleed", UiText.PrintCommandBleed, "print-margins" ),
        new( "print-printer-offsets", UiText.PrintCommandPrinterOffsets, "ruler" ),
        new( "print-view-logical", UiText.PrintCommandViewLogical, "print-spread" ),
        new( "print-view-sheet", UiText.PrintCommandViewSheet, "print-sheet" ),
        new( "print-preflight", UiText.PrintCommandPreflight, "print-preflight" ),
        new( "print-conversion-report", UiText.PrintCommandConversionReport, "download" ),
        new( "print-mark-links", UiText.PrintCommandMarkLinks, "link" ),
        new( "print-advanced-pdf", UiText.PrintCommandAdvancedPdf, "settings" )
    ];
}
