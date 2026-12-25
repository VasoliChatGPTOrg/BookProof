using System.Text.Json;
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

    // The members from here to AccessDate belong to version 2 of the citation library (#428). A null one is not written, so that a library
    // without them stays readable for a build that knows version 1 alone.
    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? Publisher { get; init; }

    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? PublisherPlace { get; init; }

    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? Volume { get; init; }

    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? Issue { get; init; }

    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? Pages { get; init; }

    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? Series { get; init; }

    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? SeriesNumber { get; init; }

    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? Url { get; init; }

    /// <summary>When the reader opened the address, as the source states it.</summary>
    [ JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull ) ]
    public string? AccessDate { get; init; }

    public ImmutableArray<BibliographicCreator> Creators { get; init; } = [];

    /// <summary>
    /// The details a newer BookProof keeps for the record, as it wrote them (#428). They have no effect here, and a save writes them back, so a
    /// further detail of a record needs no new version of the citation library. Null when there are none.
    /// </summary>
    [ JsonExtensionData ]
    public Dictionary<string, JsonElement>? Unknown { get; init; }

    /// <summary>The members of version 2 with their CSL variables, in the order of the record.</summary>
    internal static ImmutableArray<( string Name, string Variable, Func<BibliographicMetadata, string?> Read )> Publication { get; } =
    [
        ( nameof( Publisher ), "publisher", metadata => metadata.Publisher ),
        ( nameof( PublisherPlace ), "publisher-place", metadata => metadata.PublisherPlace ),
        ( nameof( Volume ), "volume", metadata => metadata.Volume ),
        ( nameof( Issue ), "issue", metadata => metadata.Issue ),
        ( nameof( Pages ), "page", metadata => metadata.Pages ),
        ( nameof( Series ), "collection-title", metadata => metadata.Series ),
        ( nameof( SeriesNumber ), "collection-number", metadata => metadata.SeriesNumber ),
        ( nameof( Url ), "URL", metadata => metadata.Url ),
        ( nameof( AccessDate ), AccessedVariable, metadata => metadata.AccessDate )
    ];

    /// <summary>The CSL date variable of <see cref="AccessDate"/>; the other members are text.</summary>
    internal const string AccessedVariable = "accessed";

    /// <summary>Whether a build that reads version 1 alone would lose a detail of this record.</summary>
    internal bool StatesPublication => Unknown is { Count: > 0 } || Publication.Any( member => member.Read( this ) is not null );

    /// <summary>The record as version 1 of the citation library keeps it.</summary>
    internal BibliographicMetadata WithoutPublication() => this with
    {
        Publisher = null,
        PublisherPlace = null,
        Volume = null,
        Issue = null,
        Pages = null,
        Series = null,
        SeriesNumber = null,
        Url = null,
        AccessDate = null
    };

    [ JsonIgnore ]
    public bool IsValid => !Creators.IsDefault && Creators.All( creator => creator is { IsValid: true } );

    internal long HistoryBytes => CitationLibrary.TextBytes( Type, Title, Date, Edition, Doi, Isbn, Issn, Language, Container ) +
        Publication.Sum( member => CitationLibrary.TextBytes( member.Read( this ) ) ) +
        ( Unknown?.Sum( member => CitationLibrary.TextBytes( member.Key, member.Value.GetRawText() ) ) ?? 0 ) + Creators.Sum( creator => creator.HistoryBytes );

    public bool Equals( BibliographicMetadata? other ) => other is not null && Type == other.Type && Title == other.Title &&
        Date == other.Date && Edition == other.Edition && Doi == other.Doi && Isbn == other.Isbn && Issn == other.Issn &&
        Language == other.Language && Container == other.Container && Publication.All( field => field.Read( this ) == field.Read( other ) ) &&
        SameUnknown( Unknown, other.Unknown ) && ContentEquality.Same( Creators, other.Creators );

    private static bool SameUnknown( Dictionary<string, JsonElement>? left, Dictionary<string, JsonElement>? right ) => ( left?.Count ?? 0 ) == ( right?.Count ?? 0 ) &&
        ( left is null || left.All( member => right!.TryGetValue( member.Key, out var value ) && JsonElement.DeepEquals( member.Value, value ) ) );

    public override int GetHashCode() =>
        HashCode.Combine( HashCode.Combine( Type, Title, Date, Edition, Doi, Isbn, Issn, Language ), Container, Publisher, Volume, Pages, ContentEquality.Hash( Creators ) );
}

public sealed record BibliographicItem( BibliographicKey Key, BibliographicMetadata Metadata, string? Version = null );
