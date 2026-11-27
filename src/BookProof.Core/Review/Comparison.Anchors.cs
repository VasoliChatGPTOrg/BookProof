namespace BookProof.Core;

public static partial class ComparisonEngine
{
    /// <summary>
    /// Regions with up to this many tokens on both sides together are diffed exactly. A larger region is first divided at its
    /// common anchors, so a book-length comparison with many differences takes seconds instead of a quadratic search.
    /// </summary>
    private const int ExactDiffMaximumTokens = 4000;

    /// <summary>A token range of each projection that is diffed as one unit.</summary>
    private readonly record struct TokenRegion( int Before, int BeforeCount, int After, int AfterCount )
    {
        internal int Size => BeforeCount + AfterCount;
    }

    /// <summary>
    /// The hunks of a token region in order. Regions above <see cref="ExactDiffMaximumTokens"/> are split at tokens that occur
    /// exactly once on each side, keeping the longest sequence of such tokens in the same order on both sides (the patience
    /// diff anchors); the parts between anchors are split again or diffed exactly. A region without anchors is diffed exactly.
    /// </summary>
    private static List<TokenHunk> DiffTokens( TextProjection left, TextProjection right, TokenRegion region, CompareOptions options, CancellationToken ct )
    {
        if ( region.Size <= ExactDiffMaximumTokens )
            return DiffRegion( left, right, region.Before, region.BeforeCount, region.After, region.AfterCount, options, ct );
        var hunks = new List<TokenHunk>();
        var pending = new Stack<TokenRegion>();
        pending.Push( region );
        while ( pending.TryPop( out var next ) )
        {
            ct.ThrowIfCancellationRequested();
            var trimmed = WithoutCommonEnds( left.Tokens, right.Tokens, next );
            if ( trimmed.Size == 0 )
                continue;
            if ( trimmed.BeforeCount == 0 || trimmed.AfterCount == 0 )
            {
                hunks.Add( new( trimmed.Before, trimmed.BeforeCount, trimmed.After, trimmed.AfterCount ) );
                continue;
            }

            var anchors = trimmed.Size > ExactDiffMaximumTokens ? CommonOrderAnchors( left.Tokens, right.Tokens, trimmed, ct ) : [];
            if ( anchors.Count == 0 )
            {
                hunks.AddRange( DiffRegion( left, right, trimmed.Before, trimmed.BeforeCount, trimmed.After, trimmed.AfterCount, options, ct ) );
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

    /// <summary>The region without the tokens it starts and ends with on both sides.</summary>
    private static TokenRegion WithoutCommonEnds( IReadOnlyList<TextToken> left, IReadOnlyList<TextToken> right, TokenRegion region )
    {
        var ( before, beforeCount, after, afterCount ) = region;
        while ( beforeCount > 0 && afterCount > 0 && left[ before ].Key == right[ after ].Key )
        {
            before ++;
            after ++;
            beforeCount --;
            afterCount --;
        }

        while ( beforeCount > 0 && afterCount > 0 && left[ before + beforeCount - 1 ].Key == right[ after + afterCount - 1 ].Key )
        {
            beforeCount --;
            afterCount --;
        }

        return new( before, beforeCount, after, afterCount );
    }

    /// <summary>Token pairs that occur exactly once on each side of the region, the longest run of them in the same order on both sides.</summary>
    private static List<( int Before, int After )> CommonOrderAnchors( IReadOnlyList<TextToken> left, IReadOnlyList<TextToken> right, TokenRegion region, CancellationToken ct )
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
    private static Dictionary<string, int> SingleOccurrences( IReadOnlyList<TextToken> tokens, int start, int count, CancellationToken ct )
    {
        var positions = new Dictionary<string, int>( StringComparer.Ordinal );
        var repeated = new HashSet<string>( StringComparer.Ordinal );
        for ( var index = start; index < start + count; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var key = tokens[ index ].Key;
            if ( !repeated.Contains( key ) && !positions.TryAdd( key, index ) )
            {
                positions.Remove( key );
                repeated.Add( key );
            }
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
