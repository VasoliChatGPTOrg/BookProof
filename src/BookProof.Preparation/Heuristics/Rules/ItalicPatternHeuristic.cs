using System.Buffers;
using System.Collections.Frozen;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// Recognizes the plain-text italic conventions OCR and text conversions leave, <c>_words_</c> and <c>*words*</c>, and proposes
/// the words as an <c>i</c> element without the markers. A pair counts only inside one stretch of source text: the opening
/// marker follows the start of the text, white space or punctuation and precedes a non-space character, the closing marker
/// follows a non-space character and precedes the end, white space or punctuation, and no line break or other marker lies
/// between them. A marker inside a word, such as <c>snake_case</c>, a pair around digits only, such as a footnote <c>*1*</c>,
/// and markers in code, keyboard, sample or variable text are left as written.
/// </summary>
/// <remarks>
/// A convention the book uses more than once is a deliberate one; a single pair may be a literal underscore or asterisk and
/// lowers the confidence, as does an asterisk pair, because asterisks also mark notes and ornaments.
/// </remarks>
internal static class ItalicPatternHeuristic
{
    /// <summary>An italic phrase is a few words; a longer span between two markers is more likely two unrelated markers.</summary>
    private const int MaximumPhraseLength = 80;

    private const char Underscore = '_';
    private const char Asterisk = '*';

    /// <summary>Elements whose text is literal, so a marker in it is a character, not formatting.</summary>
    private static readonly FrozenSet<string> LiteralElements = new[]
    {
        HtmlTags.Code, HtmlTags.Keyboard, HtmlTags.Sample, HtmlTags.Variable
    }
        .ToFrozenSet( StringComparer.Ordinal );

    /// <summary>A line break or another marker ends a phrase before its closing marker.</summary>
    private static readonly SearchValues<char> PhraseBreaks = SearchValues.Create( '\n', Underscore, Asterisk );

    /// <summary>A pair around digits only is a note mark or a number, not italic words.</summary>
    private static readonly SearchValues<char> Digits = SearchValues.Create( "0123456789" );

    /// <summary>One marked phrase: its marker, the text positions of both markers, and the source range from marker to marker.</summary>
    private sealed record MarkedPhrase( char Marker, int Open, int Close, int SourceStart, int SourceEnd );

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, HeuristicBookContext context, CancellationToken ct )
    {
        var source = document.Source;
        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( block.HasOpaqueMarkup )
                continue;

            foreach ( var phrase in Find( document, block ) )
            {
                var marked = block.Text[ phrase.Open .. ( phrase.Close + 1 ) ];
                List<HeuristicEvidence> evidence = [ new( HeuristicEvidenceKind.ItalicMarkers, true, marked ) ];
                var uses = context.ItalicMarkerUses( phrase.Marker );
                evidence.Add( uses > 1
                    ? new( HeuristicEvidenceKind.RepeatedItalicMarkers, true, phrase.Marker.ToString(), uses )
                    : new( HeuristicEvidenceKind.SingleItalicMarkers, false, phrase.Marker.ToString() ) );
                if ( phrase.Marker == Asterisk )
                {
                    evidence.Add( new( HeuristicEvidenceKind.AsteriskMarkers, false ) );
                }

                var contentStart = block.Origins[ phrase.Open + 1 ].Offset;
                var contentEnd = block.Origins[ phrase.Close ].Offset;
                var italic = HeuristicMarkup.Prefix( block.Element ) + HtmlTags.Italic;
                yield return new( HeuristicRule.Italicize,
                    HeuristicAction.Italicize,
                    document.Path,
                    phrase.SourceStart,
                    phrase.SourceEnd - phrase.SourceStart,
                    source[ phrase.SourceStart .. phrase.SourceEnd ],
                    "<" + italic + ">" + source[ contentStart .. contentEnd ] + "</" + italic + ">",
                    HeuristicEvidence.Grade( evidence ),
                    [ .. evidence ],
                    marked[ 1 .. ^ 1 ] );
            }
        }
    }

    /// <summary>The marker of every marked phrase in one document, for the book-wide evidence.</summary>
    internal static IEnumerable<char> Markers( HeuristicDocumentModel document ) => document.Blocks
        .Where( block => !block.HasOpaqueMarkup )
        .SelectMany( block => Find( document, block ) )
        .Select( phrase => phrase.Marker );

    /// <summary>The marked phrases of one block in text order; a phrase never starts inside the previous one.</summary>
    private static IEnumerable<MarkedPhrase> Find( HeuristicDocumentModel document, HeuristicTextBlock block )
    {
        var text = block.Text;
        for ( var open = 0; open < text.Length; open ++ )
        {
            if ( text[ open ] is not ( Underscore or Asterisk ) || !Opens( text, open ) )
                continue;

            var close = text.IndexOf( text[ open ], open + 1 );
            if ( close < 0 || close - open - 1 > MaximumPhraseLength || !Closes( text, close ) )
                continue;
            var phrase = text.AsSpan( open + 1, close - open - 1 );
            if ( phrase.ContainsAny( PhraseBreaks ) || !phrase.ContainsAnyExcept( Digits ) )
                continue;
            var firstMarker = open;
            if ( block.Breaks.Any( position => position > firstMarker && position <= close ) || !block.Contiguous( open, close ) )
                continue;

            var start = block.Origins[ open ].Offset;
            var end = block.Origins[ close ].Offset + block.Origins[ close ].Length;
            if ( InLiteral( document, block, start, end ) )
                continue;

            yield return new( text[ open ], open, close, start, end );
            open = close;
        }
    }

    private static bool Opens( string text, int index ) => ( index == 0 || !IsWordCharacter( text[ index - 1 ] ) ) && index + 1 < text.Length &&
        !char.IsWhiteSpace( text[ index + 1 ] ) && text[ index + 1 ] != text[ index ];

    private static bool Closes( string text, int index ) => !char.IsWhiteSpace( text[ index - 1 ] ) && ( index + 1 == text.Length || !IsWordCharacter( text[ index + 1 ] ) ) &&
        ( index + 1 == text.Length || text[ index + 1 ] != text[ index ] );

    private static bool IsWordCharacter( char character ) => char.IsLetterOrDigit( character ) || character is Underscore or Asterisk;

    /// <summary>Whether a code, keyboard, sample or variable element inside the block holds the source range.</summary>
    private static bool InLiteral( HeuristicDocumentModel document, HeuristicTextBlock block, int start, int end ) => document.Descendants( block )
        .Any( element => LiteralElements.Contains( element.Local ) && element.OpenEnd <= start && end <= element.CloseStart );
}
