namespace Vipl.BookProof.Core;

/// <summary>A citation whose anchor element encloses the caret, with its resolved anchor and the element's content start in the source.</summary>
internal sealed record AnchoredCitation( int Index, CitationOccurrence Occurrence, int ContentStart, int ContentEnd );

/// <summary>The citations before and after an insertion point in reading order, and those whose anchor element encloses it.</summary>
internal sealed record CitationPlacementOrder( ImmutableArray<CslCluster> Before, ImmutableArray<CslCluster> After, ImmutableArray<AnchoredCitation> Enclosing );

/// <summary>
/// Orders a book's resolvable citations around an insertion point: by spine position (other resources last), then by the source
/// position of the anchor element and the anchor's offset in its text. Unresolved citations wait for repair and are left out.
/// </summary>
internal static class CitationReadingOrder
{
    internal static CitationPlacementOrder Place( CitationLibrary library, Book revision, string path, string source, SourceElement[] elements, int caret,
        CancellationToken ct )
    {
        var spine = revision.Documents
            .Select( ( document, index ) => ( document.Path, Index: index ) )
            .ToDictionary( entry => entry.Path, entry => entry.Index, StringComparer.Ordinal );
        var current = spine.GetValueOrDefault( path, int.MaxValue );
        var sources = new Dictionary<string, SourceElement[]>( StringComparer.Ordinal )
        {
            [ path ] = elements
        };
        List<( ( int Spine, int Offset, int Start ) Key, bool Before, CslCluster Cluster )> placed = [];
        List<AnchoredCitation> enclosing = [];
        for ( var index = 0; index < library.Occurrences.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var occurrence = library.Occurrences[ index ];
            if ( CitationAnchors.Resolve( revision, occurrence.Anchor ) is not { Status: CitationAnchorStatus.Resolved, Path: { } at, ElementId: { } id, Start: { } start } ||
                ElementsOf( at ).FirstOrDefault( element => element.Id == id ) is not { } element )
                continue;

            var order = spine.GetValueOrDefault( at, int.MaxValue );
            var resolved = occurrence with
            {
                Anchor = occurrence.Anchor with
                {
                    Path = at,
                    Start = start
                }
            };
            bool before;
            if ( at == path && !element.Empty && element.OpenEnd <= caret && caret <= element.CloseStart )
            {
                enclosing.Add( new( index, resolved, element.OpenEnd, element.CloseStart ) );
                before = start < CitationLinks.Visible( source, element.OpenEnd, caret ).Length;
            }
            else
            {
                before = order < current || at == path && element.OpenEnd <= caret;
            }
            placed.Add( ( ( order, element.OpenEnd, start ), before, CslCluster.FromOccurrence( occurrence ) ) );
        }

        var ordered = placed.OrderBy( entry => entry.Key ).ToArray();
        return new( [ .. ordered.Where( entry => entry.Before ).Select( entry => entry.Cluster ) ],
            [ .. ordered.Where( entry => !entry.Before ).Select( entry => entry.Cluster ) ],
            [ .. enclosing ] );

        SourceElement[] ElementsOf( string document )
        {
            if ( !sources.TryGetValue( document, out var found ) )
            {
                found = SourceXml.Read( revision.GetDocumentSource( document ), ct ).ToArray();
                sources[ document ] = found;
            }
            return found;
        }
    }
}
