using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private static ( string Property, string Label, string Name )[] ParagraphFormattingFields =>
    [
        ( CssProperties.FontFamily, FormattingText.FontFamily, "StudioParagraphFont" ),
        ( CssProperties.FontSize, FormattingText.FontSize, "StudioParagraphSize" ),
        ( CssProperties.LineHeight, UiText.LineHeight, "StudioParagraphSpacing" ),
        ( CssProperties.TextAlign, ControlsText.Alignment, "StudioParagraphAlignment" ),
        ( CssProperties.MarginLeft, FormattingText.LeftIndent, "StudioParagraphLeftIndent" ),
        ( CssProperties.MarginRight, FormattingText.RightIndent, "StudioParagraphRightIndent" ),
        ( CssProperties.TextIndent, FormattingText.FirstLineIndent, "StudioParagraphFirstLineIndent" ),
        ( CssProperties.MarginTop, FormattingText.SpaceBefore, "StudioParagraphSpaceBefore" ),
        ( CssProperties.MarginBottom, FormattingText.SpaceAfter, "StudioParagraphSpaceAfter" )
    ];
}
