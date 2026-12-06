using System.Globalization;

namespace Vipl.BookProof.Core;

/// <summary>How a stroke is drawn: an even pen line, a pencil that follows pressure, or a wide translucent marker.</summary>
public enum InkTool
{
    Pen, Pencil, Marker
}

/// <summary>
/// One sample of a stroke in the box of the block it is anchored to: X and Y are fractions of the block's width and
/// height, so the stroke keeps its place and shape when the text reflows. A value below zero or above one lies in the
/// margin beside or between blocks. Pressure runs from zero to one; a device without pressure reports full pressure.
/// </summary>
public readonly record struct InkPoint( double X, double Y, double Pressure = InkPoint.FullPressure )
{
    public const double FullPressure = 1;
}

/// <summary>
/// A reader's ink stroke (#439). It belongs to the project, never to the book's markup: it is anchored to the source
/// range of one block, whose text is kept as <see cref="Excerpt"/> to find the block again after edits, as bookmarks
/// and annotations do. Width is in device-independent pixels at normal zoom; Color is #RRGGBB.
/// </summary>
public sealed record InkStroke( string Id, InkTool Tool, string Color, double Width, BookSide Side, string Path, int Offset, int Length, string Excerpt, ImmutableArray<InkPoint> Points )
{
    /// <summary>The name of the book the stroke was drawn in; it is shown only while that book is open.</summary>
    public string? Book { get; init; }
}

/// <summary>Creates, finds, erases and maintains ink strokes without touching the book.</summary>
public static class ReadingInk
{
    public const double MinimumWidth = 0.5;
    public const double MaximumWidth = 48;

    /// <summary>How far outside its block a point may lie, as a fraction of the block's size; farther points are pulled in.</summary>
    public const double MarginReach = 1;

    /// <summary>The samples kept for one stroke; a longer stroke keeps evenly spaced samples and its two ends.</summary>
    public const int MaximumPoints = 2048;

    private const int ColorLength = 7;

    /// <summary>
    /// A stroke anchored to the block whose source runs from <paramref name="blockStart"/> to <paramref name="blockEnd"/>.
    /// A single point is a dot. A stroke without points, without a block or with an unusable color or width is refused.
    /// </summary>
    public static InkStroke Create( InkTool tool, string color, double width, BookSide side, string path, string source, int blockStart, int blockEnd, IReadOnlyList<InkPoint> points, string? book )
    {
        var offset = Math.Clamp( Math.Min( blockStart, blockEnd ), 0, source.Length );
        var length = Math.Min( Math.Abs( blockEnd - blockStart ), source.Length - offset );
        if ( length == 0 || points.Count == 0 || !Enum.IsDefined( tool ) || !IsColor( color ) || !double.IsFinite( width ) || points.Any( point => !IsFinite( point ) ) )
        {
            throw new InvalidDataException( ErrorText.DrawOnTextToAddInk );
        }

        return new( Guid.NewGuid().ToString( "N" ),
            tool,
            color.ToUpperInvariant(),
            Math.Clamp( width, MinimumWidth, MaximumWidth ),
            side,
            path,
            offset,
            length,
            source.Substring( offset, length ),
            Sampled( points ) )
        {
            Book = book
        };
    }

    /// <summary>
    /// Where a stroke's block is now, with the same certainty states as bookmarks. A stroke whose block text is gone is
    /// an orphan: it is reported as missing and never drawn over other text.
    /// </summary>
    public static BookmarkPlace Resolve( InkStroke stroke, string? source ) => BookBookmarks.ResolveText( stroke.Offset, stroke.Length, stroke.Excerpt, source );

    /// <summary>The strokes of one resource in one book, in the order they were drawn.</summary>
    public static IEnumerable<InkStroke> In( IEnumerable<InkStroke> strokes, BookSide side, string path, string? book ) =>
        strokes.Where( stroke => stroke.Side == side && stroke.Path == path && ( stroke.Book is null || book is null || stroke.Book == book ) );

    /// <summary>The strokes of a resource whose block is no longer found in its current source.</summary>
    public static ImmutableArray<InkStroke> Orphans( IEnumerable<InkStroke> strokes, BookSide side, string path, string? book, string? source ) =>
        [ .. In( strokes, side, path, book ).Where( stroke => Resolve( stroke, source ).State == BookmarkState.Missing ) ];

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

    /// <summary>The strokes without the one erased; erasing removes a whole stroke, never a part of one.</summary>
    public static ImmutableArray<InkStroke> Erase( ImmutableArray<InkStroke> strokes, string id ) => strokes.RemoveAll( stroke => stroke.Id == id );

    /// <summary>Points the strokes of a renamed resource at its new path.</summary>
    public static ImmutableArray<InkStroke> Rename( ImmutableArray<InkStroke> strokes, BookSide side, string from, string to ) =>
        [ .. strokes.Select( stroke => stroke.Side == side && stroke.Path == from ? stroke with
        {
            Path = to
        } : stroke ) ];

    internal static ImmutableArray<InkStroke> Restore( IEnumerable<InkStroke>? saved ) =>
        [ .. saved?
            .Where( stroke => !string.IsNullOrWhiteSpace( stroke.Id ) && Enum.IsDefined( stroke.Tool ) && Enum.IsDefined( stroke.Side ) && IsColor( stroke.Color ) &&
                              double.IsFinite( stroke.Width ) && stroke.Width is >= MinimumWidth and <= MaximumWidth && !string.IsNullOrWhiteSpace( stroke.Path ) &&
                              stroke is { Offset: >= 0, Length: > 0 } && !string.IsNullOrEmpty( stroke.Excerpt ) &&
                              stroke.Points is { IsDefaultOrEmpty: false, Length: <= MaximumPoints } && stroke.Points.All( IsFinite ) )
            .DistinctBy( stroke => stroke.Id, StringComparer.Ordinal ) ?? [] ];

    internal static long HistoryBytes( ImmutableArray<InkStroke> strokes ) =>
        strokes.Sum( stroke => ( long ) ( stroke.Excerpt.Length + stroke.Path.Length + stroke.Color.Length ) * sizeof( char ) + ( long ) stroke.Points.Length * 3 * sizeof( double ) );

    private static bool IsColor( string? color ) => color is [ '#', _, _, _, _, _, _ ] &&
                                                    int.TryParse( color.AsSpan( 1 ), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _ );

    private static bool IsFinite( InkPoint point ) => double.IsFinite( point.X ) && double.IsFinite( point.Y ) && double.IsFinite( point.Pressure );

    /// <summary>The points within reach of the block and with pressure in range, thinned evenly when there are too many.</summary>
    private static ImmutableArray<InkPoint> Sampled( IReadOnlyList<InkPoint> points )
    {
        if ( points.Count <= MaximumPoints )
            return [ .. points.Select( Kept ) ];
        var last = points.Count - 1;
        return [ .. Enumerable.Range( 0, MaximumPoints ).Select( index => Kept( points[ ( int ) ( ( long ) index * last / ( MaximumPoints - 1 ) ) ] ) ) ];

        static InkPoint Kept( InkPoint point ) => new( Math.Clamp( point.X, - MarginReach, 1 + MarginReach ),
            Math.Clamp( point.Y, - MarginReach, 1 + MarginReach ),
            Math.Clamp( point.Pressure, 0, InkPoint.FullPressure ) );
    }

    /// <summary>The distance from a point to the segment between two points, all in pixels.</summary>
    private static double Distance( ( double X, double Y ) point, ( double X, double Y ) from, ( double X, double Y ) to )
    {
        var ( dx, dy ) = ( to.X - from.X, to.Y - from.Y );
        var squared = dx * dx + dy * dy;
        var along = squared == 0 ? 0 : Math.Clamp( ( ( point.X - from.X ) * dx + ( point.Y - from.Y ) * dy ) / squared, 0, 1 );
        return Math.Sqrt( Math.Pow( point.X - ( from.X + along * dx ), 2 ) + Math.Pow( point.Y - ( from.Y + along * dy ), 2 ) );
    }
}
