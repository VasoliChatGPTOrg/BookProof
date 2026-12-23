namespace Vipl.BookProof.References;

internal readonly record struct CitationTarget( CitationOccurrence Occurrence, CitationAnchorResolution Location )
{
    internal bool Overlaps( CitationAnchorSelection selection ) => selection.Overlaps( Location.ElementId ?? Occurrence.Anchor.ElementId );
}

/// <summary>Finds the citations in the current document, including a saved but unresolved anchor when unlinking.</summary>
internal static class CitationTargets
{
    internal static IEnumerable<CitationTarget> InDocument(
        CitationLibrary library, Book revision, string path, CitationAnchorSelection? selection, CancellationToken ct )
    {
        foreach ( var occurrence in library.Occurrences )
        {
            ct.ThrowIfCancellationRequested();
            var location = CitationAnchors.Resolve( revision, occurrence.Anchor );
            if ( ( location.Path ?? occurrence.Anchor.Path ) != path )
                continue;
            var target = new CitationTarget( occurrence, location );
            if ( selection is null || target.Overlaps( selection ) )
            {
                yield return target;
            }
        }
    }
}
