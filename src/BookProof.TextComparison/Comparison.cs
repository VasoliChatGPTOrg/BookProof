using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using DiffPlex;
using StringInfo = System.Globalization.StringInfo;

namespace Vipl.BookProof.TextComparison;

public enum ChangeKind
{
    Added, Removed, Changed
}

public sealed record TextChange( int Number, int BeforeStart, int BeforeLength, int AfterStart, int AfterLength,
    string BeforeText, string AfterText, string Fingerprint )
{
    private const int SummaryExcerptLength = 68;

    /// <summary>The identity that earlier versions gave the same difference, when they cut it out elsewhere.</summary>
    public string? FormerFingerprint { get; init; }

    public ChangeKind Category => BeforeLength == 0 ? ChangeKind.Added : AfterLength == 0 ? ChangeKind.Removed : ChangeKind.Changed;

    public string Kind => Category switch
    {
        ChangeKind.Added => nameof( ChangeKind.Added ),
        ChangeKind.Removed => nameof( ChangeKind.Removed ),
        _ => nameof( ChangeKind.Changed )
    };

    public ChangeAssessment Assessment => ChangeAssessment.Describe( this );

    private string Summary => $"{Number:000} · {Kind} · " + Short( AfterText.Length > 0 ? AfterText : BeforeText );

    private static string Short( string value )
    {
        var text = value.Replace( '\n', ' ' ).Trim();
        return text.Length > SummaryExcerptLength ? text[ .. SummaryExcerptLength ] + "…" : text;
    }

    public override string ToString() => Summary;
}

public sealed record TokenHunk( int BeforeIndex, int BeforeCount, int AfterIndex, int AfterCount );

public sealed record TokenMatchRun( int BeforeIndex, int AfterIndex, int Count );

public sealed partial record Comparison( TextProjection Before, TextProjection After, IReadOnlyList<TextChange> Changes )
{
    public CompareOptions Options { get; init; } = new();
    public IReadOnlyList<TokenHunk> TokenHunks { get; init; } = [];
    public int RecomputedTokens { get; init; }
    public IReadOnlyList<TokenMatchRun> Matches { get; init; } = [];

    /// <summary>
    /// The differences that earlier versions showed inside a passage that is now one replaced passage, by its fingerprint. A decision about
    /// all of them is a decision about the passage.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<TextChange>> FormerParts { get; init; } = ImmutableDictionary<string, IReadOnlyList<TextChange>>.Empty;
}

public static partial class ComparisonEngine
{
    private const int FingerprintContextLength = 80;

    public static Comparison Compare( Book before, Book after, CompareOptions options, CancellationToken ct = default )
    {
        var ( left, right ) = Project( before, after, options, ct );
        return CompareProjected( left, right, options, ct );
    }

    /// <summary>Projects both books with the same options and stops when cancellation is requested before or after.</summary>
    private static ( TextProjection Left, TextProjection Right ) Project( Book before, Book after, CompareOptions options, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var projections = ( TextProjection.Build( before, options, ct ), TextProjection.Build( after, options, ct ) );
        ct.ThrowIfCancellationRequested();
        return projections;
    }

    private static Comparison CompareProjected( TextProjection left, TextProjection right, CompareOptions options, CancellationToken ct )
    {
        var hunks = DiffTokens( left, right, TokenRegion.Whole( left.Tokens.Count, right.Tokens.Count ), options, ct );
        return Build( left, right, options, hunks, left.Tokens.Count + right.Tokens.Count, ct );
    }

    /// <summary>The hunks of a region of two projections, anchored when it is large and diffed exactly between anchors.</summary>
    private static List<TokenHunk> DiffTokens( TextProjection left, TextProjection right, TokenRegion region, CompareOptions options, CancellationToken ct ) =>
        AnchoredTokenDiff.Hunks( Keys( left ),
            Keys( right ),
            region,
            part => DiffRegion( left, right, part.Before, part.BeforeCount, part.After, part.AfterCount, options, ct ),
            ct );

    private static string[] Keys( TextProjection projection ) => [ .. projection.Tokens.Select( token => token.Key ) ];

    private static List<TokenHunk> DiffRegion( TextProjection left, TextProjection right, int l, int lc, int r, int rc, CompareOptions options, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var diffs = new Differ().CreateCustomDiffs( Region( left, l, lc ),
            Region( right, r, rc ),
            false,
            text => [ .. TextProjection.Tokenize( text, options, ct ).Select( t => t.Key ) ] );
        return [ .. diffs.DiffBlocks.Select( b => new TokenHunk( l + b.DeleteStartA, b.DeleteCountA, r + b.InsertStartB, b.InsertCountB ) ) ];

        string Region( TextProjection projection, int start, int count )
        {
            var ( offset, length ) = Range( projection, start, count );
            return count == 0 ? "" : projection.Text.Substring( offset, length );
        }
    }

    private static Comparison Build( TextProjection left, TextProjection right, CompareOptions options, List<TokenHunk> hunks, int recomputed, CancellationToken ct )
    {
        var changes = new List<TextChange>();
        var matches = new List<TokenMatchRun>();
        var beforeIndex = 0;
        var afterIndex = 0;
        var formers = new Dictionary<TokenHunk, TokenHunk>( ReferenceEqualityComparer.Instance );
        for ( var index = 0; index < hunks.Count; index ++ )
        {
            var former = hunks[ index ];
            var next = index + 1 < hunks.Count ? hunks[ index + 1 ] : new( left.Tokens.Count, 0, right.Tokens.Count, 0 );
            hunks[ index ] = HunkAlignment.Align( left, right, former, index == 0 ? null : hunks[ index - 1 ], next );
            if ( hunks[ index ] != former )
            {
                formers.Add( hunks[ index ], former );
            }
        }

        var shown = PassagePairing.KeepRelated( left, right, hunks, ct );
        var formerParts = new Dictionary<string, IReadOnlyList<TextChange>>( StringComparer.Ordinal );
        var part = 0;
        foreach ( var block in shown )
        {
            ct.ThrowIfCancellationRequested();
            var matched = block.BeforeIndex - beforeIndex;
            if ( matched > 0 )
            {
                matches.Add( new( beforeIndex, afterIndex, matched ) );
            }

            beforeIndex = block.BeforeIndex + block.BeforeCount;
            afterIndex = block.AfterIndex + block.AfterCount;
            List<TextChange> parts = [];
            var first = part;
            for ( ; part < hunks.Count && hunks[ part ].BeforeIndex + hunks[ part ].BeforeCount <= beforeIndex && hunks[ part ].AfterIndex + hunks[ part ].AfterCount <= afterIndex; part ++ )
            {
                parts.AddRange( ChangesOf( hunks[ part ] ) );
            }

            if ( part == first + 1 && hunks[ first ] == block )
            {
                changes.AddRange( parts.Select( ( change, index ) => change with
                {
                    Number = changes.Count + index + 1
                } ) );
                continue;
            }

            var replaced = ChangeOf( block );
            changes.Add( replaced );
            formerParts.TryAdd( replaced.Fingerprint, parts );
        }

        if ( beforeIndex < left.Tokens.Count )
        {
            matches.Add( new( beforeIndex, afterIndex, left.Tokens.Count - beforeIndex ) );
        }

        return new Comparison( left, right, changes.AsReadOnly() )
        {
            Matches = matches.AsReadOnly(),
            Options = options,
            TokenHunks = shown.AsReadOnly(),
            FormerParts = formerParts,
            RecomputedTokens = recomputed
        };

        IEnumerable<TextChange> ChangesOf( TokenHunk hunk )
        {
            if ( formers.GetValueOrDefault( hunk ) is { } former )
                return
                [
                    ChangeOf( hunk ) with
                    {
                        FormerFingerprint = ChangeOf( former ).Fingerprint
                    }
                ];
            var ( ls, ll ) = Range( left, hunk.BeforeIndex, hunk.BeforeCount );
            var ( rs, rl ) = Range( right, hunk.AfterIndex, hunk.AfterCount );
            return Refine( left.Text, ls, ll, right.Text, rs, rl, options.Granularity, ct )
                .Select( range => Change( left.Text, right.Text, 0, range.BeforeStart, range.BeforeLength, range.AfterStart, range.AfterLength, options ) );
        }

        TextChange ChangeOf( TokenHunk hunk )
        {
            var ( ls, ll ) = Range( left, hunk.BeforeIndex, hunk.BeforeCount );
            var ( rs, rl ) = Range( right, hunk.AfterIndex, hunk.AfterCount );
            return Change( left.Text, right.Text, changes.Count + 1, ls, ll, rs, rl, options );
        }
    }

    private static TextChange Change( string before, string after, int number, int ls, int ll, int rs, int rl, CompareOptions options )
    {
        var oldText = before.Substring( ls, ll );
        var newText = after.Substring( rs, rl );
        var contextStart = Math.Max( 0, ls - FingerprintContextLength );
        var context = before[ contextStart .. Math.Min( before.Length, ls + ll + FingerprintContextLength ) ];
        // The fingerprint names only the compared text, so a change that is identical at both granularities keeps its review decision.
        var fingerprint = Convert.ToHexString( SHA256.HashData( Encoding.UTF8.GetBytes( $"{options.Scope}|{ls}|{oldText}|{newText}|{context}" ) ) );
        return new TextChange( number, ls, ll, rs, rl, oldText, newText, fingerprint );
    }

    /// <summary>
    /// The changed ranges of one word hunk: the hunk itself, or at character granularity its differing grapheme runs. A long passage
    /// that was replaced by another one stays whole at either granularity.
    /// </summary>
    private static IEnumerable<( int BeforeStart, int BeforeLength, int AfterStart, int AfterLength )> Refine( string before, int ls, int ll, string after, int rs, int rl,
        DiffGranularity granularity, CancellationToken ct )
    {
        if ( granularity == DiffGranularity.Word || ll == 0 || rl == 0 )
            return [ ( ls, ll, rs, rl ) ];
        var oldText = before.Substring( ls, ll );
        var newText = after.Substring( rs, rl );
        string[] oldGraphemes = SplitGraphemes( oldText ), newGraphemes = SplitGraphemes( newText );
        if ( !AnchoredTokenDiff.EndsSoon( oldGraphemes, newGraphemes, TokenRegion.Whole( oldGraphemes.Length, newGraphemes.Length ), ct ) )
            return [ ( ls, ll, rs, rl ) ];
        var oldElements = Graphemes( before, ls, ll );
        var newElements = Graphemes( after, rs, rl );
        var diff = new Differ().CreateCustomDiffs( oldText, newText, false, text => ReferenceEquals( text, oldText ) ? oldGraphemes : newGraphemes );
        ct.ThrowIfCancellationRequested();
        return diff.DiffBlocks
            .Select( block =>
            {
                var ( beforeStart, beforeLength ) = Span( oldElements, block.DeleteStartA, block.DeleteCountA );
                var ( afterStart, afterLength ) = Span( newElements, block.InsertStartB, block.InsertCountB );
                return ( beforeStart, beforeLength, afterStart, afterLength );
            } )
            .ToArray();
    }

    private static string[] SplitGraphemes( string text )
    {
        var starts = StringInfo.ParseCombiningCharacters( text );
        return [ .. starts.Select( ( start, index ) => text[ start .. ( index + 1 < starts.Length ? starts[ index + 1 ] : text.Length ) ].Normalize( NormalizationForm.FormC ) ) ];
    }

    /// <summary>Absolute start offsets of the grapheme clusters in a range, followed by the range end.</summary>
    private static int[] Graphemes( string text, int start, int length ) =>
        [ .. StringInfo.ParseCombiningCharacters( text.Substring( start, length ) ).Select( offset => start + offset ), start + length ];

    private static ( int Start, int Length ) Span( int[] graphemes, int index, int count ) => ( graphemes[ index ], graphemes[ index + count ] - graphemes[ index ] );

    private static ( int Start, int Length ) Range( TextProjection p, int index, int count )
    {
        if ( count == 0 )
            return ( index < p.Tokens.Count ? p.Tokens[ index ].Start : p.Text.Length, 0 );
        var start = p.Tokens[ index ].Start;
        return ( start, p.Tokens[ index + count - 1 ].End - start );
    }
}
