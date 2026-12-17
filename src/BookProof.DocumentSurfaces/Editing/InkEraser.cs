namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Maps normalized stroke points to the current block geometry for eraser hit testing.</summary>
public static class InkEraser
{
    /// <summary>
    /// Whether a point of a block that is <paramref name="blockWidth"/> by <paramref name="blockHeight"/> pixels touches
    /// the stroke: it lies within <paramref name="tolerance"/> pixels of the drawn line, counting half the line's width.
    /// </summary>
    public static bool Hits( InkStroke stroke, InkPoint at, double blockWidth, double blockHeight, double tolerance )
    {
        var reach = tolerance + stroke.Width / 2;
        var target = Pixels( at );
        var previous = Pixels( stroke.Points[ 0 ] );
        if ( Distance( target, previous, previous ) <= reach )
            return true;
        foreach ( var point in stroke.Points.Skip( 1 ) )
        {
            var next = Pixels( point );
            if ( Distance( target, previous, next ) <= reach )
                return true;
            previous = next;
        }

        return false;
        ( double X, double Y ) Pixels( InkPoint point ) => ( point.X * blockWidth, point.Y * blockHeight );
    }

    /// <summary>The stroke an eraser at a point of a block removes: the one drawn last among those it touches, or null.</summary>
    public static InkStroke? Hit( IEnumerable<InkStroke> blockStrokes, InkPoint at, double blockWidth, double blockHeight, double tolerance ) =>
        blockStrokes.LastOrDefault( stroke => Hits( stroke, at, blockWidth, blockHeight, tolerance ) );

    /// <summary>The distance from a point to the segment between two points, all in pixels.</summary>
    private static double Distance( ( double X, double Y ) point, ( double X, double Y ) from, ( double X, double Y ) to )
    {
        var ( dx, dy ) = ( to.X - from.X, to.Y - from.Y );
        var squared = dx * dx + dy * dy;
        var along = squared == 0 ? 0 : Math.Clamp( ( ( point.X - from.X ) * dx + ( point.Y - from.Y ) * dy ) / squared, 0, 1 );
        return Math.Sqrt( Math.Pow( point.X - ( from.X + along * dx ), 2 ) + Math.Pow( point.Y - ( from.Y + along * dy ), 2 ) );
    }
}
