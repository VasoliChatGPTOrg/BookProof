namespace Vipl.BookProof.References;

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

    /// <summary>
    /// The records whose creators, title, date, container, identifiers or key contain <paramref name="filter"/>, in the
    /// library's order; an empty filter matches every record.
    /// </summary>
    public ImmutableArray<UsedReference> Matching( string? filter )
    {
        if ( string.IsNullOrWhiteSpace( filter ) )
            return References;
        var sought = filter.Trim();
        return [ .. References.Where( reference => SearchedText( reference.Item ).Any( text => text?.Contains( sought, StringComparison.CurrentCultureIgnoreCase ) == true ) ) ];
    }

    private static IEnumerable<string?> SearchedText( BibliographicItem item )
    {
        var metadata = item.Metadata;
        return metadata.Creators
            .SelectMany( creator => new[] { creator.Family, creator.Given, creator.Literal } )
            .Concat( [ metadata.Title, metadata.Date, metadata.Container, metadata.Edition, metadata.Doi, metadata.Isbn, metadata.Issn, item.Key.Item ] );
    }

    public static ReferenceUsage Read( CitationLibrary library, Book revision, CancellationToken cancellationToken = default )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var order = CitationReadingOrder.Of( library, revision, cancellationToken );
        var locations = Locations( library, revision, order, cancellationToken ).ToLookup( location => location.Item.Key );
        var references = ImmutableArray.CreateBuilder<UsedReference>( library.Items.Length );
        foreach ( var item in library.Items )
        {
            cancellationToken.ThrowIfCancellationRequested();
            references.Add( new( item, [ .. locations[ item.Key ] ] ) );
        }
        return new( references.MoveToImmutable(), library.Occurrences.Length, order.LeftOut );
    }

    /// <summary>Index each cited item once. Missing places follow resolved ones in their original library order.</summary>
    private static IEnumerable<ReferenceLocation> Locations( CitationLibrary library, Book revision, CitationReadingOrder order, CancellationToken ct )
    {
        var resolved = order.Occurrences;
        for ( var index = 0; index < resolved.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var occurrence = resolved[ index ];
            foreach ( var item in occurrence.Items )
            {
                yield return new( occurrence, item, CitationAnchorStatus.Resolved, index + 1 );
            }
        }
        if ( order.LeftOut == 0 )
        {
            yield break;
        }

        var found = resolved.Select( occurrence => occurrence.Id ).ToHashSet();
        foreach ( var occurrence in library.Occurrences )
        {
            ct.ThrowIfCancellationRequested();
            if ( found.Contains( occurrence.Id ) )
                continue;
            var status = NotFoundStatus( revision, occurrence );
            foreach ( var item in occurrence.Items )
            {
                yield return new( occurrence, item, status, null );
            }
        }
    }

    /// <summary>Why a citation is outside the reading order; one whose text is found outside the spine counts as missing.</summary>
    private static CitationAnchorStatus NotFoundStatus( Book revision, CitationOccurrence occurrence )
        => CitationAnchors.Resolve( revision, occurrence.Anchor ).Status is var status and not CitationAnchorStatus.Resolved ? status : CitationAnchorStatus.Missing;
}
