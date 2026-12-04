namespace Vipl.BookProof.Core;

/// <summary>
/// The citations of the revision in reading order, with the records they cite, as the CSL processor renders them. Reading order is
/// the spine order of the documents, then the order of the anchor elements in each document, then the anchor's offset. A citation
/// whose anchor no longer resolves in the book is left out and counted in <see cref="Unresolved"/>. In a note style each citation
/// counts as its own note, numbered in reading order.
/// </summary>
public sealed record CitationScope( ImmutableArray<CslItemData> Items, ImmutableArray<CitationOccurrence> Occurrences, int Unresolved )
{
    /// <summary>The most citations a style preview renders.</summary>
    public const int PreviewCitations = 8;

    /// <summary>The most library records a preview lists when the book cites none.</summary>
    public const int PreviewRecords = 8;

    public static CitationScope Collect( CitationLibrary library, Book revision, CancellationToken ct = default )
    {
        var spine = revision.Documents
            .Select( ( document, index ) => ( document.Path, index ) )
            .ToDictionary( entry => entry.Path, entry => entry.index, StringComparer.Ordinal );
        var elementOrder = new Dictionary<string, Dictionary<string, int>>( StringComparer.Ordinal );
        var located = new List<( CitationOccurrence Occurrence, int Document, int Element, int Start )>();
        var unresolved = 0;
        foreach ( var occurrence in library.Occurrences )
        {
            ct.ThrowIfCancellationRequested();
            var resolved = CitationAnchors.Resolve( revision, occurrence.Anchor );
            if ( resolved is not { Status: CitationAnchorStatus.Resolved, Path: { } path, ElementId: { } id, Start: { } start } || !spine.TryGetValue( path, out var document ) )
            {
                unresolved ++;
                continue;
            }
            located.Add( ( occurrence, document, ElementPosition( revision, path, id, elementOrder ), start ) );
        }

        var ordered = located
            .OrderBy( entry => entry.Document )
            .ThenBy( entry => entry.Element )
            .ThenBy( entry => entry.Start )
            .Select( entry => entry.Occurrence )
            .ToImmutableArray();
        var records = library.Items.ToDictionary( item => item.Key );
        var cited = ordered
            .SelectMany( occurrence => occurrence.Items )
            .Select( item => item.Key )
            .Distinct()
            .Select( key => CslItemData.FromBibliographic( records[ key ] ) )
            .ToImmutableArray();
        return new( cited, ordered, unresolved );
    }

    /// <summary>The citations and the bibliography of the cited records in the chosen style.</summary>
    public CslRendering Render( CitationStyleChoice choice, CancellationToken ct = default ) =>
        CslProcessor.Render( Request( choice, Clusters( choice.Option.Style, Occurrences ), Items ), ct );

    /// <summary>
    /// The first <see cref="PreviewCitations"/> citations and the bibliography of their records; when the book cites nothing, the
    /// bibliography of the first <see cref="PreviewRecords"/> library records. Previewing changes nothing.
    /// </summary>
    public static CslRendering Preview( CitationScope scope, CitationLibrary library, CitationStyleChoice choice, CancellationToken ct = default )
    {
        if ( !scope.Occurrences.IsEmpty )
        {
            var occurrences = scope.Occurrences.Take( PreviewCitations ).ToImmutableArray();
            var cited = occurrences.SelectMany( occurrence => occurrence.Items ).Select( item => CslItemData.IdOf( item.Key ) ).ToHashSet( StringComparer.Ordinal );
            return CslProcessor.Render( Request( choice, Clusters( choice.Option.Style, occurrences ), [ .. scope.Items.Where( item => cited.Contains( item.Id ) ) ] ), ct );
        }

        ImmutableArray<CslItemData> records = [ .. library.Items.Take( PreviewRecords ).Select( CslItemData.FromBibliographic ) ];
        return CslProcessor.Render( Request( choice, [], records ) with
        {
            UncitedItemIds = [ .. records.Select( item => item.Id ) ]
        },
            ct );
    }

    private static CslRenderRequest Request( CitationStyleChoice choice, ImmutableArray<CslCluster> clusters, ImmutableArray<CslItemData> items ) =>
        new( choice.Option.Style, items, clusters )
        {
            Language = choice.Locale
        };

    private static ImmutableArray<CslCluster> Clusters( CslStyle style, IEnumerable<CitationOccurrence> occurrences ) =>
    [
        .. occurrences.Select( ( occurrence, index ) => CslCluster.FromOccurrence( occurrence, style.IsNoteStyle ? index + 1 : 0 ) )
    ];

    /// <summary>The position of the element with the ID in its document, from an index built once per document.</summary>
    private static int ElementPosition( Book revision, string path, string id, Dictionary<string, Dictionary<string, int>> elementOrder )
    {
        if ( !elementOrder.TryGetValue( path, out var positions ) )
        {
            positions = new( StringComparer.Ordinal );
            var index = 0;
            foreach ( var element in revision.FindDocument( path )!.Dom.All )
            {
                if ( element.Id is { Length: > 0 } elementId )
                {
                    positions.TryAdd( elementId, index );
                }
                index ++;
            }
            elementOrder[ path ] = positions;
        }
        return positions[ id ];
    }
}
