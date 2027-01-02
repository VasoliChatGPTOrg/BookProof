using System.Text.RegularExpressions;

namespace Vipl.BookProof.DocumentNavigation;

/// <summary>
/// Where the physical pages of a PDF text layer fall in a book's text projection. The page words are matched to the book's
/// words with the comparison's anchored diff, so the pairing survives OCR errors, running headers, page numbers and a book
/// split into other files or paragraphs. A page with too few matched words stays unlocated rather than guessed.
/// </summary>
public sealed partial class PdfTextAlignment
{
    /// <summary>A matched word at its place in the text of its page, which is counted from 1.</summary>
    private readonly record struct PageWord( int Page, int Start, int End );

    /// <summary>A page needs this many words matched in order to the book before it is located.</summary>
    private const int MinimumPageMatches = 8;

    /// <summary>Projection offset of each located page's first matched word, by physical page index; -1 for an unlocated page.</summary>
    private readonly int[] _pageStarts;

    /// <summary>Projection offsets of the matched words of located pages, with the place of each on its page; both ascend together.</summary>
    private readonly int[] _anchorOffsets;
    private readonly PageWord[] _anchorWords;

    /// <summary>Projection offsets of all words of the book, ascending.</summary>
    private readonly int[] _bookWords;

    private readonly PdfTextLayer _pdf;

    private PdfTextAlignment( PdfTextLayer pdf, int[] bookWords, int[] pageStarts, int[] anchorOffsets, PageWord[] anchorWords )
    {
        _pdf = pdf;
        _bookWords = bookWords;
        _pageStarts = pageStarts;
        _anchorOffsets = anchorOffsets;
        _anchorWords = anchorWords;
    }

    public int LocatedPages => _pageStarts.Count( start => start >= 0 );

    // A line ending in a soft hyphen continues the word on the next line.
    [ GeneratedRegex( "­\\s+" ) ]
    private static partial Regex HyphenatedLineBreak();

    public static PdfTextAlignment Build( TextProjection book, PdfTextLayer pdf, CompareOptions options, CancellationToken ct = default )
    {
        var words = new List<PageWord>();
        var pdfKeys = new List<string>();
        for ( var page = 0; page < pdf.Pages.Length; page ++ )
        {
            var text = pdf.Pages[ page ];
            var breaks = HyphenatedLineBreak().Matches( text ).ToArray();
            var ( passed, removed ) = ( 0, 0 );
            foreach ( var token in TextProjection.Tokenize( HyphenatedLineBreak().Replace( text, "" ), options, ct ) )
            {
                pdfKeys.Add( token.Key );
                // The joined word still stands on two lines of the page.
                words.Add( new( page + 1, OnPage( token.Start, true ), OnPage( token.End, false ) ) );
            }

            continue;

            int OnPage( int joined, bool starts )
            {
                while ( passed < breaks.Length && breaks[ passed ].Index - removed is var place && ( place < joined || starts && place == joined ) )
                {
                    removed += breaks[ passed ++ ].Length;
                }

                return joined + removed;
            }
        }

        string[] bookKeys = [ .. book.Tokens.Select( token => token.Key ) ];
        var matches = new int[ pdf.Pages.Length ];
        var firstMatch = Enumerable.Repeat( - 1, pdf.Pages.Length ).ToArray();
        var pairs = new List<( int Token, PageWord Word )>();
        foreach ( var run in ComparisonEngine.MatchedKeys( pdfKeys, bookKeys, ct ) )
        {
            for ( var index = 0; index < run.Count; index ++ )
            {
                var word = words[ run.BeforeIndex + index ];
                var page = word.Page - 1;
                var bookToken = run.AfterIndex + index;
                matches[ page ] ++;
                if ( firstMatch[ page ] < 0 )
                {
                    firstMatch[ page ] = bookToken;
                }

                pairs.Add( ( bookToken, word ) );
            }
        }

        var located = matches.Select( count => count >= MinimumPageMatches ).ToArray();
        var pageStarts = firstMatch.Select( ( token, page ) => located[ page ] ? book.Tokens[ token ].Start : - 1 ).ToArray();
        var anchors = pairs.Where( pair => located[ pair.Word.Page - 1 ] ).ToArray();
        return new( pdf,
            [ .. book.Tokens.Select( token => token.Start ) ],
            pageStarts,
            [ .. anchors.Select( pair => book.Tokens[ pair.Token ].Start ) ],
            [ .. anchors.Select( pair => pair.Word ) ] );
    }

    /// <summary>The physical page (1-based) whose matched words are nearest before the projection offset, or the first one after it.</summary>
    public int? PageAt( int projectionOffset )
    {
        if ( _anchorOffsets.Length == 0 )
            return null;
        var index = Array.BinarySearch( _anchorOffsets, projectionOffset );
        index = index >= 0 ? index : Math.Max( 0, ~ index - 1 );
        return _anchorWords[ index ].Page;
    }

    /// <summary>
    /// The lines of a page (1-based) that hold the book's text from <paramref name="start"/> to <paramref name="end"/>, or null when the page
    /// has none of it. A passage whose words are mostly not on the scan has no lines there either: its few matched words are common ones that
    /// stand elsewhere for another reason.
    /// </summary>
    public ScanPassage? PassageOn( int page, int start, int end )
    {
        var ( first, last ) = ( FirstFrom( _anchorOffsets, start ), FirstFrom( _anchorOffsets, end ) );
        if ( ( last - first ) * 2 < FirstFrom( _bookWords, end ) - FirstFrom( _bookWords, start ) )
            return null;
        PageWord[] words = [ .. _anchorWords[ first .. last ].Where( word => word.Page == page ) ];
        if ( words is not [ var begins, .. ] )
            return null;
        var text = _pdf.Pages[ page - 1 ];
        var lines = ImmutableArray.CreateBuilder<ScanLine>();
        var line = begins.Start;
        for ( var index = begins.Start; index <= words[ ^ 1 ].End; index ++ )
        {
            if ( index < words[ ^ 1 ].End && text[ index ] is not ( '\r' or '\n' ) )
                continue;
            if ( !string.IsNullOrWhiteSpace( text[ line .. index ] ) )
            {
                lines.Add( new( line, text[ line .. index ] ) );
            }

            line = index + 1;
        }

        return new( page, lines.ToImmutable() );
    }

    /// <summary>
    /// The projection offset of the word at a place in the text of a page (1-based), or of the nearest matched word of that page, which is
    /// then not exact; null for a page without matched words.
    /// </summary>
    public ( int Offset, bool Exact )? OffsetAt( int page, int place )
    {
        var index = Array.FindLastIndex( _anchorWords, anchor => anchor.Page < page || anchor.Page == page && anchor.Start <= place );
        if ( index < 0 || _anchorWords[ index ].Page != page )
        {
            index ++;
        }

        return index < _anchorWords.Length && _anchorWords[ index ] is var word && word.Page == page
            ? ( _anchorOffsets[ index ], word.Start <= place && place < word.End )
            : null;
    }

    /// <summary>The index of the first of the ascending offsets that is not before <paramref name="offset"/>.</summary>
    private static int FirstFrom( int[] offsets, int offset )
    {
        var index = Array.BinarySearch( offsets, offset );
        return index >= 0 ? index : ~ index;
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

/// <summary>A run of one line of a scan page, at its place in the text of that page.</summary>
public sealed record ScanLine( int Start, string Text );

/// <summary>Where a passage of a book stands on a physical page of the scan, counted from 1 (#740).</summary>
public sealed record ScanPassage( int Page, ImmutableArray<ScanLine> Lines );
