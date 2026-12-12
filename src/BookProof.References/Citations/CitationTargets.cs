namespace Vipl.BookProof.References;

/// <summary>Finds the citations in the current document, including a saved but unresolved anchor when unlinking.</summary>
internal static class CitationTargets
{
    internal static IEnumerable<( CitationOccurrence Occurrence, CitationAnchorResolution Location )> InDocument(
        CitationLibrary library, Book revision, string path, CitationAnchorSelection? selection, CancellationToken ct )
    {
        foreach ( var occurrence in library.Occurrences )
        {
            ct.ThrowIfCancellationRequested();
            var location = CitationAnchors.Resolve( revision, occurrence.Anchor );
            if ( ( location.Path ?? occurrence.Anchor.Path ) != path )
                continue;
            if ( selection is null || selection.Overlaps( location.ElementId ?? occurrence.Anchor.ElementId ) )
            {
                yield return ( occurrence, location );
            }
        }
    }
}
