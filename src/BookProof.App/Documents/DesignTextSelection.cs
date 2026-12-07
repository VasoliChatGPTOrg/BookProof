using Avalonia.Controls.Documents;

namespace Vipl.BookProof.App.Documents;

/// <summary>Translates between rendered text positions and XHTML text offsets.</summary>
internal static class DesignTextSelection
{
    internal static int EditorOffsetAt( SelectableTextBlock display, Point point )
    {
        var padding = display.Padding;
        var hit = display.TextLayout.HitTestPoint( point - new Point( padding.Left, padding.Top ) );
        return EditorOffset( display, hit.TextPosition );
    }

    internal static int TextOffsetAt( SelectableTextBlock display, Point point )
    {
        var padding = display.Padding;
        return TextOffset( display, display.TextLayout.HitTestPoint( point - new Point( padding.Left, padding.Top ) ).TextPosition );
    }

    internal static int EditorOffset( SelectableTextBlock display, int offset ) =>
        offset - LineBreaks( display ).TakeWhile( item => item.Display < offset ).Count() * ( Environment.NewLine.Length - 1 );

    internal static int TextOffset( SelectableTextBlock display, int offset ) =>
        offset - LineBreaks( display )
            .TakeWhile( position => position.Display < offset )
            .Sum( position => Math.Min( offset - position.Display, Environment.NewLine.Length ) );

    internal static int DisplayOffset( SelectableTextBlock display, int offset ) =>
        offset + LineBreaks( display ).TakeWhile( position => position.Text < offset ).Count() * Environment.NewLine.Length;

    internal static int Length( SelectableTextBlock display ) => display.Inlines?.Text is { } rendered
        ? TextOffset( display, rendered.Length ) : display.Text?.Length ?? 0;

    internal static void Select( SelectableTextBlock display, int anchor, int caret )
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
