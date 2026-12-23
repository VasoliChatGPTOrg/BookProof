using DiffPlex;

namespace Vipl.BookProof.TextComparison;

/// <summary>A range of each of two token sequences that is diffed as one unit.</summary>
internal readonly record struct TokenRegion( int Before, int BeforeCount, int After, int AfterCount )
{
    internal int Size => BeforeCount + AfterCount;

    /// <summary>The region as one hunk: all its earlier tokens give way to all its later ones.</summary>
    internal TokenHunk Replaced => new( Before, BeforeCount, After, AfterCount );

    internal static TokenRegion Whole( int beforeCount, int afterCount ) => new( 0, beforeCount, 0, afterCount );
}

/// <summary>
/// Diffs two token sequences by their keys. Regions with up to <see cref="ExactDiffMaximumTokens"/> tokens on both sides together
/// are diffed exactly. A larger region is first divided at its common anchors, so a book-length comparison with many differences
/// takes seconds instead of a quadratic search. What has no anchor and differs too much for an exact diff was replaced.
/// </summary>
internal static class AnchoredTokenDiff
{
    private const int ExactDiffMaximumTokens = 4000;

    /// <summary>The time of an exact diff grows with the square of the tokens it removes and adds. This many take less than a second.</summary>
    private const int ExactDiffMaximumEdits = 10_000;

    /// <summary>
    /// The hunks of a token region in order. Regions above <see cref="ExactDiffMaximumTokens"/> are split at tokens that occur
    /// exactly once on each side, keeping the longest sequence of such tokens in the same order on both sides (the patience
    /// diff anchors); the parts between anchors are split again or diffed exactly. A region without anchors is diffed exactly
    /// when <see cref="EndsSoon"/> allows it and is one hunk otherwise.
    /// </summary>
    /// <param name="left">The keys of the earlier token sequence.</param>
    /// <param name="right">The keys of the later token sequence.</param>
    /// <param name="region">The ranges of both sequences to diff.</param>
    /// <param name="exact">Diffs a region exactly; it receives regions with tokens on both sides.</param>
    /// <param name="ct">Cancels the diff; it is checked for every region.</param>
    internal static List<TokenHunk> Hunks( IReadOnlyList<string> left, IReadOnlyList<string> right, TokenRegion region,
        Func<TokenRegion, IEnumerable<TokenHunk>> exact, CancellationToken ct )
    {
        if ( region.Size <= ExactDiffMaximumTokens )
            return [ .. exact( region ) ];
        var hunks = new List<TokenHunk>();
        var pending = new Stack<TokenRegion>();
        pending.Push( region );
        while ( pending.TryPop( out var next ) )
        {
            ct.ThrowIfCancellationRequested();
            var trimmed = WithoutCommonEnds( left, right, next );
            if ( trimmed.Size == 0 )
                continue;
            if ( trimmed.BeforeCount == 0 || trimmed.AfterCount == 0 )
            {
                hunks.Add( trimmed.Replaced );
                continue;
            }

            var anchors = trimmed.Size > ExactDiffMaximumTokens ? CommonOrderAnchors( left, right, trimmed, ct ) : [];
            if ( anchors.Count == 0 )
            {
                hunks.AddRange( EndsSoon( left, right, trimmed, ct ) ? exact( trimmed ) : [ trimmed.Replaced ] );
                continue;
            }

            // Pushed in reverse, the regions between anchors are taken from the stack, and their hunks appended, in book order.
            foreach ( var gap in RegionsBetween( trimmed, anchors ).Reverse() )
            {
                pending.Push( gap );
            }
        }

        return hunks;
    }

    /// <summary>
    /// Whether an exact diff of the region ends soon: the region is small, or at most <see cref="ExactDiffMaximumEdits"/> of its
    /// tokens are removed and added. The greedy search of Myers counts them; it keeps no path, and a cancellation stops it.
    /// </summary>
    internal static bool EndsSoon( IReadOnlyList<string> left, IReadOnlyList<string> right, TokenRegion region, CancellationToken ct )
    {
        if ( region.Size <= ExactDiffMaximumTokens )
            return true;
        if ( Math.Abs( region.BeforeCount - region.AfterCount ) > ExactDiffMaximumEdits )
            return false;
        // How far into the earlier tokens a path with the counted edits comes on each diagonal. A diagonal is the lead over the later tokens.
        var furthest = new int[ 2 * ExactDiffMaximumEdits + 3 ];
        for ( var edits = 0; edits <= ExactDiffMaximumEdits; edits ++ )
        {
            ct.ThrowIfCancellationRequested();
            for ( var diagonal = - edits; diagonal <= edits; diagonal += 2 )
            {
                var slot = ExactDiffMaximumEdits + 1 + diagonal;
                var adds = diagonal == - edits || diagonal != edits && furthest[ slot - 1 ] < furthest[ slot + 1 ];
                var before = adds ? furthest[ slot + 1 ] : furthest[ slot - 1 ] + 1;
                var after = before - diagonal;
                while ( before < region.BeforeCount && after < region.AfterCount && left[ region.Before + before ] == right[ region.After + after ] )
                {
                    before ++;
                    after ++;
                }

                if ( before >= region.BeforeCount && after >= region.AfterCount )
                    return true;
                furthest[ slot ] = before;
            }
        }

        return false;
    }

    /// <summary>The exact (Myers) diff of a region of two key sequences, for keys without line breaks.</summary>
    internal static IEnumerable<TokenHunk> ExactKeys( IReadOnlyList<string> left, IReadOnlyList<string> right, TokenRegion region )
    {
        if ( region.BeforeCount == 0 || region.AfterCount == 0 )
            return region.Size == 0 ? [] : [ region.Replaced ];
        var diff = new Differ().CreateCustomDiffs( Joined( left, region.Before, region.BeforeCount ), Joined( right, region.After, region.AfterCount ), false, text => text.Split( '\n' ) );
        return diff.DiffBlocks.Select( block => new TokenHunk( region.Before + block.DeleteStartA, block.DeleteCountA, region.After + block.InsertStartB, block.InsertCountB ) );
        string Joined( IReadOnlyList<string> keys, int start, int count ) => string.Join( '\n', Enumerable.Range( start, count ).Select( index => keys[ index ] ) );
    }

    /// <summary>The token pairs that the hunks leave equal, as runs in order.</summary>
    internal static IEnumerable<TokenMatchRun> MatchedRuns( IReadOnlyList<TokenHunk> hunks, int beforeCount )
    {
        var before = 0;
        var after = 0;
        foreach ( var hunk in hunks )
        {
            if ( hunk.BeforeIndex > before )
            {
                yield return new( before, after, hunk.BeforeIndex - before );
            }
            before = hunk.BeforeIndex + hunk.BeforeCount;
            after = hunk.AfterIndex + hunk.AfterCount;
        }

        if ( before < beforeCount )
        {
            yield return new( before, after, beforeCount - before );
        }
    }

    /// <summary>The region without the tokens it starts and ends with on both sides.</summary>
    private static TokenRegion WithoutCommonEnds( IReadOnlyList<string> left, IReadOnlyList<string> right, TokenRegion region )
    {
        var ( before, beforeCount, after, afterCount ) = region;
        while ( beforeCount > 0 && afterCount > 0 && left[ before ] == right[ after ] )
        {
            before ++;
            after ++;
            beforeCount --;
            afterCount --;
        }

        while ( beforeCount > 0 && afterCount > 0 && left[ before + beforeCount - 1 ] == right[ after + afterCount - 1 ] )
        {
            beforeCount --;
            afterCount --;
        }

        return new( before, beforeCount, after, afterCount );
    }

    /// <summary>Token pairs that occur exactly once on each side of the region, the longest run of them in the same order on both sides.</summary>
    private static List<( int Before, int After )> CommonOrderAnchors( IReadOnlyList<string> left, IReadOnlyList<string> right, TokenRegion region, CancellationToken ct )
    {
        var beforeOnce = SingleOccurrences( left, region.Before, region.BeforeCount, ct );
        var afterOnce = SingleOccurrences( right, region.After, region.AfterCount, ct );
        List<( int Before, int After )> candidates = [ .. beforeOnce
            .Where( pair => afterOnce.ContainsKey( pair.Key ) )
            .Select( pair => ( pair.Value, afterOnce[ pair.Key ] ) )
            .OrderBy( pair => pair.Value ) ];
        return LongestIncreasingAfterOrder( candidates );
    }

    /// <summary>The position of every token key that occurs exactly once in the range.</summary>
    private static Dictionary<string, int> SingleOccurrences( IReadOnlyList<string> keys, int start, int count, CancellationToken ct )
    {
        var positions = new Dictionary<string, int>( StringComparer.Ordinal );
        var repeated = new HashSet<string>( StringComparer.Ordinal );
        for ( var index = start; index < start + count; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var key = keys[ index ];
            if ( repeated.Contains( key ) || positions.TryAdd( key, index ) )
                continue;
            positions.Remove( key );
            repeated.Add( key );
        }

        return positions;
    }

    /// <summary>The longest subsequence of pairs, already ordered by their Before position, whose After positions also increase.</summary>
    private static List<( int Before, int After )> LongestIncreasingAfterOrder( List<( int Before, int After )> pairs )
    {
        List<int> tailAfter = [];
        List<int> tailPair = [];
        var previous = new int[ pairs.Count ];
        for ( var index = 0; index < pairs.Count; index ++ )
        {
            var length = tailAfter.BinarySearch( pairs[ index ].After );
            length = length < 0 ? ~ length : length;
            previous[ index ] = length > 0 ? tailPair[ length - 1 ] : - 1;
            if ( length == tailAfter.Count )
            {
                tailAfter.Add( pairs[ index ].After );
                tailPair.Add( index );
            }
            else
            {
                tailAfter[ length ] = pairs[ index ].After;
                tailPair[ length ] = index;
            }
        }

        List<( int Before, int After )> run = [];
        for ( var index = tailPair.Count > 0 ? tailPair[ ^ 1 ] : - 1; index >= 0; index = previous[ index ] )
        {
            run.Add( pairs[ index ] );
        }

        run.Reverse();
        return run;
    }

    /// <summary>The regions before, between and after the anchors, each of which may be empty.</summary>
    private static IEnumerable<TokenRegion> RegionsBetween( TokenRegion region, List<( int Before, int After )> anchors )
    {
        var before = region.Before;
        var after = region.After;
        foreach ( var anchor in anchors )
        {
            yield return new( before, anchor.Before - before, after, anchor.After - after );
            before = anchor.Before + 1;
            after = anchor.After + 1;
        }

        yield return new( before, region.Before + region.BeforeCount - before, after, region.After + region.AfterCount - after );
    }
}

public static partial class ComparisonEngine
{
    /// <summary>Matched token runs for independent readers aligning a second text projection.</summary>
    public static IEnumerable<TokenMatchRun> MatchedKeys( IReadOnlyList<string> before, IReadOnlyList<string> after, CancellationToken ct )
    {
        var hunks = AnchoredTokenDiff.Hunks( before, after, TokenRegion.Whole( before.Count, after.Count ),
            region => AnchoredTokenDiff.ExactKeys( before, after, region ), ct );
        return AnchoredTokenDiff.MatchedRuns( hunks, before.Count );
    }
}
