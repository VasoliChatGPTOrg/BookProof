using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>Project-owned references and citation clusters, independent of an account or an online provider.</summary>
public sealed record CitationLibrary
{
    public const int CurrentVersion = 1;

    [ JsonRequired ] public int SchemaVersion { get; init; } = CurrentVersion;
    public string? Style { get; init; }
    [ JsonRequired ] public ImmutableArray<BibliographicItem> Items { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<CitationOccurrence> Occurrences { get; init; } = [];

    public bool HasSameContent( CitationLibrary other ) => this == other ||
        SchemaVersion == other.SchemaVersion && Style == other.Style &&
        Items.Length == other.Items.Length && Occurrences.Length == other.Occurrences.Length &&
        Items.Zip( other.Items ).All( pair => SameRecord( pair.First, pair.Second ) ) &&
        Occurrences.Zip( other.Occurrences ).All( pair => SameCluster( pair.First, pair.Second ) );

    internal static bool SameRecord( BibliographicItem left, BibliographicItem right ) =>
        left == right || left.Key == right.Key && left.Version == right.Version &&
        ( left.Metadata with
        {
            Creators = right.Metadata.Creators
        } ) == right.Metadata &&
        left.Metadata.Creators.SequenceEqual( right.Metadata.Creators );

    private static bool SameCluster( CitationOccurrence left, CitationOccurrence right ) =>
        left == right || ( left with
        {
            Items = right.Items
        } ) == right && left.Items.SequenceEqual( right.Items );

    public void Validate()
    {
        if ( SchemaVersion != CurrentVersion || Items.IsDefault || Occurrences.IsDefault || Style is not null && string.IsNullOrWhiteSpace( Style ) )
        {
            throw new InvalidDataException( ErrorText.InvalidCitationLibrary );
        }

        var records = new HashSet<BibliographicKey>();
        foreach ( var item in Items )
        {
            if ( item is not { Key.IsValid: true, Metadata.IsValid: true } || !records.Add( item.Key ) )
            {
                throw new InvalidDataException( ErrorText.InvalidCitationLibrary );
            }
        }

        var clusterIds = new HashSet<Guid>();
        foreach ( var citation in Occurrences )
        {
            if ( citation is not { Anchor.IsValid: true } || citation.Id == Guid.Empty || !clusterIds.Add( citation.Id ) ||
                !Enum.IsDefined( citation.Ownership ) || citation.Items.IsDefaultOrEmpty ||
                citation.Items.Any( item => item is not { HasValidLocator: true } || !records.Contains( item.Key ) ) )
            {
                throw new InvalidDataException( ErrorText.InvalidCitationLibrary );
            }
        }
    }

    /// <summary>Logical retained payload, including offline snapshots, item identities and captured citation text.</summary>
    internal long HistoryBytes => TextBytes( Style ) +
        Items.Sum( item => item.Key.HistoryBytes + item.Metadata.HistoryBytes + TextBytes( item.Version ) ) +
        Occurrences.Sum( citation => Unsafe.SizeOf<Guid>() + Unsafe.SizeOf<CitationOwnership>() + sizeof( int ) +
            TextBytes( citation.Anchor.Path, citation.Anchor.ElementId, citation.Anchor.Text ) +
            citation.Items.Sum( item => item.HistoryBytes ) );

    internal static long TextBytes( params ReadOnlySpan<string?> fields )
    {
        long bytes = 0;
        foreach ( var text in fields )
        {
            bytes += ( long ) ( text?.Length ?? 0 ) * sizeof( char );
        }
        return bytes;
    }
}
