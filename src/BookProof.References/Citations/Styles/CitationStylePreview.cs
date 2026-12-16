namespace Vipl.BookProof.References;

/// <summary>A read-only sample shared by all style and locale choices in one dialog, with counts for the whole revision.</summary>
public sealed class CitationStylePreview
{
    private const int MaximumCitations = 8;
    private const int MaximumUncitedRecords = 8;
    private readonly CitationScope _sample;

    public CitationStylePreview( CitationLibrary library, Book revision, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var order = CitationReadingOrder.Of( library, revision, ct );
        var ordered = order.Occurrences;
        CitationCount = ordered.Length;
        ImmutableArray<BibliographicKey> additional = ordered.IsEmpty
            ? [ .. library.Items.Take( MaximumUncitedRecords ).Select( item => item.Key ) ]
            : [];
        ct.ThrowIfCancellationRequested();
        _sample = CitationScope.Select( library, [ .. ordered.Take( MaximumCitations ) ], additional, order.LeftOut );
    }

    public int CitationCount { get; }

    public int Unresolved => _sample.Unresolved;

    /// <summary>Reuses the same citations and records, letting the chosen style decide numbering and collation.</summary>
    public CslRendering Render( CitationStyleChoice choice, CancellationToken ct = default ) => _sample.Render( choice, ct );
}
