namespace Vipl.BookProof.Core;

/// <summary>
/// The citations of the revision in <see cref="CitationReadingOrder"/>, with the records they cite, as the CSL processor renders
/// them. A citation the reading order leaves out is counted in <see cref="Unresolved"/>. In a note style each citation counts as its
/// own note, numbered in reading order.
/// </summary>
public sealed record CitationScope( ImmutableArray<CslItemData> Items, ImmutableArray<CitationOccurrence> Occurrences, int Unresolved )
{
    /// <summary>The most citations a style preview renders.</summary>
    private const int PreviewCitations = 8;

    /// <summary>The most library records a preview lists when the book cites none.</summary>
    private const int PreviewRecords = 8;

    /// <summary>The citations in <see cref="CitationReadingOrder"/> and the records they cite, each once, in the order first cited.</summary>
    public static CitationScope Collect( CitationLibrary library, Book revision, CancellationToken ct = default ) =>
        From( library, CitationReadingOrder.Of( library, revision, ct ) );

    /// <summary>The scope of citations already read in reading order.</summary>
    internal static CitationScope From( CitationLibrary library, CitationReadingOrder order )
    {
        var ordered = order.Occurrences;
        var records = library.Items.ToDictionary( item => item.Key );
        var cited = ordered
            .SelectMany( occurrence => occurrence.Items )
            .Select( item => item.Key )
            .Distinct()
            .Select( key => CslItemData.FromBibliographic( records[ key ] ) )
            .ToImmutableArray();
        return new( cited, ordered, order.LeftOut );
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
        CitationReadingOrder.Numbered( style, occurrences.Select( occurrence => CslCluster.FromOccurrence( occurrence ) ) );
}
