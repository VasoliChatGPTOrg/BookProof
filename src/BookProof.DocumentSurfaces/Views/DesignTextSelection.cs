using Avalonia.Controls.Documents;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Translates between rendered text positions and XHTML text offsets.</summary>
public static class DesignTextSelection
{
    public static int EditorOffsetAt( SelectableTextBlock display, Point point ) => EditorOffset( display, HitAt( display, point ).TextPosition );

    public static int TextOffsetAt( SelectableTextBlock display, Point point ) => TextOffset( display, HitAt( display, point ).TextPosition );

    /// <summary>The text offset of the character at a point, or of the one nearest to it.</summary>
    public static int CharacterAt( SelectableTextBlock display, Point point ) => TextOffset( display, HitAt( display, point ).CharacterHit.FirstCharacterIndex );

    /// <summary>Whether a point is on the text itself and not beside or below its lines.</summary>
    public static bool IsOnText( SelectableTextBlock display, Point point ) => HitAt( display, point ).IsInside;

    /// <summary>What stands at a point of the display, whose text begins inside its padding.</summary>
    private static TextHitTestResult HitAt( SelectableTextBlock display, Point point ) =>
        display.TextLayout.HitTestPoint( point - new Point( display.Padding.Left, display.Padding.Top ) );

    public static int EditorOffset( SelectableTextBlock display, int offset ) =>
        offset - LineBreaks( display ).TakeWhile( item => item.Display < offset ).Count() * ( Environment.NewLine.Length - 1 );

    public static int TextOffset( SelectableTextBlock display, int offset ) =>
        offset - LineBreaks( display )
            .TakeWhile( position => position.Display < offset )
            .Sum( position => Math.Min( offset - position.Display, Environment.NewLine.Length ) );

    public static int DisplayOffset( SelectableTextBlock display, int offset ) =>
        offset + LineBreaks( display ).TakeWhile( position => position.Text < offset ).Count() * Environment.NewLine.Length;

    /// <summary>
    /// The rendered position of a character. The first character after a line break stands behind the break, where <see cref="DisplayOffset"/> gives the caret
    /// before it.
    /// </summary>
    public static int CharacterOffset( SelectableTextBlock display, int offset )
    {
        var character = Math.Min( offset, Length( display ) );
        return character + LineBreaks( display ).TakeWhile( position => position.Text <= character ).Count() * Environment.NewLine.Length;
    }

    /// <summary>The text offset of the first line that stands whole below a height of the display (#414), or null when its last line ends above it.</summary>
    public static int? LineBelow( SelectableTextBlock display, double height )
    {
        var top = display.Padding.Top;
        foreach ( var line in display.TextLayout.TextLines )
        {
            if ( top >= height - ReadingScreens.Tolerance )
                return TextOffset( display, line.FirstTextSourceIndex );
            top += line.Height;
        }

        return null;
    }

    public static int Length( SelectableTextBlock display ) => display.Inlines?.Text is { } rendered
        ? TextOffset( display, rendered.Length ) : display.Text?.Length ?? 0;

    public static void Select( SelectableTextBlock display, int anchor, int caret )
    {
        display.SelectionStart = DisplayOffset( display, anchor );
        display.SelectionEnd = DisplayOffset( display, caret );
    }

    // A rendered line break uses the platform newline and contributes no XHTML text.
    private static IEnumerable<( int Text, int Display )> LineBreaks( SelectableTextBlock display )
    {
        if ( display.Inlines is not { } inlines )
        {
            yield break;
        }
        var text = 0;
        var breaks = 0;
        foreach ( var inline in inlines )
        {
            switch ( inline )
            {
                case Run { Text: { } value }:
                    text += value.Length;
                    break;
                case LineBreak:
                    yield return ( text, text + breaks );
                    breaks += Environment.NewLine.Length;
                    break;
            }
        }
    }
}
