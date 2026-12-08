namespace Vipl.BookProof.Core;

/// <summary>
/// The citations of the revision in <see cref="CitationReadingOrder"/>, with their records and any records explicitly included
/// in the bibliography. Unresolved citations are counted separately. In a note style each citation is numbered in reading order.
/// </summary>
public sealed record CitationScope( ImmutableArray<CslItemData> Items, ImmutableArray<CitationOccurrence> Occurrences, int Unresolved )
{
    internal ImmutableArray<string> UncitedItemIds { get; init; } = [];

    /// <summary>The most citations a style preview renders.</summary>
    private const int PreviewCitations = 8;

    /// <summary>The most library records a preview lists when the book cites none.</summary>
    private const int PreviewRecords = 8;

    /// <summary>The citations in reading order, plus the records selected for the bibliography in the project settings.</summary>
    public static CitationScope Collect( CitationLibrary library, Book revision, CancellationToken ct = default ) =>
        From( library, CitationReadingOrder.Of( library, revision, ct ) );

    /// <summary>The scope of citations already read in reading order.</summary>
    internal static CitationScope From( CitationLibrary library, CitationReadingOrder order ) => Of( library, order.Occurrences, order.LeftOut );

    /// <summary>
    /// The scope of the given citations in reading order. Add citation (#388) renders its new cluster in the scope of the book's
    /// citations around it, so the records and clusters it renders are those a refresh (#394) renders after it.
    /// </summary>
    internal static CitationScope Of( CitationLibrary library, ImmutableArray<CitationOccurrence> ordered, int unresolved )
    {
        var records = library.Items.ToDictionary( item => item.Key );
        var additional = library.Bibliography?.AdditionalItems ?? [];
        var included = ordered
            .SelectMany( occurrence => occurrence.Items )
            .Select( item => item.Key )
            .Concat( additional )
            .Distinct()
            .Select( key => CslItemData.FromBibliographic( records[ key ] ) )
            .ToImmutableArray();
        return new( included, ordered, unresolved )
        {
            UncitedItemIds = [ .. additional.Select( CslItemData.IdOf ) ]
        };
    }

    /// <summary>The citations and bibliography in the chosen style, including explicitly selected records.</summary>
    public CslRendering Render( CitationStyleChoice choice, CancellationToken ct = default ) => Render( choice, choice.Locale, ct );

    /// <summary>The citations and the bibliography in the chosen style and the given language, which null leaves to the style.</summary>
    internal CslRendering Render( CitationStyleChoice choice, string? language, CancellationToken ct ) =>
        CslProcessor.Render( Request( choice, Clusters( choice.Option.Style, Occurrences ), Items ) with
        {
            Language = language,
            UncitedItemIds = UncitedItemIds
        },
            ct );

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
