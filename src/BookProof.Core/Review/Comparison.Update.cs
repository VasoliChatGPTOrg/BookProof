namespace BookProof.Core;

public static partial class ComparisonEngine
{
    private const int UniqueAnchorTokens = 16;

    /// <summary>Reuse safe outer hunks; ambiguous repeated context falls back to a full diff.</summary>
    public static Comparison Update( Comparison previous, Book before, Book after, CompareOptions options, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var left = TextProjection.Build( before, options, ct );
        var right = TextProjection.Build( after, options, ct );
        ct.ThrowIfCancellationRequested();
        if ( previous.Options != options || previous.Before.Text != left.Text || previous.Changes.Count != previous.TokenHunks.Count )
            return CompareProjected( left, right, options, ct );
        var old = previous.After.Tokens;
        var next = right.Tokens;
        var prefix = 0;
        while ( prefix < old.Count && prefix < next.Count && old[ prefix ].Key == next[ prefix ].Key )
        {
            ct.ThrowIfCancellationRequested();
            prefix ++;
        }
        if ( prefix == old.Count && prefix == next.Count )
            return Build( left, right, options, previous.TokenHunks.ToList(), 0, ct );
        var suffix = 0;
        while ( suffix < old.Count - prefix && suffix < next.Count - prefix && old[ old.Count - 1 - suffix ].Key == next[ next.Count - 1 - suffix ].Key )
        {
            ct.ThrowIfCancellationRequested();
            suffix ++;
        }

        var delta = next.Count - old.Count;
        ( int Before, int After )? start = null, end = null;
        foreach ( var run in previous.Matches.Reverse() )
        {
            var cut = Math.Min( prefix, run.AfterIndex + run.Count );
            if ( cut < run.AfterIndex + UniqueAnchorTokens )
                continue;
            var baseline = run.BeforeIndex + cut - run.AfterIndex;
            if ( Unique( left.Tokens, baseline - UniqueAnchorTokens, UniqueAnchorTokens, ct ) && Unique( next, cut - UniqueAnchorTokens, UniqueAnchorTokens, ct ) )
            {
                start = ( baseline, cut );
                break;
            }
        }
        foreach ( var run in previous.Matches )
        {
            var cut = Math.Max( old.Count - suffix, run.AfterIndex );
            if ( cut + UniqueAnchorTokens > run.AfterIndex + run.Count )
                continue;
            var baseline = run.BeforeIndex + cut - run.AfterIndex;
            if ( Unique( left.Tokens, baseline, UniqueAnchorTokens, ct ) && Unique( next, cut + delta, UniqueAnchorTokens, ct ) )
            {
                end = ( baseline, cut );
                break;
            }
        }
        if ( start is not { } a || end is not { } b || a.Before > b.Before || a.After > b.After )
            return CompareProjected( left, right, options, ct );
        var hunks = previous.TokenHunks.Where( h => h.BeforeIndex + h.BeforeCount <= a.Before && h.AfterIndex + h.AfterCount <= a.After ).ToList();
        hunks.AddRange( DiffRegion( left, right, a.Before, b.Before - a.Before, a.After, b.After + delta - a.After, options, ct ) );
        hunks.AddRange( previous.TokenHunks.Where( h => h.BeforeIndex >= b.Before && h.AfterIndex >= b.After ).Select( h => h with
        {
            AfterIndex = h.AfterIndex + delta
        } ) );
        return Build( left, right, options, hunks, ( b.Before - a.Before ) + ( b.After + delta - a.After ), ct );
    }

    private static bool Unique( IReadOnlyList<TextToken> tokens, int start, int length, CancellationToken ct )
    {
        if ( start < 0 || start + length > tokens.Count )
            return false;
        var matchCount = 0;
    candidateWindows:
        for ( var candidateOffset = 0; candidateOffset + length <= tokens.Count; candidateOffset ++ )
        {
            ct.ThrowIfCancellationRequested();
            for ( var tokenIndex = 0; tokenIndex < length; tokenIndex ++ )
            {
                if ( tokens[ candidateOffset + tokenIndex ].Key != tokens[ start + tokenIndex ].Key )
                    continue candidateWindows;
            }

            if ( ++ matchCount > 1 )
                return false;
        }
        return matchCount == 1;
    }

    public static TextChange? RetainSelection( Comparison previous, TextChange? selected, Comparison current )
    {
        if ( selected is null )
            return null;
        var exact = current.Changes.Where( c => c.Fingerprint == selected.Fingerprint ).ToArray();
        if ( exact.Length == 1 )
            return exact[ 0 ];
        if ( previous.Before.Text != current.Before.Text || previous.Options != current.Options )
            return null;
        var anchors = current.Changes.Where( c => c.BeforeStart == selected.BeforeStart && c.BeforeLength == selected.BeforeLength && c.BeforeText == selected.BeforeText ).ToArray();
        return anchors.Length == 1 ? anchors[ 0 ] : null;
    }
}
