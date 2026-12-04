namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string TextColorPrefix = "text-color:";
    private const string HighlightPrefix = "highlight:";
    private const string LineSpacingPrefix = "line-spacing:";

    /// <summary>The text colors the ribbon and Inspector offer, as CSS colors.</summary>
    private static ( string Value, string Label )[] TextColors =>
    [
        ( "#000000", UiText.ColorBlack ), ( "#8b0000", UiText.ColorDarkRed ), ( "#00008b", UiText.ColorDarkBlue ), ( "#006400", UiText.ColorDarkGreen ), ( "#555555", UiText.ColorGray )
    ];

    /// <summary>The highlight colors offered for selected text; None removes a highlight with a transparent background.</summary>
    private static ( string Value, string Label )[] Highlights =>
    [
        ( "#fff59d", UiText.HighlightYellow ), ( "#c8e6c9", UiText.HighlightGreen ), ( "#bbdefb", UiText.HighlightBlue ), ( "#f8bbd0", UiText.HighlightPink ), ( "transparent", UiText.HighlightNone )
    ];

    /// <summary>The line spacings offered for selected paragraphs, as CSS line-height multipliers.</summary>
    private static ( string Value, string Label )[] LineSpacings => [ ( "1", UiText.LineSpacingSingle ), ( "1.15", "1.15" ), ( "1.5", "1.5" ), ( "2", UiText.LineSpacingDouble ) ];

    private static ( string Header, string Command )[] MenuItems( ( string Value, string Label )[] choices, string prefix ) => [ .. choices.Select( choice => ( choice.Label, prefix + choice.Value ) ) ];

    private Button TextColorMenu() => WithCommandMenu( IconCommand( "text-color", UiText.TextColor, "text-color" ),
        [ .. MenuItems( TextColors, TextColorPrefix ), ( UiText.RibbonDefault, "color-default" ), ( UiText.RibbonCustom, "custom-text-color" ), ( UiText.RibbonRed, "text-color:#ff0000" ) ] );

    private Button HighlightMenu() => WithCommandMenu( IconCommand( "highlight", UiText.Highlight, "highlight" ), [ .. MenuItems( Highlights, HighlightPrefix ), ( UiText.RibbonCustom, "custom-highlight" ) ] );

    private const string PageBreakCommand = "insert-page-break";
    private const string CssPageBreak = "page";

    /// <summary>EPUB 2 reading systems read the older property; both request the same break.</summary>
    private const string CssLegacyPageBreak = "always";

    private Button LineSpacingMenu() => WithCommandMenu( IconCommand( "line-spacing", UiText.LineSpacing, "line-spacing" ), MenuItems( LineSpacings, LineSpacingPrefix ) );

    private StackPanel CharacterColorControls() => Row( TextColorMenu(), HighlightMenu() );

    private StackPanel ParagraphLayoutControls() => Row(
        IconCommand( "align-right", UiText.AlignRight, "align-right" ), LineSpacingMenu(), HeadingMenu() );

    private Button HeadingMenu() => WithCommandMenu( IconCommand( "heading", UiText.Heading, "heading" ),
        [ .. HtmlGrammar.Headings.Select( ( tag, index ) => ( UiText.Format( UiText.HeadingLevel, index + 1 ), ParagraphTagPrefix + tag ) ) ] );

    private void RegisterFormatCommands()
    {
        _commandRouter.RegisterPrefix( TextColorPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.Color, command[ TextColorPrefix.Length .. ] ),
            InlineFormattingUnavailable );
        _commandRouter.RegisterPrefix( HighlightPrefix,
            command => ApplyCharacterStyleAsync( command, CssProperties.BackgroundColor, command[ HighlightPrefix.Length .. ] ),
            InlineFormattingUnavailable );
        _commandRouter.RegisterPrefix( LineSpacingPrefix,
            command => ChangeParagraphsAsync( command,
                ( selection, indices ) => Session.ApplyParagraphPropertiesAsync( selection, indices, new Dictionary<string, string>
                {
                    [ CssProperties.LineHeight ] = command[ LineSpacingPrefix.Length .. ]
                } ),
                UiText.LineSpacingApplied ),
            ParagraphCommandUnavailable );
        // An author-requested layout break is a property of the following paragraph, not a printed page marker.
        _commandRouter.Register( PageBreakCommand,
            () => ChangeParagraphsAsync( PageBreakCommand,
                ( selection, indices ) => Session.ApplyParagraphPropertiesAsync( selection, indices, new Dictionary<string, string>
                {
                    [ CssProperties.BreakBefore ] = CssPageBreak,
                    [ CssProperties.PageBreakBefore ] = CssLegacyPageBreak
                } ),
                UiText.PageBreakInserted ),
            ParagraphCommandUnavailable );
    }
}
