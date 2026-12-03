namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Dictionary<string, PrintRibbonCommand> _printCommands = PrintRibbonCommands.Create().ToDictionary( command => command.Id, StringComparer.Ordinal );

    private Button PrintLarge( string id ) => Titled( RibbonLarge( id, _printCommands[ id ].Label, _printCommands[ id ].Icon ) );

    private Button PrintSmall( string id ) => Titled( RibbonSmall( id, _printCommands[ id ].Label, _printCommands[ id ].Icon, _printCommands[ id ].Checkable ) );

    /// <summary>Names a control that shows a command's short label by the command's full title, for assistive technology and the tooltip.</summary>
    private Button Titled( Button control )
    {
        var command = _printCommands[ ( string ) control.Tag! ];
        Describe( control, command.Title );
        ToolTip.SetTip( control, CommandTip( command.Id, command.Title ) );
        return control;
    }

    private Button PrintIcon( string id ) => IconCommand( id, _printCommands[ id ].Title, _printCommands[ id ].Icon, checkable: _printCommands[ id ].Checkable );

    private Control PrintIcons( params string[] ids ) => Row( [ .. ids.Select( PrintIcon ) ] );

    /// <summary>The V17 print ribbons in header order; only the Print workspace offers them.</summary>
    private TabItem[] PrintRibbonTabs() => [ PageLayoutRibbonTab(), TypesettingRibbonTab(), PreparationRibbonTab(), BookMatterRibbonTab(), PrintOutputRibbonTab() ];

    /// <summary>Profile, trim size, margins, binding and columns, with the preview controls every print ribbon keeps at hand.</summary>
    private TabItem PageLayoutRibbonTab() => RibbonTab( StudioRibbonTab.PageLayout,
        UiText.PrintTabPageLayout,
        Group( UiText.PrintGroupProfile,
            0,
            PrintLarge( "print-profile" ),
            Column( PrintIcons( "print-profile-save", "print-profile-new" ), PrintIcons( "print-profile-duplicate", "print-profile-export" ) ) ),
        Group( UiText.PrintGroupPageSetup,
            0,
            PrintLarge( "print-paper" ),
            PrintLarge( "print-margins" ),
            Column( Row( PrintSmall( "print-orientation" ), PrintIcon( "print-page-setup" ) ), PrintSmall( "print-sections" ) ) ),
        Group( UiText.PrintGroupBinding, 1, Column( PrintSmall( "print-binding-edge" ), PrintSmall( "print-gutter" ) ) ),
        Group( UiText.PrintGroupColumns, 1, Column( PrintSmall( "print-columns" ), PrintSmall( "print-column-gap" ) ) ),
        Group( UiText.PrintGroupPreview,
            2,
            Column( PrintIcons( "print-view-single", "print-view-facing", "print-view-multiple", "print-fit-page" ),
                PrintIcons( "print-previous-page", "print-next-page", "print-actual-size", "print-margin-guides" ) ) ),
        Group( UiText.PrintGroupSettings, 3, Column( PrintSmall( "print-page-offsets" ), PrintSmall( "print-inspector" ) ) ) );

    /// <summary>Print-only fonts, paragraph metrics, line breaking and the print CSS cascade.</summary>
    private TabItem TypesettingRibbonTab() => RibbonTab( StudioRibbonTab.Typesetting,
        UiText.PrintTabTypesetting,
        Group( UiText.PrintGroupFonts,
            0,
            Column( Row( PrintSmall( "print-font-family" ), PrintSmall( "print-font-size" ) ),
                Row( PrintIcon( "print-font-grow" ), PrintIcon( "print-font-shrink" ), PrintSmall( "print-font-options" ) ) ) ),
        Group( UiText.PrintGroupAlignment,
            0,
            Column( PrintIcons( "print-align-left", "print-align-center", "print-align-right", "print-align-justify" ),
                Row( PrintSmall( "print-first-line-indent" ), PrintIcon( "print-paragraph-settings" ) ) ) ),
        Group( UiText.PrintGroupSpacing,
            1,
            Column( PrintSmall( "print-line-height" ), Row( PrintIcon( "print-space-before" ), PrintIcon( "print-space-after" ) ) ) ),
        Group( UiText.PrintGroupTextFlow,
            1,
            Column( Row( PrintSmall( "print-hyphenation" ), PrintSmall( "print-keep-with-next" ) ),
                Row( PrintSmall( "print-keep-together" ), PrintIcon( "print-break-long-words" ), PrintIcon( "print-widows-orphans" ) ) ) ),
        Group( UiText.PrintGroupCss,
            2,
            PrintLarge( "print-css" ),
            Column( PrintSmall( "print-source-styles" ), PrintIcons( "print-filter-styles", "print-css-rules" ) ) ),
        Group( UiText.PrintGroupPreview,
            3,
            Column( PrintIcons( "print-compare", "print-inspector" ), PrintIcons( "print-fit-page", "print-margin-guides" ) ) ) );

    /// <summary>Normalization, heuristics, structure detection and the ordered transform rules, all on an output copy.</summary>
    private TabItem PreparationRibbonTab() => RibbonTab( StudioRibbonTab.Preparation,
        UiText.PrintTabPreparation,
        Group( UiText.PrintGroupText,
            0,
            Column( Row( PrintSmall( "print-punctuation" ), PrintIcon( "print-input-encoding" ) ), PrintSmall( "print-transliterate" ) ) ),
        Group( UiText.PrintGroupHeuristics,
            1,
            PrintLarge( "print-heuristics" ),
            Column( Row( PrintSmall( "print-heuristics-enable" ), PrintSmall( "print-unwrap-lines" ) ),
                Row( PrintSmall( "print-dehyphenate" ), PrintSmall( "print-detect-headings" ) ) ) ),
        Group( UiText.PrintGroupStructure,
            1,
            Column( Row( PrintSmall( "print-detect-chapters" ), PrintSmall( "print-page-break-rules" ) ),
                PrintIcons( "print-toc-detection", "print-first-image", "print-fake-margins" ) ) ),
        Group( UiText.PrintGroupTransform,
            0,
            Column( Row( PrintSmall( "print-text-rules" ), PrintSmall( "print-css-rules" ), PrintSmall( "print-html-rules" ) ),
                Row( PrintSmall( "print-add-rule" ), PrintIcon( "print-all-rules" ) ) ) ),
        Group( UiText.PrintGroupReview,
            2,
            PrintLarge( "print-compare-changes" ),
            Column( PrintIcons( "print-inspect-changes", "print-reset-preparation" ), PrintIcons( "print-inspector", "print-diagnostics" ) ) ) );

    /// <summary>Output-only cover and metadata, printed contents and index, running headers, footers and numbering.</summary>
    private TabItem BookMatterRibbonTab() => RibbonTab( StudioRibbonTab.BookMatter,
        UiText.PrintTabBookMatter,
        Group( UiText.PrintGroupCover,
            0,
            PrintLarge( "print-cover" ),
            Column( PrintSmall( "print-cover-mode" ), Row( PrintSmall( "print-metadata-overrides" ), PrintIcon( "print-metadata-page" ) ) ) ),
        Group( UiText.PrintGroupContents,
            0,
            PrintLarge( "print-contents" ),
            Column( PrintSmall( "print-toc-placement" ), Row( PrintSmall( "print-toc-detection" ), PrintIcon( "print-index" ) ) ) ),
        Group( UiText.PrintGroupRunning,
            1,
            Column( Row( PrintSmall( "print-header" ), PrintSmall( "print-running-templates" ) ),
                Row( PrintSmall( "print-footer" ), PrintIcon( "print-page-numbering" ), PrintIcon( "print-footnotes" ) ) ) ),
        Group( UiText.PrintGroupPreview,
            2,
            Column( PrintIcons( "print-previous-page", "print-next-page", "print-fit-page" ), PrintIcons( "print-inspector", "print-compare" ) ) ) );

    /// <summary>Printing and PDF export, the physical sheet with imposition, the output range and preflight.</summary>
    private TabItem PrintOutputRibbonTab() => RibbonTab( StudioRibbonTab.PrintOutput,
        UiText.PrintTabPrintOutput,
        Group( UiText.PrintGroupOutput,
            0,
            PrintLarge( "print-document" ),
            PrintLarge( "print-export-pdf" ),
            Column( PrintSmall( "print-pdf-format" ), Row( PrintSmall( "print-pdf-options" ), PrintIcon( "print-profile-export" ) ) ) ),
        Group( UiText.PrintGroupSheet,
            1,
            PrintLarge( "print-sheet-size" ),
            Column( Row( PrintSmall( "print-imposition" ), PrintSmall( "print-duplex" ) ),
                Row( PrintSmall( "print-sheet-orientation" ), PrintIcon( "print-sheet-settings" ) ) ) ),
        Group( UiText.PrintGroupRange,
            1,
            Column( Row( PrintSmall( "print-page-range" ), PrintSmall( "print-copies" ) ), Row( PrintSmall( "print-crop-marks" ), PrintIcon( "print-bleed" ) ) ) ),
        Group( UiText.PrintGroupPreview,
            2,
            Column( PrintIcons( "print-view-logical", "print-view-sheet", "print-fit-page" ), PrintIcons( "print-previous-page", "print-next-page", "print-inspector" ) ) ),
        Group( UiText.PrintGroupPreflight,
            3,
            PrintLarge( "print-preflight" ),
            Column( PrintIcons( "print-diagnostics", "print-conversion-report" ), PrintIcons( "print-mark-links", "print-advanced-pdf" ) ) ) );
}
