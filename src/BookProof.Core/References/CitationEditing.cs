namespace Vipl.BookProof.Core;

/// <summary>Finds the linked citation at a selection and changes its cited records and locators while it keeps its identity and anchor.</summary>
public static class CitationEditing
{
    /// <summary>
    /// The linked citation at the selection: the one whose resolved text holds the selection start, else the only one anchored in the
    /// selected element. Null when none or several could be meant, so the reader is never given a guessed citation.
    /// </summary>
    public static CitationOccurrence? At( CitationLibrary library, Book revision, string path, string source, int anchor, int active, CancellationToken ct = default )
    {
        var candidates = CitationUnlinking.Select( library, revision, CitationUnlinkScope.Selection, path, source, anchor, active, ct );
        if ( candidates.Length < 2 )
            return candidates.SingleOrDefault();

        var start = Math.Min( anchor, active );
        var elements = SourceXml.Read( source, ct ).Where( element => element.Id is not null ).ToArray();
        var containing = candidates.Where( occurrence =>
        {
            var resolved = CitationAnchors.Resolve( revision, occurrence.Anchor );
            if ( resolved is not { Status: CitationAnchorStatus.Resolved, Start: { } from, Length: { } length } ||
                elements.FirstOrDefault( element => element.Id == resolved.ElementId ) is not { } anchorElement || start < anchorElement.OpenEnd || start > anchorElement.CloseStart )
                return false;
            var offset = CitationLinks.Visible( source, anchorElement.OpenEnd, start ).Length;
            return offset >= from && offset <= from + length;
        } ).ToArray();
        return containing.Length == 1 ? containing[ 0 ] : null;
    }

    /// <summary>
    /// The library with the occurrence citing <paramref name="items"/> in their order. Its ID and anchor stay, so the book's text does not
    /// change; an anchor whose text was edited or removed is refused rather than silently re-pointed.
    /// </summary>
    public static CitationLibrary Replace( CitationLibrary library, Book revision, Guid id, ImmutableArray<CitationItem> items )
    {
        var index = library.Occurrences.Select( occurrence => occurrence.Id ).ToList().IndexOf( id );
        if ( index < 0 || CitationAnchors.Resolve( revision, library.Occurrences[ index ].Anchor ).Status != CitationAnchorStatus.Resolved )
        {
            throw new BookOperationRefusedException( ErrorText.CitationAnchorChanged );
        }

        if ( items.IsDefaultOrEmpty || items.Any( item => !library.Items.Any( record => record.Key == item.Key ) ) ||
            items.Select( item => item.Key ).Distinct().Count() != items.Length )
        {
            throw new InvalidDataException( ErrorText.ChooseABibliographicRecord );
        }

        return library with
        {
            Occurrences = library.Occurrences.SetItem( index, library.Occurrences[ index ] with
            {
                Items = items
            } )
        };
    }
}
