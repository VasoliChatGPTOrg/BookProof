namespace Vipl.BookProof.App.Documents.Guides;

/// <summary>
/// One ink stroke drawn on a Design block: its points as fractions of the block's box, so it keeps its place when the
/// block is laid out at another size. A marker is drawn translucent behind the text; a pen and a pencil over it, the
/// pencil thinner where the pressure was lighter.
/// </summary>
internal readonly record struct InkMark( ImmutableArray<InkPoint> Points, InkTool Tool, IBrush Brush, double Width )
{
    /// <summary>Opacity of a marker, so the text stays readable through it.</summary>
    private const double MarkerOpacity = .4;

    /// <summary>The share of its width a pencil keeps at no pressure.</summary>
    private const double LightestPencil = .35;

    internal static int Draw( DrawingContext context, Size box, IReadOnlyList<InkMark> marks, bool behindText )
    {
        var drawn = 0;
        foreach ( var mark in marks.Where( mark => mark.Tool == InkTool.Marker == behindText && !mark.Points.IsDefaultOrEmpty ) )
        {
            using ( context.PushOpacity( mark.Tool == InkTool.Marker ? MarkerOpacity : 1 ) )
            {
                mark.Draw( context, box );
            }

            drawn ++;
        }

        return drawn;
    }

    private void Draw( DrawingContext context, Size box )
    {
        var ( tool, width ) = ( Tool, Width );

        if ( Points.Length == 1 )
        {
            var radius = Thickness( Points[ 0 ] ) / 2;
            context.DrawEllipse( Brush, null, At( Points[ 0 ] ), radius, radius );
            return;
        }

        for ( var index = 1; index < Points.Length; index ++ )
        {
            context.DrawLine( new Pen( Brush, Thickness( Points[ index ] ), lineCap: PenLineCap.Round ), At( Points[ index - 1 ] ), At( Points[ index ] ) );
        }

        return;

        Point At( InkPoint point ) => new( point.X * box.Width, point.Y * box.Height );
        double Thickness( InkPoint point ) => tool == InkTool.Pencil ? width * ( LightestPencil + ( 1 - LightestPencil ) * point.Pressure ) : width;
    }
}
