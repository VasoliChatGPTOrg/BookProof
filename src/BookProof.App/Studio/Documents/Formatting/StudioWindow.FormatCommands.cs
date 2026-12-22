using Vipl.BookProof.Formatting.Localization;
using static Vipl.BookProof.Formatting.FormattingMenus;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Button TextColorMenu() => WithCommandMenu( IconCommand( "text-color", FormattingText.TextColor, "text-color" ), TextColors );

    private Button HighlightMenu() => WithCommandMenu( IconCommand( "highlight", FormattingText.Highlight, "highlight" ), Highlights );

    private Button LineSpacingMenu() => WithCommandMenu( IconCommand( "line-spacing", ControlsText.LineSpacing, "line-spacing" ), LineSpacings );

    private StackPanel CharacterColorControls() => Row( TextColorMenu(), HighlightMenu() );

    private StackPanel ParagraphLayoutControls() => Row(
        IconCommand( "align-right", ControlsText.AlignRight, "align-right" ), LineSpacingMenu(), HeadingMenu() );

    private Button HeadingMenu() => WithCommandMenu( IconCommand( "heading", FormattingText.Heading, "heading" ), Headings );
}
