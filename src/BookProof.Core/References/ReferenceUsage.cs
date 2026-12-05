namespace Vipl.BookProof.Core;

/// <summary>
/// One place a source is cited: the citation cluster, the item of it that names the source with its own locator, and
/// whether the cited text is still found. A found place carries the anchor where the text is now and its position in
/// the book's reading order, counted from one; a place that is not found keeps its saved anchor and has no position.
/// </summary>
public sealed record ReferenceLocation( CitationOccurrence Occurrence, CitationItem Item, CitationAnchorStatus Status, int? Order )
{
    public bool Found => Status == CitationAnchorStatus.Resolved;
}

/// <summary>A record of the project's library with every place that cites it, found places first in reading order.</summary>
public sealed record UsedReference( BibliographicItem Item, ImmutableArray<ReferenceLocation> Locations );

/// <summary>
/// The sources of a project and where the revision cites them (#467): every record of the project's own library, used
/// or not, with the linked places of each. It reads the same library, anchors and reading order as the citation
/// commands, so it never shows a source or a place those commands do not know. Reading changes nothing.
/// </summary>
public sealed record ReferenceUsage( ImmutableArray<UsedReference> References, int Citations, int NotFound )
{
    public int Used => References.Count( reference => !reference.Locations.IsEmpty );

    public int Unused => References.Length - Used;

    public static ReferenceUsage Read( CitationLibrary library, Book revision, CancellationToken cancellationToken = default )
    {
        var found = CitationReadingOrder.Of( library, revision, cancellationToken ).Occurrences
            .Select( ( occurrence, index ) => ( Occurrence: occurrence, Order: index + 1 ) )
            .ToDictionary( entry => entry.Occurrence.Id );
        var places = library.Occurrences
            .Select( occurrence => found.TryGetValue( occurrence.Id, out var entry )
                ? ( entry.Occurrence, Status: CitationAnchorStatus.Resolved, Order: ( int? ) entry.Order )
                : ( Occurrence: occurrence, Status: NotFoundStatus( revision, occurrence ), Order: null ) )
            .ToImmutableArray();
        ImmutableArray<UsedReference> references =
        [
            .. library.Items.Select( item => new UsedReference( item,
                [
                    .. places
                    .SelectMany( place => place.Occurrence.Items
                        .Where( cited => cited.Key == item.Key )
                        .Select( cited => new ReferenceLocation( place.Occurrence, cited, place.Status, place.Order ) ) )
                    .OrderBy( location => location.Order ?? int.MaxValue )
            ] ) )
        ];
        return new( references, places.Length, places.Count( place => place.Order is null ) );
    }

    /// <summary>Why a citation is outside the reading order; one whose text is found outside the spine counts as missing.</summary>
    private static CitationAnchorStatus NotFoundStatus( Book revision, CitationOccurrence occurrence )
        => CitationAnchors.Resolve( revision, occurrence.Anchor ).Status is var status and not CitationAnchorStatus.Resolved ? status : CitationAnchorStatus.Missing;
}
