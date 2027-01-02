using Vipl.BookProof.DocumentNavigation.Mapping;

namespace Vipl.BookProof.DocumentNavigation;

public sealed partial class NavigationMap
{
    /// <summary>
    /// Where the other text shows what a viewport begins with (#738). A passage that both texts have keeps the share of it above the viewport,
    /// whatever its font and its lines. Beside text that only the reader's side has, the other side waits between the neighbours of the gap, and
    /// a replaced passage is passed evenly with its replacement. So the other side never moves against the reader's direction.
    /// </summary>
    public NavigationTarget? MapReading( ReadingPosition reading, BookSide target )
    {
        var location = reading.Location;
        if ( location.Side == target || Comparison is not { Matches.Count: > 0 } || ProjectionOffset( location ) is not { } offset || PassageOf( location ) is not { } passage )
            return Map( location, target );
        ComparedSide side = new( Comparison, location.Side );
        if ( offset == passage.Start && Counterpart( side, passage, target ) is { } counterpart )
        {
            return counterpart with
            {
                SpaceLeft = reading.SpaceLeft
            };
        }

        // Code names the place in the text itself, Design the passage and the share of it above the viewport.
        var place = side.Spread( offset > passage.Start ? offset : passage.Start + reading.Fraction * ( passage.End - passage.Start ) );
        if ( LocationAt( target, ( int ) place, approximate: true, preferPrevious: true ) is not { } shown || PassageOf( shown.Location ) is not { } other )
            return null;
        return shown with
        {
            Share = Math.Clamp( ( place - other.Start ) / Math.Max( 1, other.End - other.Start ), 0, 1 )
        };
    }

    /// <summary>The beginning of the passage that has the same first and last word, or null when there is no single one.</summary>
    private NavigationTarget? Counterpart( ComparedSide side, ( int Start, int End ) passage, BookSide target )
    {
        if ( side.CounterpartOf( side.WordAt( passage.Start ) ) is not { } first || side.CounterpartOf( side.WordAt( passage.End - 1 ) ) is not { } last )
            return null;
        var words = side.Other.Tokens;
        return LocationAt( target, words[ first ].Start ) is { } begins && PassageOf( begins.Location ) is { } other &&
            other.Start == words[ first ].Start && words[ last ].End <= other.End && ( last + 1 == words.Count || words[ last + 1 ].Start >= other.End )
            ? begins
            : null;
    }

    /// <summary>The compared text of the block that holds a location.</summary>
    private ( int Start, int End )? PassageOf( DocumentLocation location ) =>
        ProjectionOffset( location with
        {
            TextOffset = 0
        } ) is { } start && ProjectionOffset( location with
        {
            TextOffset = int.MaxValue
        } ) is { } end ? ( start, end ) : null;
}
