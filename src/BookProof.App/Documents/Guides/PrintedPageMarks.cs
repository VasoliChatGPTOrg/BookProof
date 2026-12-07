using System.Globalization;

namespace Vipl.BookProof.App.Documents.Guides;

/// <summary>
/// A printed page marker of the book shown in the Design flow: the top-level flow item and the block that hold it, the marker
/// and the length of the block's text. A marker before the item's first text opens the item.
/// </summary>
internal sealed record PrintedPageMark( Control Item, Control Block, PrintedBreak Break, int BlockTextLength, bool OpensItem );

/// <summary>
/// Where a printed page break falls in the flow: the top of its text line and, inside a paragraph, the break position. In reading
/// columns the line spans only its own column (<paramref name="Left"/> to <paramref name="Right"/>), not the whole paper.
/// </summary>
internal readonly record struct PrintedBreakPosition( double Top, double? Column, double LineHeight, double? Left = null, double? Right = null );

/// <summary>Draws the book's printed page breaks as a zigzag or a plain line across the text column, with the page label in the margin.</summary>
internal static class PrintedPageBreakPainter
{
    internal static void Draw( DrawingContext context, Control host, PageBreakDisplay display, IEnumerable<( PrintedBreakPosition Position, string Label )> breaks,
        double columnLeft, double columnRight, IBrush? ink )
    {
        if ( display == PageBreakDisplay.Hidden || ink is null )
            return;
        var amplitude = StudioLayout.Number( "PageBreak.ZigzagAmplitude", host );
        var period = StudioLayout.Number( "PageBreak.ZigzagPeriod", host );
        var labelGap = StudioLayout.Number( "PageBreak.LabelGap", host );
        var labelSize = StudioLayout.Number( "PageBreak.LabelSize", host );
        var pen = new Pen( ink, StudioLayout.Number( "PageBreak.Thickness", host ) );
        var opacity = StudioLayout.Number( "PageBreak.Opacity", host );
        foreach ( var ( ( y, breakColumn, lineHeight, spanLeft, spanRight ), label ) in breaks )
        {
            var left = spanLeft ?? columnLeft;
            var right = spanRight ?? columnRight;
            // The line stays fainter than the text it crosses; the page label in the margin stays readable.
            using ( context.PushOpacity( opacity ) )
            {
                if ( display == PageBreakDisplay.Zigzag )
                {
                    context.DrawGeometry( null, pen, Zigzag( left, right, y, amplitude, period ) );
                }
                else
                {
                    context.DrawLine( pen, new( left, y ), new( right, y ) );
                }

                if ( breakColumn is { } column )
                {
                    context.DrawLine( pen, new( column, y ), new( column, y + lineHeight ) );
                }
            }

            var text = new FormattedText( label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, labelSize, ink );
            context.DrawText( text, new( right + labelGap, y - text.Height / 2 ) );
        }
    }

    /// <summary>A triangle wave across the column whose crests stay within the amplitude around the break line.</summary>
    private static StreamGeometry Zigzag( double left, double right, double y, double amplitude, double period )
    {
        var geometry = new StreamGeometry();
        using var figure = geometry.Open();
        figure.BeginFigure( new( left, y ), false );
        var step = Math.Max( 1, period / 2 );
        var up = true;
        for ( var x = left + step; x < right + step; x += step )
        {
            figure.LineTo( new( Math.Min( x, right ), y + ( up ? - amplitude : amplitude ) ) );
            up = !up;
        }

        figure.EndFigure( false );
        return geometry;
    }
}
