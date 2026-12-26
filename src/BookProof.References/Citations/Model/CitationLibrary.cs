using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// Project-owned references and citation clusters, independent of an account or an online provider. Two libraries are equal
/// when they hold equal references and citation clusters in the same order.
/// </summary>
public sealed record CitationLibrary : IProjectSection<CitationLibrary>
{
    static string IProjectSection<CitationLibrary>.Entry => "Citations";

    static bool IProjectSection<CitationLibrary>.Manifest => true;

    static CitationLibrary IProjectSection<CitationLibrary>.Read( ImmutableArray<byte> content )
    {
        if ( content.IsDefault )
            return new();
        try
        {
            return JsonSerializer.Deserialize( content.AsSpan(), CitationProjectJson.Default.CitationLibrary )
                ?? throw new InvalidDataException( ReferencesErrors.InvalidCitationLibrary );
        }
        catch ( JsonException error )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidCitationLibrary, error );
        }
    }

    byte[] IProjectSection.Write() => JsonSerializer.SerializeToUtf8Bytes( this, CitationProjectJson.Default.CitationLibrary );

    IProjectSection IProjectSection.Unplaced( BookSide side ) =>
        side == BookSide.Revision && !Occurrences.IsEmpty ? this with
        {
            Occurrences = []
        } : this;

    IProjectSection? IProjectSection.Relocate( Func<CitationAnchor, CitationAnchor?> move )
    {
        if ( Occurrences.IsEmpty )
            return null;
        var occurrences = Occurrences.ToBuilder();
        var changed = false;
        for ( var index = 0; index < occurrences.Count; index ++ )
        {
            if ( move( occurrences[ index ].Anchor ) is not { } anchor )
                continue;

            occurrences[ index ] = occurrences[ index ] with
            {
                Anchor = anchor
            };
            changed = true;
        }
        return changed ? this with
        {
            Occurrences = occurrences.ToImmutable()
        } : null;
    }

    /// <summary>
    /// Version 2 adds the publisher, place, volume, issue, pages, series and address of a record (#428). From version 2 on a record also keeps
    /// details it does not know, so a further detail does not raise the version; a later version is a library that this one cannot keep whole.
    /// </summary>
    public const int CurrentVersion = 2;

    /// <summary>The version of a library whose records state none of those.</summary>
    public const int FirstVersion = 1;

    private readonly int? _unsupportedVersion;

    /// <summary>
    /// The oldest version that holds everything in this library, so a project that needs nothing of version 2 still opens in a build that knows
    /// version 1 alone, and one that does is refused there instead of losing it at the next save. A version read from a file and not known here
    /// is kept for <see cref="Validate"/> to refuse.
    /// </summary>
    [ JsonRequired ]
    public int SchemaVersion
    {
        get => _unsupportedVersion ?? ( !Items.IsDefault && Items.Any( item => item is { Metadata.StatesPublication: true } ) ? CurrentVersion : FirstVersion );
        init => _unsupportedVersion = value is >= FirstVersion and <= CurrentVersion ? null : value;
    }

    /// <summary>The CSL ID of the project's citation style; null until a style is chosen.</summary>
    public string? Style { get; init; }

    /// <summary>The chosen style's info/updated value when it was chosen, so a reopened project can tell that a bundled style changed.</summary>
    public string? StyleVersion { get; init; }

    /// <summary>The CSL locale the project renders citations in; null uses the style's default locale.</summary>
    public string? StyleLocale { get; init; }

    /// <summary>
    /// The CSL source of a style imported from a local file, kept in the project so that it renders offline after reopening on any
    /// computer; null for a bundled style.
    /// </summary>
    public string? CustomStyle { get; init; }

    /// <summary>Saved bibliography heading, placement and explicitly included records (#392, #393); null uses the defaults.</summary>
    public BibliographySettings? Bibliography { get; init; }

    [ JsonRequired ] public ImmutableArray<BibliographicItem> Items { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<CitationOccurrence> Occurrences { get; init; } = [];

    public bool Equals( CitationLibrary? other ) => other is not null && SchemaVersion == other.SchemaVersion && Style == other.Style &&
        StyleVersion == other.StyleVersion && StyleLocale == other.StyleLocale && CustomStyle == other.CustomStyle && Bibliography == other.Bibliography &&
        ContentEquality.Same( Items, other.Items ) && ContentEquality.Same( Occurrences, other.Occurrences );

    public override int GetHashCode() =>
        HashCode.Combine( SchemaVersion, Style, StyleVersion, StyleLocale, CustomStyle?.Length, Bibliography, ContentEquality.Hash( Items ), ContentEquality.Hash( Occurrences ) );

    /// <summary>Whether both libraries hold the same content; the records compare their arrays by content, so this is equality.</summary>
    public bool HasSameContent( CitationLibrary other ) => Equals( other );

    public void Validate()
    {
        if ( SchemaVersion > CurrentVersion )
        {
            throw new InvalidDataException( ErrorText.Format( ReferencesErrors.UnsupportedCitationLibraryVersion, SchemaVersion, CurrentVersion ) );
        }
        if ( SchemaVersion < FirstVersion || Items.IsDefault || Occurrences.IsDefault || !HasValidStyleSettings || Bibliography is { IsValid: false } )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidCitationLibrary );
        }

        var records = new HashSet<BibliographicKey>();
        if ( Items.Any( item => item is not { Key.IsValid: true, Metadata.IsValid: true } || !records.Add( item.Key ) ) ||
            Bibliography?.AdditionalItems.Any( key => !records.Contains( key ) ) == true )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidCitationLibrary );
        }

        var clusterIds = new HashSet<Guid>();
        var invalid = Occurrences.Any( citation => citation is not { Anchor.IsValid: true } || citation.Id == Guid.Empty || !clusterIds.Add( citation.Id ) ||
            !Enum.IsDefined( citation.Ownership ) || citation.Items.IsDefaultOrEmpty ||
            citation.Items.Any( item => item is not { HasValidLocator: true } || !records.Contains( item.Key ) ) );
        if ( invalid )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidCitationLibrary );
        }
    }

    /// <summary>
    /// A style ID is not blank; the version, locale and imported source belong to a chosen style, are not blank either, and the
    /// imported source stays within the processor's style limit.
    /// </summary>
    private bool HasValidStyleSettings
    {
        get
        {
            string?[] settings = [ Style, StyleVersion, StyleLocale, CustomStyle ];
            if ( settings.Any( setting => setting is not null && string.IsNullOrWhiteSpace( setting ) ) )
                return false;
            if ( Style is null )
                return StyleVersion is null && StyleLocale is null && CustomStyle is null;
            return CustomStyle is null || CustomStyle.Length <= CslLimits.MaximumStyleCharacters;
        }
    }

    /// <summary>Logical retained payload, including offline snapshots, item identities and captured citation text.</summary>
    long IProjectSection.HistoryBytes => TextBytes( Style, StyleVersion, StyleLocale, CustomStyle ) + ( Bibliography?.HistoryBytes ?? 0 ) +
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

/// <summary>
/// A member that this version does not know refuses the library, because the next save would delete it; only the details of a record are kept
/// unread (<see cref="BibliographicMetadata.Unknown"/>).
/// </summary>
[ JsonSourceGenerationOptions( WriteIndented = true, PropertyNameCaseInsensitive = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow ) ]
[ JsonSerializable( typeof( CitationLibrary ) ) ]
internal sealed partial class CitationProjectJson : JsonSerializerContext;
