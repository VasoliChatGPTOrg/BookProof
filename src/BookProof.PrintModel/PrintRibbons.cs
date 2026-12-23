namespace Vipl.BookProof.PrintModel;

/// <summary>What a print ribbon command does with the project's print profile.</summary>
public enum PrintRibbonAction
{
    /// <summary>Edits its setting in a compact field of the ribbon itself.</summary>
    Edit,

    /// <summary>States one choice of its setting; it is checked while the profile resolves to that choice.</summary>
    Choose,

    /// <summary>Flips its toggle setting; it is checked while the toggle is on.</summary>
    Toggle,

    /// <summary>Reveals its setting in the settings inspector and moves the focus there.</summary>
    Reveal,

    /// <summary>Opens its category in the settings inspector.</summary>
    Open,

    /// <summary>Shows the settings inspector at the category it lists, which follows the open print ribbon.</summary>
    Inspector,

    /// <summary>Works on the whole profile: a preset, a profile file, a new profile, a copy, a size step or a reset.</summary>
    Profile,

    /// <summary>Opens the transform rule editor at its text rules, or with a new text rule added.</summary>
    Rules,

    /// <summary>
    /// Opens a reviewed preparation of the Revision that starts from its category's settings: a preview that changes
    /// nothing, changes accepted one by one and an explicit apply as one undoable step.
    /// </summary>
    Review,

    /// <summary>Changes what the print preview shows, never the profile: its arrangement, surface, scale, guides, place or before and after comparison.</summary>
    Preview,

    /// <summary>Writes or checks the print the preview shows, never the profile or the book: its PDF, its preflight or its report.</summary>
    Output,

    /// <summary>Waits for a part of the application that does not exist yet; it is unavailable and says which part and issue.</summary>
    Unavailable
}

/// <summary>
/// What a print preview command changes in the view of the preview (#446), including the before and after comparison (#591)
/// and the list of what preparing the print changed in the book (#427).
/// </summary>
public enum PrintPreviewCommand
{
    Single, Facing, Multiple, FitPage, ActualSize, Previous, Next, Guides, Pages, Sheets, Compare, Changes
}

/// <summary>What a print output command does with the print (#418, #461), and the dialog of what preparing it changed (#427).</summary>
public enum PrintOutputCommand
{
    ExportPdf, Preflight, Report, Changes
}

/// <summary>What an unavailable print command waits for: sending a print to a printer.</summary>
public enum PrintRibbonPrerequisite
{
    None, Printer
}

/// <summary>How a placed command is drawn: a large command, a labelled small command, an icon or a compact field.</summary>
public enum PrintRibbonSize
{
    Large, Small, Icon, Field
}

/// <summary>The visual groups of the V17 print ribbons; the interface names each one.</summary>
public enum PrintRibbonSection
{
    Profile, PageSetup, Binding, Columns, Preview, Settings, Fonts, Alignment, Spacing, TextFlow, Css, Text, Heuristics, Structure, Transform, Review, Cover,
    Contents, Running, Output, Sheet, Range, Preflight
}

/// <summary>
/// A print ribbon command by its stable ID and owning issue: the setting it edits, states, flips or reveals, the category it
/// opens, or the prerequisite it waits for. The interface adds its title and icon.
/// </summary>
public sealed record PrintRibbonBinding( string Id,
    int Issue,
    PrintRibbonAction Action,
    string? Key = null,
    string? Choice = null,
    PrintSettingCategory? Category = null,
    PrintRibbonPrerequisite Prerequisite = PrintRibbonPrerequisite.None,
    PrintPreviewCommand? Preview = null,
    PrintOutputCommand? Output = null )
{
    /// <summary>The registry setting the command works on, when it works on one.</summary>
    public PrintSettingDefinition? Setting => Key is null ? null : PrintSettingRegistry.Find( Key );

    /// <summary>The inspector category the command leads to: its setting's category, or the category it opens.</summary>
    public PrintSettingCategory? SettingCategory => Setting?.Category ?? Category;

    /// <summary>Whether the command shows a state: a profile toggle or choice, or a state of the preview; stepping through the preview shows none.</summary>
    public bool Checkable => Action is PrintRibbonAction.Toggle or PrintRibbonAction.Choose || Preview is not ( null or PrintPreviewCommand.Previous or PrintPreviewCommand.Next );
}

public readonly record struct PrintRibbonPlacement( string Command, PrintRibbonSize Size );

/// <summary>One visual group: its large commands, then a fixed grid of at most <see cref="PrintRibbons.MaximumRows"/> rows.</summary>
public sealed record PrintRibbonGroupLayout( PrintRibbonSection Section, int Priority, ImmutableArray<PrintRibbonPlacement> Large, ImmutableArray<ImmutableArray<PrintRibbonPlacement>> Rows )
{
    public IEnumerable<PrintRibbonPlacement> Placements => Large.Concat( Rows.SelectMany( row => row ) );
}

/// <summary>The print ribbon of one setting group, which works on that group's categories.</summary>
public sealed record PrintRibbonLayout( PrintSettingGroup Group, ImmutableArray<PrintRibbonGroupLayout> Sections )
{
    public IEnumerable<PrintRibbonPlacement> Placements => Sections.SelectMany( section => section.Placements );

    /// <summary>The categories the ribbon works on, first the one the inspector opens for it.</summary>
    public IEnumerable<PrintSettingCategory> Categories => PrintSettingGroups.Categories( Group );
}

/// <summary>
/// The V17 print ribbons, one for each <see cref="PrintSettingGroup"/> in group order, and the commands they place. Every
/// command that works on a setting names a registry key, so the ribbon edits the same profile values the settings inspector
/// shows. A preview command changes only what the preview shows. A command that would need a part of the application that
/// does not exist yet says that it waits for it.
/// </summary>
public static class PrintRibbons
{
    /// <summary>The rows of a group's command grid below the ribbon's group caption.</summary>
    public const int MaximumRows = 2;

    private const int ProfileIssue = 444, PaperIssue = 445, PreviewIssue = 446, FontIssue = 447, ParagraphIssue = 448, FlowIssue = 449, CssIssue = 450,
        NormalizationIssue = 451, HeuristicsIssue = 452, StructureIssue = 453, TextRulesIssue = 454, CssRulesIssue = 455, HtmlRulesIssue = 456, MoveIssue = 601,
        CoverIssue = 457, ContentsIssue = 458, RunningIssue = 459, NotesIssue = 460, PdfIssue = 461, SheetIssue = 462, MarginsIssue = 416,
        InspectorIssue = 443, OutputIssue = 418, PrintComparisonIssue = 591, CalibrationIssue = 597, PreparedCopyIssue = 427;

    public static ImmutableArray<PrintRibbonBinding> Commands { get; } =
    [
        Profile( "print-profile" ),
        Profile( "print-profile-save" ),
        Profile( "print-profile-new" ),
        Profile( "print-profile-duplicate" ),
        Profile( "print-profile-export" ),
        Reveal( "print-paper", PaperIssue, "paper" ),
        Reveal( "print-margins", MarginsIssue, "margin" ),
        Edit( "print-orientation", ProfileIssue, "orientation" ),
        Open( "print-page-setup", InspectorIssue, PrintSettingCategory.PageSetup ),
        Reveal( "print-sections", StructureIssue, "chapterMark" ),
        Edit( "print-binding-edge", MarginsIssue, "binding" ),
        Edit( "print-gutter", MarginsIssue, "gutter" ),
        Edit( "print-columns", ProfileIssue, "columns" ),
        Edit( "print-column-gap", ProfileIssue, "columnGap" ),
        Shows( "print-view-single", PrintPreviewCommand.Single ),
        Shows( "print-view-facing", PrintPreviewCommand.Facing ),
        Shows( "print-view-multiple", PrintPreviewCommand.Multiple ),
        Shows( "print-fit-page", PrintPreviewCommand.FitPage ),
        Shows( "print-previous-page", PrintPreviewCommand.Previous ),
        Shows( "print-next-page", PrintPreviewCommand.Next ),
        Shows( "print-actual-size", PrintPreviewCommand.ActualSize ),
        Shows( "print-margin-guides", PrintPreviewCommand.Guides ),
        Reveal( "print-page-offsets", MarginsIssue, "oddEven" ),
        new( "print-inspector", InspectorIssue, PrintRibbonAction.Inspector ),
        Edit( "print-font-family", FontIssue, "font" ),
        Edit( "print-font-size", FontIssue, "size" ),
        new( "print-font-grow", FontIssue, PrintRibbonAction.Profile, "size" ),
        new( "print-font-shrink", FontIssue, PrintRibbonAction.Profile, "size" ),
        Open( "print-font-options", FontIssue, PrintSettingCategory.Fonts ),
        Choose( "print-align-left", "align", "left" ),
        Choose( "print-align-center", "align", "center" ),
        Choose( "print-align-right", "align", "right" ),
        Choose( "print-align-justify", "align", "justify" ),
        Edit( "print-first-line-indent", ParagraphIssue, "indent" ),
        Open( "print-paragraph-settings", ParagraphIssue, PrintSettingCategory.Paragraphs ),
        Edit( "print-line-height", ParagraphIssue, "leading" ),
        Edit( "print-space-before", ParagraphIssue, "spaceBefore" ),
        Edit( "print-space-after", ParagraphIssue, "spaceAfter" ),
        Toggle( "print-hyphenation", FlowIssue, "hyphenation" ),
        Toggle( "print-keep-with-next", FlowIssue, "keepNext" ),
        Toggle( "print-keep-together", FlowIssue, "keepTogether" ),
        Toggle( "print-break-long-words", FlowIssue, "longWords" ),
        Reveal( "print-widows-orphans", FlowIssue, "widows" ),
        Reveal( "print-css", CssIssue, "extraCss" ),
        Toggle( "print-source-styles", CssIssue, "sourceCss" ),
        Reveal( "print-filter-styles", CssIssue, "filterFonts" ),
        new( "print-compare", PrintComparisonIssue, PrintRibbonAction.Preview, Preview: PrintPreviewCommand.Compare ),
        Edit( "print-punctuation", NormalizationIssue, "punctuation" ),
        Edit( "print-transliterate", NormalizationIssue, "transliterate" ),
        Reveal( "print-input-encoding", NormalizationIssue, "encoding" ),
        Reviews( "print-normalize-text", NormalizationIssue, PrintSettingCategory.TextNormalization ),
        Reviews( "print-heuristics", HeuristicsIssue, PrintSettingCategory.Heuristics ),
        Toggle( "print-heuristics-enable", HeuristicsIssue, "heuristics" ),
        Toggle( "print-unwrap-lines", HeuristicsIssue, "unwrap" ),
        Toggle( "print-dehyphenate", HeuristicsIssue, "dehyphenate" ),
        Toggle( "print-detect-headings", HeuristicsIssue, "detectHeadings" ),
        ReviewsFrom( "print-detect-chapters", StructureIssue, "chapterXpath" ),
        ReviewsFrom( "print-page-break-rules", StructureIssue, "breakXpath" ),
        Toggle( "print-first-image", StructureIssue, "removeFirstImage" ),
        Toggle( "print-fake-margins", StructureIssue, "fakeMargins" ),
        new( "print-text-rules", TextRulesIssue, PrintRibbonAction.Rules ),
        new( "print-css-rules", CssRulesIssue, PrintRibbonAction.Rules ),
        new( "print-html-rules", HtmlRulesIssue, PrintRibbonAction.Rules ),
        new( "print-move-elements", MoveIssue, PrintRibbonAction.Rules ),
        new( "print-add-rule", TextRulesIssue, PrintRibbonAction.Rules ),
        Open( "print-all-rules", TextRulesIssue, PrintSettingCategory.TransformRules ),
        new( "print-compare-changes", PreparedCopyIssue, PrintRibbonAction.Preview, Preview: PrintPreviewCommand.Changes ),
        Writes( "print-inspect-changes", PreparedCopyIssue, PrintOutputCommand.Changes ),
        Profile( "print-reset-preparation" ),
        Open( "print-diagnostics", PdfIssue, PrintSettingCategory.Diagnostics ),
        Open( "print-cover", CoverIssue, PrintSettingCategory.CoverAndMetadata ),
        Edit( "print-cover-mode", CoverIssue, "coverMode" ),
        Reveal( "print-metadata-overrides", CoverIssue, "metaTitle" ),
        Toggle( "print-metadata-page", CoverIssue, "metaPage" ),
        Open( "print-contents", ContentsIssue, PrintSettingCategory.ContentsAndIndex ),
        Edit( "print-toc-placement", ContentsIssue, "tocPlacement" ),
        Reveal( "print-toc-detection", ContentsIssue, "tocMode" ),
        Toggle( "print-index", NotesIssue, "printIndex" ),
        Edit( "print-header", RunningIssue, "header" ),
        Edit( "print-footer", RunningIssue, "footer" ),
        Reveal( "print-running-templates", RunningIssue, "headerText" ),
        Reveal( "print-page-numbering", RunningIssue, "numberStart" ),
        Reveal( "print-footnotes", NotesIssue, "footnotePlacement" ),
        Waits( "print-document", OutputIssue, PrintRibbonPrerequisite.Printer ),
        Writes( "print-export-pdf", OutputIssue, PrintOutputCommand.ExportPdf ),
        Edit( "print-pdf-format", PdfIssue, "pdfFormat" ),
        Open( "print-pdf-options", PdfIssue, PrintSettingCategory.PdfSettings ),
        Reveal( "print-sheet-size", PaperIssue, "sheetPaper" ),
        Edit( "print-imposition", SheetIssue, "imposition" ),
        Edit( "print-duplex", SheetIssue, "duplex" ),
        Edit( "print-sheet-orientation", SheetIssue, "sheetOrientation" ),
        Open( "print-sheet-settings", SheetIssue, PrintSettingCategory.SheetAndBinding ),
        Edit( "print-page-range", PdfIssue, "range" ),
        Edit( "print-copies", OutputIssue, "copies" ),
        Toggle( "print-crop-marks", SheetIssue, "cropMarks" ),
        Reveal( "print-bleed", SheetIssue, "bleed" ),
        Reveal( "print-printer-offsets", CalibrationIssue, "frontOffsetX" ),
        Shows( "print-view-logical", PrintPreviewCommand.Pages ),
        Shows( "print-view-sheet", PrintPreviewCommand.Sheets ),
        Writes( "print-preflight", PdfIssue, PrintOutputCommand.Preflight ),
        Writes( "print-conversion-report", PdfIssue, PrintOutputCommand.Report ),
        Toggle( "print-mark-links", PdfIssue, "debugLinks" ),
        Open( "print-advanced-pdf", PdfIssue, PrintSettingCategory.PdfSettings )
    ];

    /// <summary>The five print ribbons in header order, each laid out as the V17 reference groups it.</summary>
    public static ImmutableArray<PrintRibbonLayout> Layouts { get; } =
    [
        new( PrintSettingGroup.PageLayout,
            [
                Section( PrintRibbonSection.Profile, 0, [ Large( "print-profile" ) ], [ Icon( "print-profile-save" ), Icon( "print-profile-new" ) ],
                    [ Icon( "print-profile-duplicate" ), Icon( "print-profile-export" ) ] ),
                Section( PrintRibbonSection.PageSetup, 0, [ Large( "print-paper" ), Large( "print-margins" ) ], [ Field( "print-orientation" ), Icon( "print-page-setup" ) ],
                    [ Small( "print-sections" ) ] ),
                Section( PrintRibbonSection.Binding, 1, [], [ Field( "print-binding-edge" ) ], [ Field( "print-gutter" ) ] ),
                Section( PrintRibbonSection.Columns, 1, [], [ Field( "print-columns" ) ], [ Field( "print-column-gap" ) ] ),
                Section( PrintRibbonSection.Preview, 2, [], Icons( "print-view-single", "print-view-facing", "print-view-multiple", "print-fit-page" ),
                    Icons( "print-previous-page", "print-next-page", "print-actual-size", "print-margin-guides" ) ),
                Section( PrintRibbonSection.Settings, 3, [], [ Small( "print-page-offsets" ) ], [ Small( "print-inspector" ) ] )
        ] ),
        new( PrintSettingGroup.Typography,
            [
                Section( PrintRibbonSection.Fonts, 0, [], [ Field( "print-font-family" ), Field( "print-font-size" ) ],
                    [ Icon( "print-font-grow" ), Icon( "print-font-shrink" ), Small( "print-font-options" ) ] ),
                Section( PrintRibbonSection.Alignment, 0, [], Icons( "print-align-left", "print-align-center", "print-align-right", "print-align-justify" ),
                    [ Field( "print-first-line-indent" ), Icon( "print-paragraph-settings" ) ] ),
                Section( PrintRibbonSection.Spacing, 1, [], [ Field( "print-line-height" ), Field( "print-space-before" ) ], [ Field( "print-space-after" ) ] ),
                Section( PrintRibbonSection.TextFlow, 1, [], [ Small( "print-hyphenation" ), Small( "print-keep-with-next" ) ],
                    [ Small( "print-keep-together" ), Icon( "print-break-long-words" ), Icon( "print-widows-orphans" ) ] ),
                Section( PrintRibbonSection.Css, 2, [ Large( "print-css" ) ], [ Small( "print-source-styles" ) ], Icons( "print-filter-styles", "print-css-rules" ) ),
                Section( PrintRibbonSection.Preview, 3, [], Icons( "print-compare", "print-inspector" ), Icons( "print-fit-page", "print-margin-guides" ) )
        ] ),
        new( PrintSettingGroup.Preparation,
            [
                Section( PrintRibbonSection.Text, 0, [], [ Field( "print-punctuation" ), Icon( "print-input-encoding" ) ],
                    [ Field( "print-transliterate" ), Icon( "print-normalize-text" ) ] ),
                Section( PrintRibbonSection.Heuristics, 1, [ Large( "print-heuristics" ) ], [ Small( "print-heuristics-enable" ), Small( "print-unwrap-lines" ) ],
                    [ Small( "print-dehyphenate" ), Small( "print-detect-headings" ) ] ),
                Section( PrintRibbonSection.Structure, 1, [], [ Small( "print-detect-chapters" ), Small( "print-page-break-rules" ) ],
                    Icons( "print-toc-detection", "print-first-image", "print-fake-margins" ) ),
                Section( PrintRibbonSection.Transform,
                    0,
                    [],
                    [ Small( "print-text-rules" ), Small( "print-css-rules" ), Small( "print-html-rules" ) ],
                    [ Small( "print-add-rule" ), Small( "print-move-elements" ), Icon( "print-all-rules" ) ] ),
                Section( PrintRibbonSection.Review, 2, [ Large( "print-compare-changes" ) ], Icons( "print-inspect-changes", "print-reset-preparation" ),
                    Icons( "print-inspector", "print-diagnostics" ) )
        ] ),
        new( PrintSettingGroup.BookMatter,
            [
                Section( PrintRibbonSection.Cover, 0, [ Large( "print-cover" ) ], [ Field( "print-cover-mode" ) ], [ Small( "print-metadata-overrides" ), Icon( "print-metadata-page" ) ] ),
                Section( PrintRibbonSection.Contents, 0, [ Large( "print-contents" ) ], [ Field( "print-toc-placement" ) ], [ Small( "print-toc-detection" ), Icon( "print-index" ) ] ),
                Section( PrintRibbonSection.Running, 1, [], [ Field( "print-header" ), Small( "print-running-templates" ) ],
                    [ Field( "print-footer" ), Icon( "print-page-numbering" ), Icon( "print-footnotes" ) ] ),
                Section( PrintRibbonSection.Preview, 2, [], Icons( "print-previous-page", "print-next-page", "print-fit-page" ), Icons( "print-inspector", "print-compare" ) )
        ] ),
        new( PrintSettingGroup.Output,
            [
                Section( PrintRibbonSection.Output, 0, [ Large( "print-document" ), Large( "print-export-pdf" ) ], [ Field( "print-pdf-format" ) ],
                    [ Small( "print-pdf-options" ), Icon( "print-profile-export" ) ] ),
                Section( PrintRibbonSection.Sheet,
                    1,
                    [ Large( "print-sheet-size" ) ],
                    [ Field( "print-imposition" ), Field( "print-duplex" ) ],
                    [ Field( "print-sheet-orientation" ), Icon( "print-sheet-settings" ), Icon( "print-printer-offsets" ) ] ),
                Section( PrintRibbonSection.Range, 1, [], [ Field( "print-page-range" ), Field( "print-copies" ) ], [ Small( "print-crop-marks" ), Icon( "print-bleed" ) ] ),
                Section( PrintRibbonSection.Preview, 2, [], Icons( "print-view-logical", "print-view-sheet", "print-fit-page" ),
                    Icons( "print-previous-page", "print-next-page", "print-inspector" ) ),
                Section( PrintRibbonSection.Preflight, 3, [ Large( "print-preflight" ) ], Icons( "print-diagnostics", "print-conversion-report" ),
                    Icons( "print-mark-links", "print-advanced-pdf" ) )
        ] )
    ];

    private static readonly Dictionary<string, PrintRibbonBinding> ById = Commands.ToDictionary( command => command.Id, StringComparer.Ordinal );

    public static PrintRibbonBinding? Find( string id ) => ById.GetValueOrDefault( id );

    /// <summary>The ribbon of a setting group.</summary>
    public static PrintRibbonLayout Of( PrintSettingGroup group ) => Layouts.Single( layout => layout.Group == group );

    private static PrintRibbonBinding Profile( string id ) => new( id, ProfileIssue, PrintRibbonAction.Profile );

    private static PrintRibbonBinding Edit( string id, int issue, string key ) => new( id, issue, PrintRibbonAction.Edit, key );

    private static PrintRibbonBinding Reveal( string id, int issue, string key ) => new( id, issue, PrintRibbonAction.Reveal, key );

    private static PrintRibbonBinding Toggle( string id, int issue, string key ) => new( id, issue, PrintRibbonAction.Toggle, key );

    private static PrintRibbonBinding Choose( string id, string key, string choice ) => new( id, ParagraphIssue, PrintRibbonAction.Choose, key, choice );

    private static PrintRibbonBinding Open( string id, int issue, PrintSettingCategory category ) => new( id, issue, PrintRibbonAction.Open, Category: category );

    private static PrintRibbonBinding Reviews( string id, int issue, PrintSettingCategory category ) => new( id, issue, PrintRibbonAction.Review, Category: category );

    /// <summary>A review that starts from its setting, whose category it works on and whose status its tooltip states.</summary>
    private static PrintRibbonBinding ReviewsFrom( string id, int issue, string key ) => new( id, issue, PrintRibbonAction.Review, key );

    private static PrintRibbonBinding Shows( string id, PrintPreviewCommand preview ) => new( id, PreviewIssue, PrintRibbonAction.Preview, Preview: preview );

    private static PrintRibbonBinding Writes( string id, int issue, PrintOutputCommand output ) => new( id, issue, PrintRibbonAction.Output, Output: output );

    private static PrintRibbonBinding Waits( string id, int issue, PrintRibbonPrerequisite prerequisite ) =>
        new( id, issue, PrintRibbonAction.Unavailable, Prerequisite: prerequisite );

    private static PrintRibbonGroupLayout Section( PrintRibbonSection section, int priority, PrintRibbonPlacement[] large, params PrintRibbonPlacement[][] rows ) =>
        new( section, priority, [ .. large ], [ .. rows.Select( row => row.ToImmutableArray() ) ] );

    private static PrintRibbonPlacement Large( string id ) => new( id, PrintRibbonSize.Large );

    private static PrintRibbonPlacement Small( string id ) => new( id, PrintRibbonSize.Small );

    private static PrintRibbonPlacement Icon( string id ) => new( id, PrintRibbonSize.Icon );

    private static PrintRibbonPlacement Field( string id ) => new( id, PrintRibbonSize.Field );

    private static PrintRibbonPlacement[] Icons( params string[] ids ) => [ .. ids.Select( Icon ) ];
}
