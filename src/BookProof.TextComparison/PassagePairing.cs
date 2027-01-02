namespace Vipl.BookProof.TextComparison;

/// <summary>
/// A diff of words matches equal words wherever they keep their order, so a passage that was replaced by another one still holds on to its
/// "the" and "of". Such matches align nothing and show one replaced passage as many small differences. They are given up here.
/// </summary>
internal static class PassagePairing
{
    /// <summary>
    /// The share of the shorter passage that two passages have in common when they belong together. Measured with 2,000 passages of documentation
    /// and licenses: 95 of 100 unrelated pairs have less, and 99 of 100 passages with half of their words replaced have more.
    /// </summary>
    private const double RelatedShare = .2;

    /// <summary>This many equal words in a row are not chance: 99 of 100 unrelated pairs have at most five.</summary>
    private const int ChanceRunTokens = 8;

    /// <summary>Headings and short lines have too few words for a measure. Their words stay compared one by one.</summary>
    private const int ShortPassageTokens = 8;

    /// <summary>Longer words are rarer, but from here on their length says no more about it.</summary>
    private const int LongestWeighedWord = 12;

    /// <summary>The matched words of one passage of each text, in order.</summary>
    private sealed record Pair( int Before, int After, int BeforeStart )
    {
        internal List<TokenMatchRun> Runs { get; } = [];
    }

    /// <summary>The hunks without matches between unrelated passages. It is the same list when there are none.</summary>
    internal static List<TokenHunk> KeepRelated( TextProjection before, TextProjection after, List<TokenHunk> hunks, CancellationToken ct )
    {
        if ( hunks.Count == 0 )
            return hunks;
        Range[] passagesBefore = Passages( before ), passagesAfter = Passages( after );
        var pairs = Pairs( AnchoredTokenDiff.MatchedRuns( hunks, before.Tokens.Count ), passagesBefore, passagesAfter );
        var related = pairs.Where( Related ).ToList();
        if ( related.Count == pairs.Count )
            return hunks;
        var compared = hunks.ToHashSet();
        return [ .. Between( related.SelectMany( pair => pair.Runs ), 0, before.Tokens.Count, 0, after.Tokens.Count )
            .SelectMany( gap => compared.Contains( gap ) ? [ gap ] : WithoutEqualPassages( gap ) ) ];

        bool Related( Pair pair )
        {
            ct.ThrowIfCancellationRequested();
            return pair.Runs.Any( run => run.Count >= ChanceRunTokens ) ||
                ShareWords( pair, Slice( before.Tokens, passagesBefore[ pair.Before ] ), Slice( after.Tokens, passagesAfter[ pair.After ] ) );
        }

        // The words given up had crowded out what is equal between two replaced passages, such as the heading "Notes".
        IEnumerable<TokenHunk> WithoutEqualPassages( TokenHunk gap )
        {
            Range[] left = Inside( passagesBefore, gap.BeforeIndex, gap.BeforeCount ), right = Inside( passagesAfter, gap.AfterIndex, gap.AfterCount );
            var equal = ComparisonEngine.MatchedKeys( [ .. left.Select( passage => Text( before, passage ) ) ], [ .. right.Select( passage => Text( after, passage ) ) ], ct )
                .SelectMany( run => Enumerable.Range( 0, run.Count ).Select( index => ( Before: left[ run.BeforeIndex + index ], After: right[ run.AfterIndex + index ] ) ) )
                .Select( pair => new TokenMatchRun( pair.Before.Start.Value, pair.After.Start.Value, pair.Before.End.Value - pair.Before.Start.Value ) );
            return Between( equal, gap.BeforeIndex, gap.BeforeIndex + gap.BeforeCount, gap.AfterIndex, gap.AfterIndex + gap.AfterCount );
        }
    }

    /// <summary>The tokens of every block of the text. Loose text belongs to the block before it.</summary>
    private static Range[] Passages( TextProjection projection )
    {
        var starts = new List<int> { 0 };
        var token = 0;
        foreach ( var block in projection.Blocks )
        {
            while ( token < projection.Tokens.Count && projection.Tokens[ token ].Start < block.Start )
            {
                token ++;
            }

            if ( token > starts[ ^ 1 ] && token < projection.Tokens.Count )
            {
                starts.Add( token );
            }
        }

        return [ .. starts.Select( ( start, index ) => start .. ( index + 1 < starts.Count ? starts[ index + 1 ] : projection.Tokens.Count ) ) ];
    }

    /// <summary>The matches divided at the ends of the passages of both texts.</summary>
    private static List<Pair> Pairs( IEnumerable<TokenMatchRun> runs, Range[] passagesBefore, Range[] passagesAfter )
    {
        var pairs = new List<Pair>();
        var left = 0;
        var right = 0;
        foreach ( var run in runs )
        {
            for ( var matched = 0; matched < run.Count; )
            {
                int before = run.BeforeIndex + matched, after = run.AfterIndex + matched;
                while ( passagesBefore[ left ].End.Value <= before )
                {
                    left ++;
                }

                while ( passagesAfter[ right ].End.Value <= after )
                {
                    right ++;
                }

                var count = Math.Min( run.Count - matched, Math.Min( passagesBefore[ left ].End.Value - before, passagesAfter[ right ].End.Value - after ) );
                if ( pairs is not [ .., var last ] || last.Before != left || last.After != right )
                {
                    pairs.Add( last = new( left, right, passagesBefore[ left ].Start.Value ) );
                }

                last.Runs.Add( new( before, after, count ) );
                matched += count;
            }
        }

        return pairs;
    }

    /// <summary>The passages that lie in the range with all their words.</summary>
    private static Range[] Inside( Range[] passages, int start, int count ) =>
        [ .. passages.Where( passage => passage.Start.Value >= start && passage.End.Value <= start + count && passage.End.Value > passage.Start.Value ) ];

    /// <summary>The words of a passage as one key, without line ends as MatchedKeys requires.</summary>
    private static string Text( TextProjection projection, Range passage ) =>
        string.Join( ' ', Slice( projection.Tokens, passage ).Select( token => token.Key ) ).Replace( '\n', ' ' );

    private static TextToken[] Slice( IReadOnlyList<TextToken> tokens, Range range )
    {
        var ( start, count ) = range.GetOffsetAndLength( tokens.Count );
        return [ .. tokens.Skip( start ).Take( count ) ];
    }

    private static bool ShareWords( Pair pair, TextToken[] before, TextToken[] after )
    {
        if ( Math.Max( before.Length, after.Length ) < ShortPassageTokens )
            return true;
        Dictionary<string, int> countsBefore = Counts( before ), countsAfter = Counts( after );
        var shorter = Math.Min( before.Sum( Weight ), after.Sum( Weight ) );
        var start = pair.BeforeStart;
        var matched = pair.Runs.Sum( run => before.Skip( run.BeforeIndex - start ).Take( run.Count ).Sum( Weight ) );
        return matched >= RelatedShare * shorter;

        static Dictionary<string, int> Counts( TextToken[] tokens ) => tokens.CountBy( token => token.Key, StringComparer.Ordinal ).ToDictionary( StringComparer.Ordinal );

        // A word says more about its passage when it is long and when the passages do not repeat it.
        double Weight( TextToken token ) => char.IsLetterOrDigit( token.Key, 0 )
            ? Math.Min( token.Key.Length, LongestWeighedWord ) / Math.Sqrt( Math.Max( countsBefore.GetValueOrDefault( token.Key ), countsAfter.GetValueOrDefault( token.Key ) ) )
            : 0;
    }

    /// <summary>What lies before, between and after the matches within a range of each text.</summary>
    private static IEnumerable<TokenHunk> Between( IEnumerable<TokenMatchRun> matches, int before, int beforeEnd, int after, int afterEnd )
    {
        foreach ( var match in matches.Append( new( beforeEnd, afterEnd, 0 ) ) )
        {
            if ( match.BeforeIndex > before || match.AfterIndex > after )
            {
                yield return new( before, match.BeforeIndex - before, after, match.AfterIndex - after );
            }

            before = match.BeforeIndex + match.Count;
            after = match.AfterIndex + match.Count;
        }
    }
}
