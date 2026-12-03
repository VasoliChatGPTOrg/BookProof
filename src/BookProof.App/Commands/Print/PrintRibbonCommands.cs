namespace Vipl.BookProof.App.Commands;

/// <summary>
/// A command of the print ribbons: its stable ID, full title, icon and the issue that owns its behavior. A labelled
/// ribbon control shows the short label where the group already says what it belongs to; the title stays its name.
/// A command bound to the print profile names what it does there: it reveals a setting or a category in the settings
/// inspector, flips a toggle, or states one choice of a setting. A command with no binding that is not handled by the
/// window has no behavior yet and opens the notice naming its issue.
/// </summary>
internal sealed record PrintRibbonCommand( string Id, string Title, string Icon, int Issue, string? ShortLabel = null )
{
    public string Label => ShortLabel ?? Title;

    /// <summary>The setting the command reveals, or states when <see cref="Choice"/> names the value.</summary>
    public string? Field { get; init; }

    /// <summary>The value of <see cref="Field"/> the command states; the command is checked while the profile resolves to it.</summary>
    public string? Choice { get; init; }

    /// <summary>The toggle setting the command flips; the command is checked while it is on.</summary>
    public string? Toggle { get; init; }

    /// <summary>The category the command opens in the settings inspector.</summary>
    public PrintSettingCategory? Category { get; init; }

    /// <summary>Whether the window registers the command's own behavior.</summary>
    public bool Handled { get; init; }

    public bool IsGap => Field is null && Toggle is null && Category is null && !Handled;

    public bool Checkable => Toggle is not null || Choice is not null;
}

/// <summary>
/// The commands the V17 print ribbons place. Those bound to the print profile work on it; the others have no engine
/// behind them yet and open the shared notice that names their issue until the commit that implements them.
/// </summary>
internal static class PrintRibbonCommands
{
    internal static PrintRibbonCommand[] Create() =>
    [
        new( "print-profile", UiText.PrintCommandProfile, "print-profile", 444 )
        {
            Handled = true
        },
        new( "print-profile-save", UiText.PrintCommandProfileSave, "save", 444 )
        {
            Handled = true
        },
        new( "print-profile-new", UiText.PrintCommandProfileNew, "plus", 444 )
        {
            Handled = true
        },
        new( "print-profile-duplicate", UiText.PrintCommandProfileDuplicate, "copy", 444 )
        {
            Handled = true
        },
        new( "print-profile-export", UiText.PrintCommandProfileExport, "upload", 444 )
        {
            Handled = true
        },
        new( "print-paper", UiText.PrintCommandPaper, "print-paper", 445, UiText.PrintLabelPaper )
        {
            Field = "paper"
        },
        new( "print-margins", UiText.PrintCommandMargins, "print-margins", 416 ),
        new( "print-orientation", UiText.PrintCommandOrientation, "print-orientation", 444 )
        {
            Field = "orientation"
        },
        new( "print-page-setup", UiText.PrintCommandPageSetup, "settings", 443 )
        {
            Category = PrintSettingCategory.PageSetup
        },
        new( "print-sections", UiText.PrintCommandSections, "section-break", 453, UiText.PrintLabelSections )
        {
            Field = "chapterMark"
        },
        new( "print-binding-edge", UiText.PrintCommandBindingEdge, "book", 416, UiText.PrintLabelBindingEdge )
        {
            Field = "binding"
        },
        new( "print-gutter", UiText.PrintCommandGutter, "print-gutter", 416 )
        {
            Field = "gutter"
        },
        new( "print-columns", UiText.PrintCommandColumns, "print-columns", 444 )
        {
            Field = "columns"
        },
        new( "print-column-gap", UiText.PrintCommandColumnGap, "ruler", 444 )
        {
            Field = "columnGap"
        },
        new( "print-view-single", UiText.PrintCommandViewSingle, "print-single", 446 ),
        new( "print-view-facing", UiText.PrintCommandViewFacing, "print-spread", 446 ),
        new( "print-view-multiple", UiText.PrintCommandViewMultiple, "print-grid", 446 ),
        new( "print-fit-page", UiText.PrintCommandFitPage, "fit-page", 446 ),
        new( "print-previous-page", UiText.PrintCommandPreviousPage, "previous", 446 ),
        new( "print-next-page", UiText.PrintCommandNextPage, "next", 446 ),
        new( "print-actual-size", UiText.PrintCommandActualSize, "zoom-in", 446 ),
        new( "print-margin-guides", UiText.PrintCommandMarginGuides, "ruler", 446 ),
        new( "print-page-offsets", UiText.PrintCommandPageOffsets, "print-gutter", 416, UiText.PrintLabelPageOffsets )
        {
            Field = "oddEven"
        },
        new( "print-inspector", UiText.PrintCommandInspector, "inspector", 443, UiText.PrintLabelInspector )
        {
            Category = PrintSettingCategory.PageSetup
        },
        new( "print-font-family", UiText.PrintCommandFontFamily, "typography", 447, UiText.PrintLabelFontFamily )
        {
            Field = "font"
        },
        new( "print-font-size", UiText.PrintCommandFontSize, "font-size-increase", 447, UiText.PrintLabelFontSize )
        {
            Field = "size"
        },
        new( "print-font-grow", UiText.PrintCommandFontGrow, "font-size-increase", 447 )
        {
            Handled = true
        },
        new( "print-font-shrink", UiText.PrintCommandFontShrink, "font-size-decrease", 447 )
        {
            Handled = true
        },
        new( "print-font-options", UiText.PrintCommandFontOptions, "settings", 447, UiText.PrintLabelFontOptions )
        {
            Category = PrintSettingCategory.Fonts
        },
        new( "print-align-left", UiText.PrintCommandAlignLeft, "align-left", 448 )
        {
            Field = "align", Choice = "left"
        },
        new( "print-align-center", UiText.PrintCommandAlignCenter, "align-center", 448 )
        {
            Field = "align", Choice = "center"
        },
        new( "print-align-right", UiText.PrintCommandAlignRight, "align-right", 448 )
        {
            Field = "align", Choice = "right"
        },
        new( "print-align-justify", UiText.PrintCommandAlignJustify, "justify", 448 )
        {
            Field = "align", Choice = "justify"
        },
        new( "print-first-line-indent", UiText.PrintCommandFirstLineIndent, "indent", 448, UiText.PrintLabelFirstLineIndent )
        {
            Field = "indent"
        },
        new( "print-paragraph-settings", UiText.PrintCommandParagraphSettings, "paragraph", 448 )
        {
            Category = PrintSettingCategory.Paragraphs
        },
        new( "print-line-height", UiText.PrintCommandLineHeight, "line-spacing", 448, UiText.PrintLabelLineHeight )
        {
            Field = "leading"
        },
        new( "print-space-before", UiText.PrintCommandSpaceBefore, "print-space-before", 448 )
        {
            Field = "spaceBefore"
        },
        new( "print-space-after", UiText.PrintCommandSpaceAfter, "print-space-after", 448 )
        {
            Field = "spaceAfter"
        },
        new( "print-hyphenation", UiText.PrintCommandHyphenation, "hyphen", 449, UiText.PrintLabelHyphenation )
        {
            Toggle = "hyphenation"
        },
        new( "print-keep-with-next", UiText.PrintCommandKeepWithNext, "lock", 449, UiText.PrintLabelKeepWithNext )
        {
            Toggle = "keepNext"
        },
        new( "print-keep-together", UiText.PrintCommandKeepTogether, "layers", 449 )
        {
            Toggle = "keepTogether"
        },
        new( "print-break-long-words", UiText.PrintCommandBreakLongWords, "dash", 449 )
        {
            Toggle = "longWords"
        },
        new( "print-widows-orphans", UiText.PrintCommandWidowsOrphans, "paragraph", 449 )
        {
            Field = "widows"
        },
        new( "print-css", UiText.PrintCommandCss, "stylesheet", 450 )
        {
            Field = "extraCss"
        },
        new( "print-source-styles", UiText.PrintCommandSourceStyles, "design", 450, UiText.PrintLabelSourceStyles )
        {
            Toggle = "sourceCss"
        },
        new( "print-filter-styles", UiText.PrintCommandFilterStyles, "filter", 450 )
        {
            Field = "filterFonts"
        },
        new( "print-compare", UiText.PrintCommandCompare, "compare", 446 ),
        new( "print-punctuation", UiText.PrintCommandPunctuation, "quote", 451, UiText.PrintLabelPunctuation )
        {
            Field = "punctuation"
        },
        new( "print-transliterate", UiText.PrintCommandTransliterate, "languages", 451, UiText.PrintLabelTransliterate )
        {
            Field = "transliterate"
        },
        new( "print-input-encoding", UiText.PrintCommandInputEncoding, "globe", 451 )
        {
            Field = "encoding"
        },
        new( "print-heuristics", UiText.PrintCommandHeuristics, "spelling", 452, UiText.PrintLabelHeuristics )
        {
            Category = PrintSettingCategory.Heuristics
        },
        new( "print-heuristics-enable", UiText.PrintCommandHeuristicsEnable, "accept", 452, UiText.PrintLabelHeuristicsEnable )
        {
            Toggle = "heuristics"
        },
        new( "print-unwrap-lines", UiText.PrintCommandUnwrapLines, "continuous", 452, UiText.PrintLabelUnwrapLines )
        {
            Toggle = "unwrap"
        },
        new( "print-dehyphenate", UiText.PrintCommandDehyphenate, "hyphen", 452, UiText.PrintLabelDehyphenate )
        {
            Toggle = "dehyphenate"
        },
        new( "print-detect-headings", UiText.PrintCommandDetectHeadings, "heading", 452, UiText.PrintLabelDetectHeadings )
        {
            Toggle = "detectHeadings"
        },
        new( "print-detect-chapters", UiText.PrintCommandDetectChapters, "tree", 453, UiText.PrintLabelDetectChapters )
        {
            Field = "chapterXpath"
        },
        new( "print-page-break-rules", UiText.PrintCommandPageBreakRules, "page-break", 453, UiText.PrintLabelPageBreakRules )
        {
            Field = "breakXpath"
        },
        new( "print-first-image", UiText.PrintCommandFirstImage, "image", 453 )
        {
            Toggle = "removeFirstImage"
        },
        new( "print-fake-margins", UiText.PrintCommandFakeMargins, "outdent", 453 )
        {
            Toggle = "fakeMargins"
        },
        new( "print-text-rules", UiText.PrintCommandTextRules, "search", 454, UiText.PrintLabelTextRules ),
        new( "print-css-rules", UiText.PrintCommandCssRules, "stylesheet-rule", 455, UiText.PrintLabelCssRules ),
        new( "print-html-rules", UiText.PrintCommandHtmlRules, "code", 456, UiText.PrintLabelHtmlRules ),
        new( "print-add-rule", UiText.PrintCommandAddRule, "plus", 454, UiText.PrintLabelAddRule ),
        new( "print-all-rules", UiText.PrintCommandAllRules, "list", 454 )
        {
            Category = PrintSettingCategory.TransformRules
        },
        new( "print-compare-changes", UiText.PrintCommandCompareChanges, "compare", 454, UiText.PrintLabelCompareChanges ),
        new( "print-inspect-changes", UiText.PrintCommandInspectChanges, "report", 454 ),
        new( "print-reset-preparation", UiText.PrintCommandResetPreparation, "undo", 444 )
        {
            Handled = true
        },
        new( "print-diagnostics", UiText.PrintCommandDiagnostics, "statistics", 461 )
        {
            Category = PrintSettingCategory.Diagnostics
        },
        new( "print-cover", UiText.PrintCommandCover, "image", 457, UiText.PrintLabelCover ),
        new( "print-cover-mode", UiText.PrintCommandCoverMode, "layers", 457 )
        {
            Field = "coverMode"
        },
        new( "print-metadata-overrides", UiText.PrintCommandMetadataOverrides, "metadata", 457, UiText.PrintLabelMetadataOverrides )
        {
            Field = "metaTitle"
        },
        new( "print-metadata-page", UiText.PrintCommandMetadataPage, "document", 457 )
        {
            Toggle = "metaPage"
        },
        new( "print-contents", UiText.PrintCommandContents, "outline", 458, UiText.PrintLabelContents ),
        new( "print-toc-placement", UiText.PrintCommandTocPlacement, "list", 458, UiText.PrintLabelTocPlacement )
        {
            Field = "tocPlacement"
        },
        new( "print-toc-detection", UiText.PrintCommandTocDetection, "tree", 458, UiText.PrintLabelTocDetection )
        {
            Field = "tocMode"
        },
        new( "print-index", UiText.PrintCommandIndex, "ordered-list", 460 )
        {
            Toggle = "printIndex"
        },
        new( "print-header", UiText.PrintCommandHeader, "print-header", 459, UiText.PrintLabelHeader )
        {
            Field = "header"
        },
        new( "print-footer", UiText.PrintCommandFooter, "print-footer", 459, UiText.PrintLabelFooter )
        {
            Field = "footer"
        },
        new( "print-running-templates", UiText.PrintCommandRunningTemplates, "edit", 459, UiText.PrintLabelRunningTemplates )
        {
            Field = "headerText"
        },
        new( "print-page-numbering", UiText.PrintCommandPageNumbering, "page-number", 459 )
        {
            Field = "numberStart"
        },
        new( "print-footnotes", UiText.PrintCommandFootnotes, "footnote", 460 )
        {
            Field = "footnotePlacement"
        },
        new( "print-document", UiText.PrintCommandDocument, "print", 418 ),
        new( "print-export-pdf", UiText.PrintCommandExportPdf, "pdf-export", 418 ),
        new( "print-pdf-format", UiText.PrintCommandPdfFormat, "pdf-source", 461 )
        {
            Field = "pdfFormat"
        },
        new( "print-pdf-options", UiText.PrintCommandPdfOptions, "settings", 461 )
        {
            Category = PrintSettingCategory.PdfSettings
        },
        new( "print-sheet-size", UiText.PrintCommandSheetSize, "print-sheet", 445 ),
        new( "print-imposition", UiText.PrintCommandImposition, "print-grid", 462 )
        {
            Field = "imposition"
        },
        new( "print-duplex", UiText.PrintCommandDuplex, "sync", 462 )
        {
            Field = "duplex"
        },
        new( "print-sheet-orientation", UiText.PrintCommandSheetOrientation, "print-orientation", 462, UiText.PrintLabelSheetOrientation )
        {
            Field = "sheetOrientation"
        },
        new( "print-sheet-settings", UiText.PrintCommandSheetSettings, "settings", 462 )
        {
            Category = PrintSettingCategory.SheetAndBinding
        },
        new( "print-page-range", UiText.PrintCommandPageRange, "pages", 461 )
        {
            Field = "range"
        },
        new( "print-copies", UiText.PrintCommandCopies, "copy", 418 )
        {
            Field = "copies"
        },
        new( "print-crop-marks", UiText.PrintCommandCropMarks, "crop-marks", 462 )
        {
            Toggle = "cropMarks"
        },
        new( "print-bleed", UiText.PrintCommandBleed, "print-margins", 462 )
        {
            Field = "bleed"
        },
        new( "print-view-logical", UiText.PrintCommandViewLogical, "print-spread", 446 ),
        new( "print-view-sheet", UiText.PrintCommandViewSheet, "print-sheet", 446 ),
        new( "print-preflight", UiText.PrintCommandPreflight, "print-preflight", 461 ),
        new( "print-conversion-report", UiText.PrintCommandConversionReport, "download", 461 ),
        new( "print-mark-links", UiText.PrintCommandMarkLinks, "link", 461 )
        {
            Toggle = "debugLinks"
        },
        new( "print-advanced-pdf", UiText.PrintCommandAdvancedPdf, "settings", 461 )
        {
            Category = PrintSettingCategory.PdfSettings
        }
    ];

    /// <summary>The commands without behavior as placed-but-missing ribbon commands, available whenever a revision is open.</summary>
    internal static IEnumerable<RibbonGap> Gaps() => Create()
        .Where( command => command.IsGap )
        .Select( command => new RibbonGap( command.Id, command.Title, UiText.PrintCategory, RibbonEligibility.Revision, command.Issue ) );
}
