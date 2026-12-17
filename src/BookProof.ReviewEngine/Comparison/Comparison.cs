using Vipl.BookProof.ReviewEngine.Localization;
using StringInfo = System.Globalization.StringInfo;
using System.Security.Cryptography;
using System.Text;
using DiffPlex;

namespace Vipl.BookProof.ReviewEngine;

public enum ChangeKind
{
    Added, Removed, Changed
}

public sealed record TextChange( int Number, int BeforeStart, int BeforeLength, int AfterStart, int AfterLength,
    string BeforeText, string AfterText, string Fingerprint )
{
    private const int SummaryExcerptLength = 68;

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
}

public static partial class ComparisonEngine
{
    static ComparisonEngine() => ReviewEdits.Register();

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
        foreach ( var block in hunks )
        {
            ct.ThrowIfCancellationRequested();
            var matched = block.BeforeIndex - beforeIndex;
            if ( matched > 0 )
            {
                matches.Add( new( beforeIndex, afterIndex, matched ) );
            }

            beforeIndex = block.BeforeIndex + block.BeforeCount;
            afterIndex = block.AfterIndex + block.AfterCount;
            var ( ls, ll ) = Range( left, block.BeforeIndex, block.BeforeCount );
            var ( rs, rl ) = Range( right, block.AfterIndex, block.AfterCount );
            foreach ( var ( start, length, revisionStart, revisionLength ) in Refine( left.Text, ls, ll, right.Text, rs, rl, options.Granularity, ct ) )
            {
                changes.Add( Change( left.Text, right.Text, changes.Count + 1, start, length, revisionStart, revisionLength, options ) );
            }
        }
        if ( beforeIndex < left.Tokens.Count )
        {
            matches.Add( new( beforeIndex, afterIndex, left.Tokens.Count - beforeIndex ) );
        }

        return new Comparison( left, right, changes.AsReadOnly() )
        {
            Matches = matches.AsReadOnly(),
            Options = options,
            TokenHunks = hunks.AsReadOnly(),
            RecomputedTokens = recomputed
        };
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

    /// <summary>The changed ranges of one word hunk: the hunk itself, or at character granularity its differing grapheme runs.</summary>
    private static IEnumerable<( int BeforeStart, int BeforeLength, int AfterStart, int AfterLength )> Refine( string before, int ls, int ll, string after, int rs, int rl,
        DiffGranularity granularity, CancellationToken ct )
    {
        if ( granularity == DiffGranularity.Word || ll == 0 || rl == 0 )
            return [ ( ls, ll, rs, rl ) ];
        var oldElements = Graphemes( before, ls, ll );
        var newElements = Graphemes( after, rs, rl );
        var diff = new Differ().CreateCustomDiffs( before.Substring( ls, ll ), after.Substring( rs, rl ), false, SplitGraphemes );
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

public static class TextEditor
{
    public static void Replace( TextProjection projection, int start, int length, string replacement, DiffGranularity granularity = DiffGranularity.Word )
    {
        if ( start < 0 || length < 0 || start + length > projection.Text.Length )
        {
            throw new ArgumentOutOfRangeException( nameof( start ) );
        }

        var affected = projection.Segments.Where( x => x.Start < start + length && x.Start + x.Length > start ).ToList();
        if ( length == 0 )
        {
            var anchor = projection.Segments.FirstOrDefault( x => x.Start <= start && x.Start + x.Length >= start )
                         ?? projection.Segments.FirstOrDefault( x => x.Start >= start ) ?? ( projection.Segments is [ .., var last ] ? last : null );
            if ( anchor is null )
            {
                var doc = projection.Book.Documents[ 0 ];
                doc.Edit( dom =>
                {
                    var paragraph = dom.CreateElement( HtmlTags.Paragraph );
                    paragraph.TextContent = replacement;
                    dom.Body!.AppendChild( paragraph );
                } );
                return;
            }
            var offset = Math.Clamp( start - anchor.Start, 0, anchor.Node.Data.Length );
            // Word-level insertions must retain a word boundary at the insertion point; character-level ones edit inside a word.
            var padWords = granularity == DiffGranularity.Word && replacement.Length > 0;
            if ( padWords && offset < anchor.Node.Data.Length && char.IsLetterOrDigit( replacement[ ^ 1 ] ) && char.IsLetterOrDigit( anchor.Node.Data[ offset ] ) )
            {
                replacement += " ";
            }

            if ( padWords && offset > 0 && char.IsLetterOrDigit( replacement[ 0 ] ) && char.IsLetterOrDigit( anchor.Node.Data[ offset - 1 ] ) )
            {
                replacement = " " + replacement;
            }

            anchor.Document.Edit( _ => anchor.Node.Data = anchor.Node.Data.Insert( offset, replacement ) );
            return;
        }
        if ( affected.Count == 0 )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeOnlyAffectsGeneratedBlockSeparatorsEditThe );
        }

        var document = affected[ 0 ].Document;
        if ( affected.Any( segment => !ReferenceEquals( segment.Document, document ) ) )
        {
            throw new BookOperationRefusedException( ReviewEngineErrors.ThisChangeCrossesXHTMLDocumentBoundariesEditTheAffected );
        }

        document.Edit( _ =>
        {
            foreach ( var segment in affected )
            {
                var from = Math.Max( 0, start - segment.Start );
                var to = Math.Min( segment.Length, start + length - segment.Start );
                segment.Node.Data = segment.Node.Data[ .. from ] + replacement + segment.Node.Data[ to .. ];
                replacement = "";
            }
        } );
    }
}
