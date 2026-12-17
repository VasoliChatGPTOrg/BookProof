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

public sealed record ReadingPosition( DocumentLocation Location, double Fraction = 0 );
