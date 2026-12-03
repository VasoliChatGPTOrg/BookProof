namespace Vipl.BookProof.Core;

/// <summary>Which citations an unlink removes: those at the selection, those of the active document or all of the book's.</summary>
public enum CitationUnlinkScope
{
    Selection, Document, Book
}

/// <summary>
/// Removes citation management associations only. The book's citation text, bibliography, notes, IDs and the library's records stay as
/// they are, so unlinking works offline and Undo restores the associations exactly.
/// </summary>
public static class CitationUnlinking
{
    /// <summary>
    /// The occurrences in a scope. A selection includes every occurrence whose anchored element overlaps it or holds the caret; a
    /// document includes those anchored in it, wherever their saved anchor now resolves.
    /// </summary>
    public static ImmutableArray<CitationOccurrence> Select( CitationLibrary library, Book revision, CitationUnlinkScope scope, string path, string source,
        int anchor, int active, CancellationToken ct = default )
    {
        if ( scope == CitationUnlinkScope.Book )
            return library.Occurrences;

        var ( start, end ) = ( Math.Min( anchor, active ), Math.Max( anchor, active ) );
        var elements = scope == CitationUnlinkScope.Selection ? SourceXml.Read( source, ct ).Where( element => element.Id is not null ).ToArray() : [];
        return [ .. library.Occurrences.Where( occurrence =>
        {
            var resolved = CitationAnchors.Resolve( revision, occurrence.Anchor );
            var document = resolved.Path ?? occurrence.Anchor.Path;
            if ( document != path )
                return false;
            if ( scope == CitationUnlinkScope.Document )
                return true;
            var id = resolved.ElementId ?? occurrence.Anchor.ElementId;
            return elements.Any( element => element.Id == id && element.Start <= end && start <= element.End );
        } ) ];
    }

    /// <summary>The library without the chosen occurrences; every record and every other occurrence stays.</summary>
    public static CitationLibrary Without( CitationLibrary library, IReadOnlyCollection<CitationOccurrence> occurrences )
    {
        var removed = occurrences.Select( occurrence => occurrence.Id ).ToHashSet();
        return library with
        {
            Occurrences = [ .. library.Occurrences.Where( occurrence => !removed.Contains( occurrence.Id ) ) ]
        };
    }
}
