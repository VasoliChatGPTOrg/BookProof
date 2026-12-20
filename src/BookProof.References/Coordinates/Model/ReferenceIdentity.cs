namespace Vipl.BookProof.References;

/// <summary>
/// A work independent of any edition, such as the Critique of Pure Reason or the Republic. Identifiers are optional portable names of
/// the same work elsewhere, such as a Canonical Text Services URN; BookProof does not resolve them. Two works are equal when every field
/// and the identifiers, in order, are equal.
/// </summary>
public sealed record ReferenceWork( string Id, string Title )
{
    public ImmutableArray<string> Identifiers { get; init; } = [];

    public bool Equals( ReferenceWork? other ) => other is not null && Id == other.Id && Title == other.Title &&
        ContentEquality.Same( Identifiers, other.Identifiers );

    public override int GetHashCode() => HashCode.Combine( Id, Title, ContentEquality.Hash( Identifiers ) );

    internal bool IsValid => ReferenceScheme.IsIdentifier( Id ) && ReferenceScheme.IsName( Title ) && !Identifiers.IsDefault &&
        Identifiers.All( ReferenceScheme.IsIdentifier ) && Identifiers.Distinct( StringComparer.Ordinal ).Count() == Identifiers.Length;

    internal long HistoryBytes => CitationLibrary.TextBytes( Id, Title ) + Identifiers.Sum( identifier => CitationLibrary.TextBytes( identifier ) );
}

/// <summary>
/// One edition, printing, manuscript or translation of a work: the 1781 A edition, a modern critical edition, the printed source this
/// EPUB digitizes. Record optionally names the same source in the project's citation library (#383); a record that is not or no longer
/// in that library does not invalidate the source. Identifier (#686, version 4) is the URN of the printed edition, in the stored form of
/// <see cref="ReferenceSourceIdentifier"/>, which a page-list export writes as its page break source.
/// </summary>
public sealed record ReferenceSource( string Id, string Work, string Title )
{
    public string? Edition { get; init; }
    public string? Date { get; init; }
    public BibliographicKey? Record { get; init; }
    public string? Identifier { get; init; }

    internal bool IsValid => ReferenceScheme.IsIdentifier( Id ) && ReferenceScheme.IsIdentifier( Work ) && ReferenceScheme.IsName( Title ) &&
        ( Edition is null || ReferenceScheme.IsName( Edition ) ) && ( Date is null || ReferenceScheme.IsName( Date ) ) && Record is null or { IsValid: true } &&
        ( Identifier is null || ReferenceSourceIdentifier.IsStored( Identifier ) );

    internal long HistoryBytes => CitationLibrary.TextBytes( Id, Work, Title, Edition, Date, Identifier ) + ( Record?.HistoryBytes ?? 0 );
}
