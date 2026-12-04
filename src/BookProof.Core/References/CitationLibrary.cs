using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>
/// Project-owned references and citation clusters, independent of an account or an online provider. Two libraries are equal
/// when they hold equal references and citation clusters in the same order.
/// </summary>
public sealed record CitationLibrary
{
    public const int CurrentVersion = 1;

    [ JsonRequired ] public int SchemaVersion { get; init; } = CurrentVersion;
    public string? Style { get; init; }
    [ JsonRequired ] public ImmutableArray<BibliographicItem> Items { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<CitationOccurrence> Occurrences { get; init; } = [];

    public bool Equals( CitationLibrary? other ) => other is not null && SchemaVersion == other.SchemaVersion && Style == other.Style &&
        ContentEquality.Same( Items, other.Items ) && ContentEquality.Same( Occurrences, other.Occurrences );

    public override int GetHashCode() => HashCode.Combine( SchemaVersion, Style, ContentEquality.Hash( Items ), ContentEquality.Hash( Occurrences ) );

    /// <summary>Whether both libraries hold the same content; the records compare their arrays by content, so this is equality.</summary>
    public bool HasSameContent( CitationLibrary other ) => Equals( other );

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
