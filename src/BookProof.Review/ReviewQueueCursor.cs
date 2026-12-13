using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Review;

/// <summary>Retains the visible queue order across a correction or a skipped change, including grouping and active filters.</summary>
public sealed record ReviewQueueCursor( ImmutableArray<string> Following, ImmutableArray<string> Preceding )
{
    public static ReviewQueueCursor Capture( IEnumerable<TextChange> visible, TextChange selected )
    {
        var queue = visible.ToArray();
        var index = Array.FindIndex( queue, change => change.Fingerprint == selected.Fingerprint );
        if ( index < 0 )
            return new( [], [] );
        return new( [ .. queue.Skip( index + 1 ).Select( change => change.Fingerprint ) ],
            [ .. queue.Take( Math.Max( 0, index ) ).Reverse().Select( change => change.Fingerprint ) ] );
    }

    public TextChange? After( IReadOnlyList<TextChange> visible, TextChange? retained )
    {
        var current = visible.ToDictionary( change => change.Fingerprint, StringComparer.Ordinal );
        return Following.Select( current.GetValueOrDefault ).OfType<TextChange>().FirstOrDefault()
            ?? retained
            ?? Preceding.Select( current.GetValueOrDefault ).OfType<TextChange>().FirstOrDefault()
            ?? ( visible is [ .., var last ] ? last : null );
    }
}
