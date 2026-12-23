using AngleSharp.Dom;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A stroke with the control that shows its block or picture, and the box around its points as fractions of that block.</summary>
public sealed record PlacedInk( InkStroke Stroke, Control Host, Rect Extent )
{
    /// <summary>
    /// The strokes whose blocks or pictures are in a Design model, with the text typed into it so far. A stroke whose text is gone or has changed is an
    /// orphan and is left out rather than shown over other words.
    /// </summary>
    internal static IEnumerable<PlacedInk> Project( DesignDocument model, IEnumerable<( IElement Element, Control Host )> hosts, IEnumerable<InkStroke> strokes )
    {
        Dictionary<int, Control> starts = [];
        foreach ( var ( element, host ) in hosts )
        {
            if ( model.CurrentSourceRange( element ) is { } range )
            {
                starts.TryAdd( range.Start, host );
            }
        }

        foreach ( var stroke in strokes )
        {
            var place = ReadingInk.Resolve( stroke, model.CurrentSource );
            if ( place.State != BookmarkState.Missing && starts.TryGetValue( place.Offset, out var host ) )
            {
                yield return new( stroke, host, Around( stroke.Points ) );
            }
        }
    }

    internal static Rect Around( IReadOnlyList<InkPoint> points ) => new(
        new Point( points.Min( point => point.X ), points.Min( point => point.Y ) ),
        new Point( points.Max( point => point.X ), points.Max( point => point.Y ) ) );
}
