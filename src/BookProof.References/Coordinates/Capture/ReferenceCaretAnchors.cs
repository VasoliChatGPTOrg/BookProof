using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>Whether a place in a document's source can anchor a reference coordinate.</summary>
public enum ReferenceCaretStatus
{
    /// <summary>The text after the place lies in an element with an ID that a stable anchor names.</summary>
    Placed,

    /// <summary>The place is inside a tag, or the document is outside the reading order.</summary>
    InsideMarkup,

    /// <summary>No text follows the place in the document's body.</summary>
    NoText,

    /// <summary>The text after the place lies in no element with an ID; capture does not add IDs (#607).</summary>
    NoElementId,

    /// <summary>The element's ID is repeated, so the anchor would not resolve where it is saved.</summary>
    Ambiguous
}

/// <summary>A place's anchor in a book, or why there is none.</summary>
public sealed record ReferenceCaretPlacement( ReferenceCaretStatus Status, CitationAnchor? Anchor = null );

/// <summary>
/// Anchors a reference coordinate at a place of a committed document's source (#686): the editor caret, or the place right after a
/// page-break marker. The anchor quotes the first words of the visible text that follows, in the innermost element with an ID that
/// holds them, at their offset in that element's text, as #383 anchors do. Nothing is written and no ID is added.
/// </summary>
public static class ReferenceCaretAnchors
{
    /// <summary>The anchor of the text after <paramref name="caret"/>; a source that is not the committed one (a pending draft) is refused.</summary>
    public static ReferenceCaretPlacement At( Book book, string path, string source, int caret, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( source );
        if ( ReferenceMap.PlaceOf( book, path, 0 ) is null )
            return new( ReferenceCaretStatus.InsideMarkup );
        return book.GetDocumentSource( path ) != source
            ? throw new BookOperationRefusedException( ReferencesErrors.ReferenceAnchorDraftPending )
            : At( book, path, source, caret, [ .. SourceXml.Read( source, ct ).Where( element => element.InBody ) ] );
    }

    /// <summary>The anchor of the text after the caret, with the body elements of the committed source already read.</summary>
    internal static ReferenceCaretPlacement At( Book book, string path, string source, int caret, SourceElement[] elements )
    {
        if ( caret < 0 || caret > source.Length || elements.Any( element => CitationLinks.InsideTag( element, caret ) ) )
            return new( ReferenceCaretStatus.InsideMarkup );

        var text = FirstText( source, caret );
        if ( text < 0 )
            return new( ReferenceCaretStatus.NoText );

        var named = elements
            .Where( element => element.Id is not null && element.OpenEnd <= text && text < element.CloseStart )
            .MaxBy( element => element.Depth );
        if ( named is null )
            return new( ReferenceCaretStatus.NoElementId );

        var rest = CitationLinks.Visible( source, text, named.CloseStart );
        var words = ScanMarkerPlacements.Word().Matches( rest ).Take( ScanMarkerPlacements.PlacementWords ).ToArray();
        var quote = words.Length == 0 ? rest.TrimEnd() : rest[ .. ( words[ ^ 1 ].Index + words[ ^ 1 ].Length ) ];
        if ( quote.Length == 0 )
            return new( ReferenceCaretStatus.NoText );

        CitationAnchor anchor = new( path, named.Id!, quote, CitationLinks.Visible( source, named.OpenEnd, text ).Length );
        return CitationAnchors.ResolvesAsSaved( book, anchor ) ? new( ReferenceCaretStatus.Placed, anchor ) : new( ReferenceCaretStatus.Ambiguous );
    }

    /// <summary>The first character at or after the offset that is visible and not white space, before the body ends; -1 when there is none.</summary>
    private static int FirstText( string source, int offset )
    {
        for ( var at = offset; at < source.Length; )
        {
            if ( char.IsWhiteSpace( source[ at ] ) )
            {
                at ++;
                continue;
            }
            if ( source[ at ] != '<' )
                return at;
            if ( string.CompareOrdinal( source, at, "</body", 0, 6 ) == 0 )
                return - 1;

            var comment = string.CompareOrdinal( source, at, "<!--", 0, 4 ) == 0;
            var end = comment ? source.IndexOf( "-->", at, StringComparison.Ordinal ) : source.IndexOf( '>', at );
            if ( end < 0 )
                return - 1;

            at = end + ( comment ? 3 : 1 );
        }

        return - 1;
    }
}
