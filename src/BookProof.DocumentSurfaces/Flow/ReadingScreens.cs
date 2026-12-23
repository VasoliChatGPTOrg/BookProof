namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A part of the flow that a reader turns to: the offset that shows it from its top, and where its text ends.</summary>
public readonly record struct ReadingPart( double Start, double End );

/// <summary>
/// The screens that a reader turns through (#434). A band of reading columns and a sheet are shown from their top. Where such a part is taller than the
/// viewport, the next screen begins with the line that the lower edge cut and the previous one ends with the line that the upper edge cut, so a turn loses no
/// line and leaves none in two halves.
/// </summary>
/// <param name="parts">The bands or the sheets in reading order; a continuous flow of one column is a single part.</param>
/// <param name="viewport">The height of a screen.</param>
/// <param name="cut">The lines and pictures that a horizontal edge cuts, from the top of the highest one to the bottom of the lowest one.</param>
public sealed class ReadingScreens( IReadOnlyList<ReadingPart> parts, double viewport, Func<double, ( double Top, double Bottom )?> cut )
{
    /// <summary>Places that are nearer than this are the same place after the layout has rounded them.</summary>
    public const double Tolerance = 1;

    /// <summary>The offset of the next screen; null when this one shows the end of the text.</summary>
    public double? After( double offset )
    {
        var edge = offset + viewport;
        var start = parts.Where( part => part.End > edge + Tolerance ).Select( part => ( double? ) part.Start ).FirstOrDefault();
        if ( start is null || start > offset + Tolerance )
            return start;
        return cut( edge ) is var ( top, _ ) && top > offset + Tolerance ? top : edge;
    }

    /// <summary>The offset of the previous screen; null when this one shows the beginning of the text.</summary>
    public double? Before( double offset )
    {
        var earlier = parts.Where( part => part.Start < offset - Tolerance ).ToArray();
        if ( earlier.Length == 0 )
            return null;

        // The text of a sheet can end far above the next one, and the empty paper between them is not a screen of its own.
        var end = Math.Min( offset, earlier[ ^ 1 ].End );
        if ( earlier.Where( part => part.Start >= end - viewport - Tolerance ).Select( part => ( double? ) part.Start ).FirstOrDefault() is { } whole )
            return whole;
        var top = LineEnd( end + viewport - Tolerance, end ) - viewport;
        return Math.Max( earlier[ ^ 1 ].Start, LineEnd( end - Tolerance, top ) );

        // The end of the line that an edge cuts, unless it is beyond the limit, as it is for a picture that is taller than the screen.
        double LineEnd( double limit, double edge ) => cut( edge ) is var ( _, bottom ) && bottom < limit ? bottom : edge;
    }
}
