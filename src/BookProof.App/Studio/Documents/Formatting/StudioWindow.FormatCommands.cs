namespace BookProof.App;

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

    /// <summary>The text color and highlight commands for selected text.</summary>
    private Control CharacterColorControls() => Row(
        WithCommandMenu( IconCommand( "text-color", UiText.TextColor, "text-color" ), MenuItems( TextColors, TextColorPrefix ) ),
        WithCommandMenu( IconCommand( "highlight", UiText.Highlight, "highlight" ), MenuItems( Highlights, HighlightPrefix ) ) );

    /// <summary>The right alignment, line spacing and heading commands for selected paragraphs.</summary>
    private Control ParagraphLayoutControls() => Row(
        IconCommand( "align-right", UiText.AlignRight, "align-right" ),
        WithCommandMenu( IconCommand( "line-spacing", UiText.LineSpacing, "line-spacing" ), MenuItems( LineSpacings, LineSpacingPrefix ) ),
        WithCommandMenu( IconCommand( "heading", UiText.Heading, "heading" ),
            [ .. HtmlGrammar.Headings.Select( ( tag, index ) => ( UiText.Format( UiText.HeadingLevel, index + 1 ), ParagraphTagPrefix + tag ) ) ] ) );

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
    }
}
