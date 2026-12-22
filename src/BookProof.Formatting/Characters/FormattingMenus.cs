namespace Vipl.BookProof.Formatting;

/// <summary>The values that the color, highlight, line spacing and heading menus offer, each with the command that applies it.</summary>
public static class FormattingMenus
{
    public const string TextColorPrefix = "text-color:";
    public const string HighlightPrefix = "highlight:";

    public static ( string Header, string Command )[] TextColors =>
    [
        ( FormattingText.ColorBlack, TextColorPrefix + "#000000" ),
        ( FormattingText.ColorDarkRed, TextColorPrefix + "#8b0000" ),
        ( FormattingText.ColorDarkBlue, TextColorPrefix + "#00008b" ),
        ( FormattingText.ColorDarkGreen, TextColorPrefix + "#006400" ),
        ( FormattingText.ColorGray, TextColorPrefix + "#555555" ),
        ( FormattingText.RibbonDefault, CharacterFormatting.DefaultTextColor ),
        ( FormattingText.RibbonCustom, CharacterFormatting.CustomTextColor ),
        ( FormattingText.RibbonRed, TextColorPrefix + "#ff0000" )
    ];

    /// <summary>None removes a highlight with a transparent background.</summary>
    public static ( string Header, string Command )[] Highlights =>
    [
        ( FormattingText.HighlightYellow, HighlightPrefix + "#fff59d" ),
        ( FormattingText.HighlightGreen, HighlightPrefix + "#c8e6c9" ),
        ( FormattingText.HighlightBlue, HighlightPrefix + "#bbdefb" ),
        ( FormattingText.HighlightPink, HighlightPrefix + "#f8bbd0" ),
        ( FormattingText.HighlightNone, HighlightPrefix + "transparent" ),
        ( FormattingText.RibbonCustom, CharacterFormatting.CustomHighlight )
    ];

    /// <summary>CSS line-height multipliers for the selected paragraphs.</summary>
    public static ( string Header, string Command )[] LineSpacings =>
    [
        ( FormattingText.LineSpacingSingle, ParagraphPropertyWorkflows.LineSpacingPrefix + "1" ),
        ( "1.15", ParagraphPropertyWorkflows.LineSpacingPrefix + "1.15" ),
        ( "1.5", ParagraphPropertyWorkflows.LineSpacingPrefix + "1.5" ),
        ( FormattingText.LineSpacingDouble, ParagraphPropertyWorkflows.LineSpacingPrefix + "2" )
    ];

    public static ( string Header, string Command )[] Headings =>
        [ .. HtmlGrammar.Headings.Select( ( tag, index ) => ( ControlsText.Format( FormattingText.HeadingLevel, index + 1 ), ParagraphPropertyWorkflows.TagPrefix + tag ) ) ];
}
