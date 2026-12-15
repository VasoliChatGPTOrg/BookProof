using System.Globalization;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// Joins running-text paragraphs that an OCR line or page split cut mid-sentence, where the editor's paragraph merge accepts
/// the pair. A join needs both edges as evidence: the first block leaves its sentence open and the next continues it with a
/// lowercase letter, a digit or continuing punctuation. The first block's length against the median block length (the unwrap
/// factor), a colon ending and a digit start grade the confidence. A first block that ends in a hyphen after a letter ends
/// inside a word, which dehyphenation repairs instead.
/// </summary>
internal static class UnwrapHeuristic
{
    /// <summary>How much text each side of a join shows in the proposal's subject.</summary>
    private const int ExcerptCharacters = 24;

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, HeuristicBookContext context, CancellationToken ct )
    {
        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( HeuristicMarkup.SplitContinuation( document, block, context ) is { } next && Join( document, context, block, next ) is { } proposal )
            {
                yield return proposal;
            }
        }
    }

    private static HeuristicProposal? Join( HeuristicDocumentModel document, HeuristicBookContext context, HeuristicTextBlock first, HeuristicTextBlock second )
    {
        var last = first.LastNonSpace;
        if ( EndsInsideWord( first.Text, last ) || OpenEnding( first.Text, last ) is not { } ending ||
            Continuation( second.Text, second.FirstNonSpace ) is not { } continuation )
            return null;

        List<HeuristicEvidence> evidence = [ new( HeuristicEvidenceKind.OpenSentence, true, ending.ToString() ) ];
        if ( ending == ':' )
        {
            evidence.Add( new( HeuristicEvidenceKind.WeakEnding, false, ending.ToString() ) );
        }

        evidence.Add( char.IsDigit( continuation )
            ? new( HeuristicEvidenceKind.DigitContinuation, false, continuation.ToString() )
            : new( HeuristicEvidenceKind.LowercaseContinuation, true, continuation.ToString() ) );
        evidence.Add( LineLength( context, document.Path, first ) );
        var source = document.Source;
        var start = first.Element.CloseStart;
        var end = second.Element.OpenEnd;
        var joiner = char.IsWhiteSpace( first.Text[ ^ 1 ] ) || char.IsWhiteSpace( second.Text[ 0 ] ) ? "" : " ";
        return new( HeuristicRule.Unwrap,
            HeuristicAction.JoinParagraphs,
            document.Path,
            start,
            end - start,
            source[ start .. end ],
            joiner + SourceParagraphKeys.IdentityAnchor( source, second.Element ),
            HeuristicEvidence.Grade( evidence ),
            [ .. evidence ],
            Excerpt( first, second ) );
    }

    /// <summary>Whether the text ends, at <paramref name="last"/>, with a hyphen or soft hyphen directly after a letter.</summary>
    private static bool EndsInsideWord( string text, int last ) => last > 0 && ( HeuristicWords.IsHyphen( text[ last ] ) || text[ last ] == HeuristicWords.SoftHyphen ) &&
        HeuristicWords.IsWordCharacter( text[ last - 1 ] );

    /// <summary>
    /// The character that leaves the sentence open, read before any closing quotes and brackets: a letter, a digit, a comma, a
    /// semicolon, a colon or a dash. A sentence end, an ornament or a symbol closes the block.
    /// </summary>
    private static char? OpenEnding( string text, int last )
    {
        var index = last;
        while ( index >= 0 && ( IsQuoteOrBracket( text[ index ], false ) || IsFormat( text[ index ] ) ) )
        {
            index --;
        }

        return index >= 0 && ( char.IsLetterOrDigit( text[ index ] ) || text[ index ] is ',' or ';' or ':' or '—' or '–' or '-' ) ? text[ index ] : null;
    }

    /// <summary>The character that continues a sentence, read after any opening quotes and brackets.</summary>
    private static char? Continuation( string text, int first )
    {
        if ( first < 0 )
            return null;

        var index = first;
        while ( index < text.Length && ( IsQuoteOrBracket( text[ index ], true ) || IsFormat( text[ index ] ) ) )
        {
            index ++;
        }

        return index < text.Length && ( char.IsLower( text[ index ] ) || char.IsDigit( text[ index ] ) || text[ index ] is ',' or ';' or ':' ) ? text[ index ] : null;
    }

    private static bool IsQuoteOrBracket( char character, bool opening ) => character is '"' or '\'' || char.GetUnicodeCategory( character ) switch
    {
        UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation => true,
        UnicodeCategory.OpenPunctuation => opening,
        UnicodeCategory.ClosePunctuation => !opening,
        _ => false
    };

    private static bool IsFormat( char character ) => char.GetUnicodeCategory( character ) == UnicodeCategory.Format;

    /// <summary>
    /// Compares the first block's visible length with the median block length: a block that reaches the unwrap factor of the
    /// median ran to the margin, while a shorter one may end deliberately, as a verse line or the last line of a paragraph does.
    /// </summary>
    private static HeuristicEvidence LineLength( HeuristicBookContext context, string path, HeuristicTextBlock block )
    {
        if ( context.ReferenceLength( path ) is not { } median )
            return new( HeuristicEvidenceKind.UnknownLineLength, false );

        var ratio = block.VisibleText.Length / median;
        var factor = context.Options.UnwrapFactor;
        return ratio >= factor
            ? new( HeuristicEvidenceKind.LongLine, true, "", ratio, factor )
            : new( HeuristicEvidenceKind.ShortLine, false, "", ratio, factor );
    }

    /// <summary>The text on both sides of the join, so a reader sees where the paragraph was cut.</summary>
    private static string Excerpt( HeuristicTextBlock first, HeuristicTextBlock second )
    {
        var before = first.VisibleText;
        var after = second.VisibleText;
        var tail = before.Length <= ExcerptCharacters ? before : "…" + before[ SafeCut( before, before.Length - ExcerptCharacters ) .. ];
        var head = after.Length <= ExcerptCharacters ? after : after[ .. SafeCut( after, ExcerptCharacters ) ] + "…";
        return tail + " ¶ " + head;
    }

    private static int SafeCut( string text, int index ) => index > 0 && index < text.Length && char.IsLowSurrogate( text[ index ] ) ? index - 1 : index;
}
