using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

public enum BookSide
{
    Original, Revision
}

public enum SelectionDirection
{
    None, Forward, Backward
}

/// <summary>A source location, independent of renderer coordinates or wrapped lines.</summary>
public sealed record DocumentLocation( BookSide Side, string Path, string? ElementId = null, int TextOffset = 0 )
{
    public int? SourceOffset { get; init; }
    public int? BlockIndex { get; init; }
}

public sealed record DocumentSelection( DocumentLocation Anchor, DocumentLocation Active )
{
    [ JsonIgnore ]
    public SelectionDirection Direction
    {
        get
        {
            if ( Anchor.Side != Active.Side || Anchor.Path != Active.Path )
                return SelectionDirection.None;
            var comparison = Anchor.SourceOffset is { } a && Active.SourceOffset is { } b ? b.CompareTo( a ) :
                Anchor.BlockIndex is { } first && Active.BlockIndex is { } last && first != last ? last.CompareTo( first ) : Active.TextOffset.CompareTo( Anchor.TextOffset );
            return comparison < 0 ? SelectionDirection.Backward : comparison > 0 ? SelectionDirection.Forward : SelectionDirection.None;
        }
    }
}

/// <summary>What a viewport shows first: a block and the share of it above the viewport.</summary>
public sealed record ReadingPosition( DocumentLocation Location, double Fraction = 0 )
{
    /// <summary>
    /// Whether the reader scrolled reading columns away from the bands they turn through (#434). Then the place is shown at the top of the viewport again, and
    /// otherwise with the whole band that holds it.
    /// </summary>
    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingDefault ) ]
    public bool OffBand { get; init; }

    /// <summary>
    /// The share of the empty space before the block that a viewport still shows above it, when it begins there (#738). A linked pane keeps it. The place of a saved
    /// project begins with its text.
    /// </summary>
    [ JsonIgnore ]
    public double SpaceLeft { get; init; }
}
