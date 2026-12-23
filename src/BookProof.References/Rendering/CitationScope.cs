namespace Vipl.BookProof.References;

/// <summary>
/// The citations of the revision in <see cref="CitationReadingOrder"/>, with their records and any records explicitly included
/// in the bibliography. Unresolved citations are counted separately. In a note style each citation is numbered in reading order.
/// </summary>
public sealed record CitationScope( ImmutableArray<CslItemData> Items, ImmutableArray<CitationOccurrence> Occurrences, int Unresolved )
{
    internal ImmutableArray<string> UncitedItemIds { get; private init; } = [];

    /// <summary>The citations in reading order, plus the records selected for the bibliography in the project settings.</summary>
    public static CitationScope Collect( CitationLibrary library, Book revision, CancellationToken ct = default ) =>
        From( library, CitationReadingOrder.Of( library, revision, ct ) );

    /// <summary>The scope of citations already read in reading order.</summary>
    internal static CitationScope From( CitationLibrary library, CitationReadingOrder order ) => Of( library, order.Occurrences, order.LeftOut );

    /// <summary>
    /// The scope of the given citations in reading order. Add citation (#388) renders its new cluster in the scope of the book's
    /// citations around it, so the records and clusters it renders are those a refresh (#394) renders after it.
    /// </summary>
    internal static CitationScope Of( CitationLibrary library, ImmutableArray<CitationOccurrence> ordered, int unresolved ) =>
        Select( library, ordered, library.Bibliography?.AdditionalItems ?? [], unresolved );

    /// <summary>Collects CSL data for exactly the ordered citations and additional bibliography keys supplied by the caller.</summary>
    public static CitationScope Select( CitationLibrary library, ImmutableArray<CitationOccurrence> ordered, ImmutableArray<BibliographicKey> additional, int unresolved )
    {
        var records = library.Items.ToDictionary( item => item.Key );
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
        CslProcessor.Render( new( choice.Option.Style, Items, Clusters( choice.Option.Style, Occurrences ) )
        {
            Language = language,
            UncitedItemIds = UncitedItemIds
        },
            ct );

    private static ImmutableArray<CslCluster> Clusters( CslStyle style, IEnumerable<CitationOccurrence> occurrences ) =>
        CitationReadingOrder.Numbered( style, occurrences.Select( occurrence => CslCluster.FromOccurrence( occurrence ) ) );
}
