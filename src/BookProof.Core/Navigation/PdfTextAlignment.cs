using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>The text layer of a scanned PDF, one entry per physical page in page order; a page without text is empty.</summary>
public sealed record PdfTextLayer( ImmutableArray<string> Pages )
{
    public bool HasText => Pages.Any( page => !string.IsNullOrWhiteSpace( page ) );
}

/// <summary>
/// Where the physical pages of a PDF text layer fall in a book's text projection. The page words are matched to the book's
/// words with the comparison's anchored diff, so the pairing survives OCR errors, running headers, page numbers and a book
/// split into other files or paragraphs. A page with too few matched words stays unlocated rather than guessed.
/// </summary>
public sealed partial class PdfTextAlignment
{
    /// <summary>A page needs this many words matched in order to the book before it is located.</summary>
    private const int MinimumPageMatches = 8;

    /// <summary>Projection offset of each located page's first matched word, by physical page index; -1 for an unlocated page.</summary>
    private readonly int[] _pageStarts;

    /// <summary>Projection offsets of the matched words of located pages, ascending, with the physical page of each.</summary>
    private readonly int[] _anchorOffsets;
    private readonly int[] _anchorPages;

    private PdfTextAlignment( int[] pageStarts, int[] anchorOffsets, int[] anchorPages )
    {
        _pageStarts = pageStarts;
        _anchorOffsets = anchorOffsets;
        _anchorPages = anchorPages;
    }

    public int LocatedPages => _pageStarts.Count( start => start >= 0 );

    // A line ending in a soft hyphen continues the word on the next line.
    [ GeneratedRegex( "­\\s+" ) ]
    private static partial Regex HyphenatedLineBreak();

    public static PdfTextAlignment Build( TextProjection book, PdfTextLayer pdf, CompareOptions options, CancellationToken ct = default )
    {
        var pageOfToken = new List<int>();
        var pdfKeys = new List<string>();
        for ( var page = 0; page < pdf.Pages.Length; page ++ )
        {
            foreach ( var token in TextProjection.Tokenize( HyphenatedLineBreak().Replace( pdf.Pages[ page ], "" ), options, ct ) )
            {
                pdfKeys.Add( token.Key );
                pageOfToken.Add( page );
            }
        }

        string[] bookKeys = [ .. book.Tokens.Select( token => token.Key ) ];
        var hunks = AnchoredTokenDiff.Hunks( pdfKeys, bookKeys, TokenRegion.Whole( pdfKeys.Count, bookKeys.Length ),
            region => AnchoredTokenDiff.ExactKeys( pdfKeys, bookKeys, region ), ct );
        var matches = new int[ pdf.Pages.Length ];
        var firstMatch = Enumerable.Repeat( - 1, pdf.Pages.Length ).ToArray();
        var pairs = new List<( int Token, int Page )>();
        foreach ( var run in AnchoredTokenDiff.MatchedRuns( hunks, pdfKeys.Count ) )
        {
            for ( var index = 0; index < run.Count; index ++ )
            {
                var page = pageOfToken[ run.BeforeIndex + index ];
                var bookToken = run.AfterIndex + index;
                matches[ page ] ++;
                if ( firstMatch[ page ] < 0 )
                {
                    firstMatch[ page ] = bookToken;
                }

                pairs.Add( ( bookToken, page ) );
            }
        }

        var located = matches.Select( count => count >= MinimumPageMatches ).ToArray();
        var pageStarts = firstMatch.Select( ( token, page ) => located[ page ] ? book.Tokens[ token ].Start : - 1 ).ToArray();
        var anchors = pairs.Where( pair => located[ pair.Page ] ).ToArray();
        return new( pageStarts, [ .. anchors.Select( pair => book.Tokens[ pair.Token ].Start ) ], [ .. anchors.Select( pair => pair.Page ) ] );
    }

    /// <summary>The physical page (1-based) whose matched words are nearest before the projection offset, or the first one after it.</summary>
    public int? PageAt( int projectionOffset )
    {
        if ( _anchorOffsets.Length == 0 )
            return null;
        var index = Array.BinarySearch( _anchorOffsets, projectionOffset );
        index = index >= 0 ? index : Math.Max( 0, ~ index - 1 );
        return _anchorPages[ index ] + 1;
    }

    /// <summary>
    /// The projection offset of the first matched word of a physical page (1-based). A page with too few matched words, such as
    /// a plate or a page of notes, stands between the located pages around it in proportion to its place among them; before the
    /// first or after the last located page it has no offset.
    /// </summary>
    public int? OffsetOf( int page )
    {
        if ( page < 1 || page > _pageStarts.Length )
            return null;
        var index = page - 1;
        if ( _pageStarts[ index ] >= 0 )
            return _pageStarts[ index ];
        var previous = Array.FindLastIndex( _pageStarts, index, start => start >= 0 );
        var next = Array.FindIndex( _pageStarts, index, start => start >= 0 );
        if ( previous < 0 || next < 0 )
            return null;
        var share = ( index - previous ) / ( double ) ( next - previous );
        return _pageStarts[ previous ] + ( int ) ( ( _pageStarts[ next ] - _pageStarts[ previous ] ) * share );
    }
}
