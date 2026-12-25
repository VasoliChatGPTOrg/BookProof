using System.Globalization;
using Vipl.BookProof.WorkspaceModel.Localization;

namespace Vipl.BookProof.WorkspaceModel;

/// <summary>How a stroke is drawn: an even pen line, a pencil that follows pressure, or a wide translucent marker.</summary>
public enum InkTool
{
    Pen, Pencil, Marker
}

/// <summary>
/// One sample of a stroke in the box of the block it is anchored to: X and Y are fractions of the block's width and
/// height. A value below zero or above one lies in the margin beside or between blocks. Pressure runs from zero to
/// one; a device without pressure reports full pressure.
/// </summary>
public readonly record struct InkPoint( double X, double Y, double Pressure = InkPoint.FullPressure )
{
    public const double FullPressure = 1;
}

/// <summary>What the horizontal place of a stroke is measured from: the text under it, or the edge of its block when it stands in a margin.</summary>
public enum InkEdge
{
    Text, Left, Right
}

/// <summary>
/// The box of a stroke's block when the stroke was drawn, seen from the character nearest to it: X and Y lead from the
/// box to the baseline of that character, or to the edge of the block for ink in a margin, and Width and Height are the
/// box, all in units of the block's font size. Ink therefore stays with its words when the text wraps or is set in
/// another size.
/// </summary>
public sealed record InkPlace( int TextOffset, InkEdge Edge, double X, double Y, double Width, double Height )
{
    internal bool Valid => TextOffset >= 0 && Enum.IsDefined( Edge ) && double.IsFinite( X ) && double.IsFinite( Y ) &&
                           double.IsFinite( Width ) && double.IsFinite( Height ) && Width > 0 && Height > 0;
}

/// <summary>
/// A reader's ink stroke (#439). It belongs to the project, never to the book's markup: it is anchored to the source
/// range of one block, whose text is kept as <see cref="Excerpt"/> to find the block again after edits, as bookmarks
/// and annotations do. Width is in device-independent pixels at normal zoom; Color is #RRGGBB.
/// </summary>
public sealed record InkStroke( string Id, InkTool Tool, string Color, double Width, BookSide Side, string Path, int Offset, int Length, string Excerpt, ImmutableArray<InkPoint> Points )
    : ISourceMark<InkStroke>
{
    /// <summary>The name of the book the stroke was drawn in; it is shown only while that book is open.</summary>
    public string? Book { get; init; }

    /// <summary>Where the block's box stands in its text; without it the stroke takes the box as it is now, as ink on a picture does.</summary>
    public InkPlace? Place { get; init; }

    /// <summary>A drawing belongs to the words as they stood, so it does not stay on a block whose text was changed (#439).</summary>
    string? ISourceMark<InkStroke>.Current => null;

    public InkStroke At( string path, int offset, int length, string excerpt, string? current = null ) => this with
    {
        Path = path,
        Offset = offset,
        Length = length,
        Excerpt = excerpt
    };
}

/// <summary>Creates, finds, erases and maintains ink strokes without touching the book.</summary>
public static class ReadingInk
{
    public const double MinimumWidth = 0.5;
    public const double MaximumWidth = 48;

    /// <summary>
    /// How far outside its block a point may lie, as a multiple of the block's size; farther points are pulled in. A drawing beside
    /// one short line is many times as high as that line.
    /// </summary>
    public const double MarginReach = 100;

    /// <summary>The samples kept for one stroke; a longer stroke keeps evenly spaced samples and its two ends.</summary>
    public const int MaximumPoints = 2048;

    /// <summary>
    /// A stroke anchored to the block whose source runs from <paramref name="blockStart"/> to <paramref name="blockEnd"/>.
    /// A single point is a dot. A stroke without points, without a block or with an unusable color or width is refused.
    /// </summary>
    public static InkStroke Create( InkTool tool, string color, double width, BookSide side, string path, string source, int blockStart, int blockEnd, IReadOnlyList<InkPoint> points, string? book, InkPlace? place = null )
    {
        var offset = Math.Clamp( Math.Min( blockStart, blockEnd ), 0, source.Length );
        var length = Math.Min( Math.Abs( blockEnd - blockStart ), source.Length - offset );
        if ( length == 0 || points.Count == 0 || !Enum.IsDefined( tool ) || !IsColor( color ) || !double.IsFinite( width ) || points.Any( point => !IsFinite( point ) ) || place is { Valid: false } )
        {
            throw new InvalidDataException( WorkspaceModelErrors.DrawOnTextToAddInk );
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
            Book = book,
            Place = place
        };
    }

    /// <summary>
    /// Where a stroke's block is now, with the same certainty states as bookmarks. A stroke whose block text is gone is
    /// an orphan: it is reported as missing and never drawn over other text.
    /// </summary>
    public static BookmarkPlace Resolve( InkStroke stroke, string? source ) => BookmarkPlace.ResolveText( stroke.Offset, stroke.Length, stroke.Excerpt, source );

    /// <summary>The strokes of one resource in one book, in the order they were drawn.</summary>
    public static IEnumerable<InkStroke> In( IEnumerable<InkStroke> strokes, BookSide side, string path, string? book ) =>
        strokes.Where( stroke => stroke.Side == side && stroke.Path == path && ( stroke.Book is null || book is null || stroke.Book == book ) );

    /// <summary>The strokes of a resource whose block is no longer found in its current source.</summary>
    public static ImmutableArray<InkStroke> Orphans( IEnumerable<InkStroke> strokes, BookSide side, string path, string? book, string? source ) =>
        [ .. In( strokes, side, path, book ).Where( stroke => Resolve( stroke, source ).State == BookmarkState.Missing ) ];

    /// <summary>The strokes without the one erased; erasing removes a whole stroke, never a part of one.</summary>
    public static ImmutableArray<InkStroke> Erase( ImmutableArray<InkStroke> strokes, string id ) => strokes.RemoveAll( stroke => stroke.Id == id );

    internal static ImmutableArray<InkStroke> Restore( IEnumerable<InkStroke>? saved ) =>
        [ .. saved?
            .Where( stroke => !string.IsNullOrWhiteSpace( stroke.Id ) && Enum.IsDefined( stroke.Tool ) && Enum.IsDefined( stroke.Side ) && IsColor( stroke.Color ) &&
                              double.IsFinite( stroke.Width ) && stroke.Width is >= MinimumWidth and <= MaximumWidth && !string.IsNullOrWhiteSpace( stroke.Path ) &&
                              stroke is { Offset: >= 0, Length: > 0 } && !string.IsNullOrEmpty( stroke.Excerpt ) &&
                              stroke is { Points: { IsDefaultOrEmpty: false, Length: <= MaximumPoints }, Place: null or { Valid: true } } && stroke.Points.All( IsFinite ) )
            .DistinctBy( stroke => stroke.Id, StringComparer.Ordinal ) ?? [] ];

    public static long HistoryBytes( ImmutableArray<InkStroke> strokes ) =>
        strokes.Sum( stroke => ( long ) ( stroke.Excerpt.Length + stroke.Path.Length + stroke.Color.Length ) * sizeof( char ) + ( long ) stroke.Points.Length * 3 * sizeof( double ) );

    public static bool IsColor( string? color ) => color is [ '#', _, _, _, _, _, _ ] &&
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
}
