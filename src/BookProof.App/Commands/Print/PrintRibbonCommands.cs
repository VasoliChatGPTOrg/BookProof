namespace Vipl.BookProof.App.Commands;

/// <summary>
/// A command of the print ribbons: its stable ID, full title, icon and the issue that owns its behavior. A labelled
/// ribbon control shows the short label where the group already says what it belongs to; the title stays its name.
/// </summary>
internal sealed record PrintRibbonCommand( string Id, string Title, string Icon, int Issue, string? ShortLabel = null )
{
    public string Label => ShortLabel ?? Title;
}

/// <summary>
/// The commands the V17 print ribbons place. None has an engine behind it yet, so each opens the shared notice that
/// names its issue; an entry moves to the command catalog in the commit that implements it.
/// </summary>
internal static class PrintRibbonCommands
{
    internal static PrintRibbonCommand[] Create() =>
    [
        new( "print-profile", UiText.PrintCommandProfile, "print-profile", 444 ),
        new( "print-profile-save", UiText.PrintCommandProfileSave, "save", 444 ),
        new( "print-profile-new", UiText.PrintCommandProfileNew, "plus", 444 ),
        new( "print-profile-duplicate", UiText.PrintCommandProfileDuplicate, "copy", 444 ),
        new( "print-profile-export", UiText.PrintCommandProfileExport, "upload", 444 ),
        new( "print-paper", UiText.PrintCommandPaper, "print-paper", 445, UiText.PrintLabelPaper ),
        new( "print-margins", UiText.PrintCommandMargins, "print-margins", 416 ),
        new( "print-orientation", UiText.PrintCommandOrientation, "print-orientation", 444 ),
        new( "print-page-setup", UiText.PrintCommandPageSetup, "settings", 443 ),
        new( "print-sections", UiText.PrintCommandSections, "section-break", 453, UiText.PrintLabelSections ),
        new( "print-binding-edge", UiText.PrintCommandBindingEdge, "book", 416, UiText.PrintLabelBindingEdge ),
        new( "print-gutter", UiText.PrintCommandGutter, "print-gutter", 416 ),
        new( "print-columns", UiText.PrintCommandColumns, "print-columns", 444 ),
        new( "print-column-gap", UiText.PrintCommandColumnGap, "ruler", 444 ),
        new( "print-view-single", UiText.PrintCommandViewSingle, "print-single", 446 ),
        new( "print-view-facing", UiText.PrintCommandViewFacing, "print-spread", 446 ),
        new( "print-view-multiple", UiText.PrintCommandViewMultiple, "print-grid", 446 ),
        new( "print-fit-page", UiText.PrintCommandFitPage, "fit-page", 446 ),
        new( "print-previous-page", UiText.PrintCommandPreviousPage, "previous", 446 ),
        new( "print-next-page", UiText.PrintCommandNextPage, "next", 446 ),
        new( "print-actual-size", UiText.PrintCommandActualSize, "zoom-in", 446 ),
        new( "print-margin-guides", UiText.PrintCommandMarginGuides, "ruler", 446 ),
        new( "print-page-offsets", UiText.PrintCommandPageOffsets, "print-gutter", 416, UiText.PrintLabelPageOffsets ),
        new( "print-inspector", UiText.PrintCommandInspector, "inspector", 443, UiText.PrintLabelInspector ),
        new( "print-font-family", UiText.PrintCommandFontFamily, "typography", 447, UiText.PrintLabelFontFamily ),
        new( "print-font-size", UiText.PrintCommandFontSize, "font-size-increase", 447, UiText.PrintLabelFontSize ),
        new( "print-font-grow", UiText.PrintCommandFontGrow, "font-size-increase", 447 ),
        new( "print-font-shrink", UiText.PrintCommandFontShrink, "font-size-decrease", 447 ),
        new( "print-font-options", UiText.PrintCommandFontOptions, "settings", 447, UiText.PrintLabelFontOptions ),
        new( "print-align-left", UiText.PrintCommandAlignLeft, "align-left", 448 ),
        new( "print-align-center", UiText.PrintCommandAlignCenter, "align-center", 448 ),
        new( "print-align-right", UiText.PrintCommandAlignRight, "align-right", 448 ),
        new( "print-align-justify", UiText.PrintCommandAlignJustify, "justify", 448 ),
        new( "print-first-line-indent", UiText.PrintCommandFirstLineIndent, "indent", 448, UiText.PrintLabelFirstLineIndent ),
        new( "print-paragraph-settings", UiText.PrintCommandParagraphSettings, "paragraph", 448 ),
        new( "print-line-height", UiText.PrintCommandLineHeight, "line-spacing", 448, UiText.PrintLabelLineHeight ),
        new( "print-space-before", UiText.PrintCommandSpaceBefore, "print-space-before", 448 ),
        new( "print-space-after", UiText.PrintCommandSpaceAfter, "print-space-after", 448 ),
        new( "print-hyphenation", UiText.PrintCommandHyphenation, "hyphen", 449, UiText.PrintLabelHyphenation ),
        new( "print-keep-with-next", UiText.PrintCommandKeepWithNext, "lock", 449, UiText.PrintLabelKeepWithNext ),
        new( "print-keep-together", UiText.PrintCommandKeepTogether, "layers", 449 ),
        new( "print-break-long-words", UiText.PrintCommandBreakLongWords, "dash", 449 ),
        new( "print-widows-orphans", UiText.PrintCommandWidowsOrphans, "paragraph", 449 ),
        new( "print-css", UiText.PrintCommandCss, "stylesheet", 450 ),
        new( "print-source-styles", UiText.PrintCommandSourceStyles, "design", 450, UiText.PrintLabelSourceStyles ),
        new( "print-filter-styles", UiText.PrintCommandFilterStyles, "filter", 450 ),
        new( "print-compare", UiText.PrintCommandCompare, "compare", 446 ),
        new( "print-punctuation", UiText.PrintCommandPunctuation, "quote", 451, UiText.PrintLabelPunctuation ),
        new( "print-transliterate", UiText.PrintCommandTransliterate, "languages", 451, UiText.PrintLabelTransliterate ),
        new( "print-input-encoding", UiText.PrintCommandInputEncoding, "globe", 451 ),
        new( "print-heuristics", UiText.PrintCommandHeuristics, "spelling", 452, UiText.PrintLabelHeuristics ),
        new( "print-heuristics-enable", UiText.PrintCommandHeuristicsEnable, "accept", 452, UiText.PrintLabelHeuristicsEnable ),
        new( "print-unwrap-lines", UiText.PrintCommandUnwrapLines, "continuous", 452, UiText.PrintLabelUnwrapLines ),
        new( "print-dehyphenate", UiText.PrintCommandDehyphenate, "hyphen", 452, UiText.PrintLabelDehyphenate ),
        new( "print-detect-headings", UiText.PrintCommandDetectHeadings, "heading", 452, UiText.PrintLabelDetectHeadings ),
        new( "print-detect-chapters", UiText.PrintCommandDetectChapters, "tree", 453, UiText.PrintLabelDetectChapters ),
        new( "print-page-break-rules", UiText.PrintCommandPageBreakRules, "page-break", 453, UiText.PrintLabelPageBreakRules ),
        new( "print-first-image", UiText.PrintCommandFirstImage, "image", 453 ),
        new( "print-fake-margins", UiText.PrintCommandFakeMargins, "outdent", 453 ),
        new( "print-text-rules", UiText.PrintCommandTextRules, "search", 454, UiText.PrintLabelTextRules ),
        new( "print-css-rules", UiText.PrintCommandCssRules, "stylesheet-rule", 455, UiText.PrintLabelCssRules ),
        new( "print-html-rules", UiText.PrintCommandHtmlRules, "code", 456, UiText.PrintLabelHtmlRules ),
        new( "print-add-rule", UiText.PrintCommandAddRule, "plus", 454, UiText.PrintLabelAddRule ),
        new( "print-all-rules", UiText.PrintCommandAllRules, "list", 454 ),
        new( "print-compare-changes", UiText.PrintCommandCompareChanges, "compare", 454, UiText.PrintLabelCompareChanges ),
        new( "print-inspect-changes", UiText.PrintCommandInspectChanges, "report", 454 ),
        new( "print-reset-preparation", UiText.PrintCommandResetPreparation, "undo", 444 ),
        new( "print-diagnostics", UiText.PrintCommandDiagnostics, "statistics", 461 ),
        new( "print-cover", UiText.PrintCommandCover, "image", 457, UiText.PrintLabelCover ),
        new( "print-cover-mode", UiText.PrintCommandCoverMode, "layers", 457 ),
        new( "print-metadata-overrides", UiText.PrintCommandMetadataOverrides, "metadata", 457, UiText.PrintLabelMetadataOverrides ),
        new( "print-metadata-page", UiText.PrintCommandMetadataPage, "document", 457 ),
        new( "print-contents", UiText.PrintCommandContents, "outline", 458, UiText.PrintLabelContents ),
        new( "print-toc-placement", UiText.PrintCommandTocPlacement, "list", 458, UiText.PrintLabelTocPlacement ),
        new( "print-toc-detection", UiText.PrintCommandTocDetection, "tree", 458, UiText.PrintLabelTocDetection ),
        new( "print-index", UiText.PrintCommandIndex, "ordered-list", 460 ),
        new( "print-header", UiText.PrintCommandHeader, "print-header", 459, UiText.PrintLabelHeader ),
        new( "print-footer", UiText.PrintCommandFooter, "print-footer", 459, UiText.PrintLabelFooter ),
        new( "print-running-templates", UiText.PrintCommandRunningTemplates, "edit", 459, UiText.PrintLabelRunningTemplates ),
        new( "print-page-numbering", UiText.PrintCommandPageNumbering, "page-number", 459 ),
        new( "print-footnotes", UiText.PrintCommandFootnotes, "footnote", 460 ),
        new( "print-document", UiText.PrintCommandDocument, "print", 418 ),
        new( "print-export-pdf", UiText.PrintCommandExportPdf, "pdf-export", 418 ),
        new( "print-pdf-format", UiText.PrintCommandPdfFormat, "pdf-source", 461 ),
        new( "print-pdf-options", UiText.PrintCommandPdfOptions, "settings", 461 ),
        new( "print-sheet-size", UiText.PrintCommandSheetSize, "print-sheet", 445 ),
        new( "print-imposition", UiText.PrintCommandImposition, "print-grid", 462 ),
        new( "print-duplex", UiText.PrintCommandDuplex, "sync", 462 ),
        new( "print-sheet-orientation", UiText.PrintCommandSheetOrientation, "print-orientation", 462, UiText.PrintLabelSheetOrientation ),
        new( "print-sheet-settings", UiText.PrintCommandSheetSettings, "settings", 462 ),
        new( "print-page-range", UiText.PrintCommandPageRange, "pages", 461 ),
        new( "print-copies", UiText.PrintCommandCopies, "copy", 418 ),
        new( "print-crop-marks", UiText.PrintCommandCropMarks, "crop-marks", 462 ),
        new( "print-bleed", UiText.PrintCommandBleed, "print-margins", 462 ),
        new( "print-view-logical", UiText.PrintCommandViewLogical, "print-spread", 446 ),
        new( "print-view-sheet", UiText.PrintCommandViewSheet, "print-sheet", 446 ),
        new( "print-preflight", UiText.PrintCommandPreflight, "print-preflight", 461 ),
        new( "print-conversion-report", UiText.PrintCommandConversionReport, "download", 461 ),
        new( "print-mark-links", UiText.PrintCommandMarkLinks, "link", 461 ),
        new( "print-advanced-pdf", UiText.PrintCommandAdvancedPdf, "settings", 461 )
    ];

    /// <summary>The same commands as placed-but-missing ribbon commands, available whenever a revision is open.</summary>
    internal static IEnumerable<RibbonGap> Gaps() => Create().Select( command => new RibbonGap( command.Id, command.Title, UiText.PrintCategory, RibbonEligibility.Revision, command.Issue ) );
}
