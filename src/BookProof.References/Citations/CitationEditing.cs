using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>Finds the linked citation at a selection and changes its cited records and locators while it keeps its identity and anchor.</summary>
public static class CitationEditing
{
    /// <summary>
    /// The linked citation at the selection: the one whose resolved text holds the selection start, else the only one anchored in the
    /// selected element. Null when none or several could be meant, so the reader is never given a guessed citation.
    /// </summary>
    public static CitationOccurrence? At( CitationLibrary library, Book revision, string path, string source, int anchor, int active, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var selection = new CitationAnchorSelection( source, anchor, active, ct );
        var candidates = CitationTargets.InDocument( library, revision, path, selection, ct ).ToArray();
        if ( candidates.Length == 1 )
            return candidates[ 0 ].Occurrence;

        var containing = candidates.Where( target => selection.StartsInside( target.Location ) ).Take( 2 ).ToArray();
        return containing.Length == 1 ? containing[ 0 ].Occurrence : null;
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
            throw new BookOperationRefusedException( ReferencesErrors.CitationAnchorChanged );
        }

        if ( items.IsDefaultOrEmpty || items.Any( item => !library.Items.Any( record => record.Key == item.Key ) ) ||
            items.Select( item => item.Key ).Distinct().Count() != items.Length )
        {
            throw new InvalidDataException( ReferencesErrors.ChooseABibliographicRecord );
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
