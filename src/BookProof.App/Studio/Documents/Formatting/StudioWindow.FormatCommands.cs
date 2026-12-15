using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string TextColorPrefix = "text-color:";
    private const string HighlightPrefix = "highlight:";
    private const string LineSpacingPrefix = "line-spacing:";

    /// <summary>The text colors the ribbon and Inspector offer, as CSS colors.</summary>
    private static ( string Value, string Label )[] TextColors =>
    [
        ( "#000000", FormattingText.ColorBlack ), ( "#8b0000", FormattingText.ColorDarkRed ), ( "#00008b", FormattingText.ColorDarkBlue ), ( "#006400", FormattingText.ColorDarkGreen ), ( "#555555", FormattingText.ColorGray )
    ];

    /// <summary>The highlight colors offered for selected text; None removes a highlight with a transparent background.</summary>
    private static ( string Value, string Label )[] Highlights =>
    [
        ( "#fff59d", FormattingText.HighlightYellow ), ( "#c8e6c9", FormattingText.HighlightGreen ), ( "#bbdefb", FormattingText.HighlightBlue ), ( "#f8bbd0", FormattingText.HighlightPink ), ( "transparent", FormattingText.HighlightNone )
    ];

    /// <summary>The line spacings offered for selected paragraphs, as CSS line-height multipliers.</summary>
    private static ( string Value, string Label )[] LineSpacings => [ ( "1", FormattingText.LineSpacingSingle ), ( "1.15", "1.15" ), ( "1.5", "1.5" ), ( "2", FormattingText.LineSpacingDouble ) ];

    private static ( string Header, string Command )[] MenuItems( ( string Value, string Label )[] choices, string prefix ) => [ .. choices.Select( choice => ( choice.Label, prefix + choice.Value ) ) ];

    private Button TextColorMenu() => WithCommandMenu( IconCommand( "text-color", FormattingText.TextColor, "text-color" ),
        [ .. MenuItems( TextColors, TextColorPrefix ), ( FormattingText.RibbonDefault, "color-default" ), ( UiText.RibbonCustom, "custom-text-color" ), ( FormattingText.RibbonRed, "text-color:#ff0000" ) ] );

    private Button HighlightMenu() => WithCommandMenu( IconCommand( "highlight", FormattingText.Highlight, "highlight" ), [ .. MenuItems( Highlights, HighlightPrefix ), ( UiText.RibbonCustom, "custom-highlight" ) ] );

    private const string PageBreakCommand = "insert-page-break";
    private const string CssPageBreak = "page";

    /// <summary>EPUB 2 reading systems read the older property; both request the same break.</summary>
    private const string CssLegacyPageBreak = "always";

    private Button LineSpacingMenu() => WithCommandMenu( IconCommand( "line-spacing", FormattingText.LineSpacing, "line-spacing" ), MenuItems( LineSpacings, LineSpacingPrefix ) );

    private StackPanel CharacterColorControls() => Row( TextColorMenu(), HighlightMenu() );

    private StackPanel ParagraphLayoutControls() => Row(
        IconCommand( "align-right", ControlsText.AlignRight, "align-right" ), LineSpacingMenu(), HeadingMenu() );

    private Button HeadingMenu() => WithCommandMenu( IconCommand( "heading", FormattingText.Heading, "heading" ),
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
                FormattingText.LineSpacingApplied ),
            ParagraphCommandUnavailable );
        // An author-requested layout break is a property of the following paragraph, not a printed page marker.
        _commandRouter.Register( PageBreakCommand,
            () => ChangeParagraphsAsync( PageBreakCommand,
                ( selection, indices ) => Session.ApplyParagraphPropertiesAsync( selection, indices, new Dictionary<string, string>
                {
                    [ CssProperties.BreakBefore ] = CssPageBreak,
                    [ CssProperties.PageBreakBefore ] = CssLegacyPageBreak
                } ),
                FormattingText.PageBreakInserted ),
            ParagraphCommandUnavailable );
    }
}
