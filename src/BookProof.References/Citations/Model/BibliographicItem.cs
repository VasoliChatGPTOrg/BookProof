using System.Text.Json.Serialization;

namespace Vipl.BookProof.References;

/// <summary>An opaque, case-sensitive identity within a provider's library.</summary>
public sealed record BibliographicKey( string Provider, string Library, string Item )
{
    internal bool IsValid => !string.IsNullOrWhiteSpace( Provider ) && !string.IsNullOrWhiteSpace( Library ) &&
        !string.IsNullOrWhiteSpace( Item );

    internal long HistoryBytes => CitationLibrary.TextBytes( Provider, Library, Item );
}

public sealed record BibliographicCreator( string Role, string? Family = null, string? Given = null, string? Literal = null )
{
    [ JsonIgnore ]
    public bool IsValid => !string.IsNullOrWhiteSpace( Role ) &&
        !( string.IsNullOrWhiteSpace( Family ) && string.IsNullOrWhiteSpace( Given ) && string.IsNullOrWhiteSpace( Literal ) );

    internal long HistoryBytes => CitationLibrary.TextBytes( Role, Family, Given, Literal );
}

/// <summary>
/// The offline snapshot preserves source text and creator order, including institutional names. Two snapshots are equal
/// when every field and the creators, in order, are equal.
/// </summary>
public sealed record BibliographicMetadata
{
    public string? Type { get; init; }
    public string? Title { get; init; }
    public string? Date { get; init; }
    public string? Edition { get; init; }
    public string? Doi { get; init; }
    public string? Isbn { get; init; }
    public string? Issn { get; init; }
    public string? Language { get; init; }
    public string? Container { get; init; }
    public ImmutableArray<BibliographicCreator> Creators { get; init; } = [];

    [ JsonIgnore ]
    public bool IsValid => !Creators.IsDefault && Creators.All( creator => creator is { IsValid: true } );

    internal long HistoryBytes => CitationLibrary.TextBytes( Type, Title, Date, Edition, Doi, Isbn, Issn, Language, Container ) +
        Creators.Sum( creator => creator.HistoryBytes );

    public bool Equals( BibliographicMetadata? other ) => other is not null && Type == other.Type && Title == other.Title &&
        Date == other.Date && Edition == other.Edition && Doi == other.Doi && Isbn == other.Isbn && Issn == other.Issn &&
        Language == other.Language && Container == other.Container && ContentEquality.Same( Creators, other.Creators );

    public override int GetHashCode() =>
        HashCode.Combine( HashCode.Combine( Type, Title, Date, Edition, Doi, Isbn, Issn, Language ), Container, ContentEquality.Hash( Creators ) );
}

public sealed record BibliographicItem( BibliographicKey Key, BibliographicMetadata Metadata, string? Version = null );
