using System.Text.Json.Serialization;

namespace Vipl.BookProof.Core;

/// <summary>
/// The project's works, sources, reference schemes and the coordinates that place their labels in the revision
/// (docs/design/reference-coordinates.md). It is independent of the citation library, whose stable anchors (#383) it reuses. Two
/// libraries are equal when they hold equal entries in the same order.
/// </summary>
public sealed record ReferenceSystemLibrary
{
    /// <summary>Version 2 (#607) adds the provenance of coordinates; version 1 (#606) is read and migrated.</summary>
    public const int CurrentVersion = 2;

    /// <summary>The first format (#606), without provenance.</summary>
    public const int FirstVersion = 1;

    [ JsonRequired ] public int SchemaVersion { get; init; } = CurrentVersion;
    [ JsonRequired ] public ImmutableArray<ReferenceWork> Works { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<ReferenceSource> Sources { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<ReferenceScheme> Schemes { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<ReferenceCoordinate> Coordinates { get; init; } = [];

    /// <summary>Whether the library defines nothing; a project then stores no reference systems at all.</summary>
    [ JsonIgnore ]
    public bool IsEmpty => Works.IsEmpty && Sources.IsEmpty && Schemes.IsEmpty && Coordinates.IsEmpty;

    public bool Equals( ReferenceSystemLibrary? other ) => other is not null && SchemaVersion == other.SchemaVersion && ContentEquality.Same( Works, other.Works ) &&
        ContentEquality.Same( Sources, other.Sources ) && ContentEquality.Same( Schemes, other.Schemes ) && ContentEquality.Same( Coordinates, other.Coordinates );

    public override int GetHashCode() => HashCode.Combine( SchemaVersion, ContentEquality.Hash( Works ), ContentEquality.Hash( Sources ),
        ContentEquality.Hash( Schemes ), ContentEquality.Hash( Coordinates ) );

    public ReferenceScheme? FindScheme( string id ) => Schemes.FirstOrDefault( scheme => scheme.Id == id );

    /// <summary>
    /// Refuses an unsupported version, a duplicate or dangling identity, a scheme whose labels cannot be read back, a source of another
    /// work, a label or alternative its scheme does not accept, a repeated reading, an end anchor without a start anchor and provenance
    /// that names an unknown source or is not well formed.
    /// </summary>
    public void Validate()
    {
        if ( SchemaVersion != CurrentVersion || Works.IsDefault || Sources.IsDefault || Schemes.IsDefault || Coordinates.IsDefault )
        {
            throw new InvalidDataException( ErrorText.InvalidReferenceSystems );
        }

        var works = new HashSet<string>( StringComparer.Ordinal );
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );
        var schemes = new Dictionary<string, ReferenceScheme>( StringComparer.Ordinal );
        var identities = new HashSet<Guid>();
        var invalid = Works.Any( work => work is not { IsValid: true } || !works.Add( work.Id ) ) ||
            Sources.Any( source => source is not { IsValid: true } || !works.Contains( source.Work ) || !sources.TryAdd( source.Id, source.Work ) ) ||
            Schemes.Any( scheme => scheme is not { IsValid: true } || !works.Contains( scheme.Work ) ||
                scheme.Source is { } edition && sources.GetValueOrDefault( edition ) != scheme.Work || !schemes.TryAdd( scheme.Id, scheme ) ) ||
            Coordinates.Any( coordinate => coordinate is null || coordinate.Id == Guid.Empty || !identities.Add( coordinate.Id ) ||
                !schemes.TryGetValue( coordinate.Scheme, out var scheme ) || !IsPlaced( coordinate ) || !HasReadings( coordinate, scheme ) ||
                coordinate.Provenance is { } provenance && !provenance.IsValid( sources.ContainsKey ) );
        if ( invalid )
        {
            throw new InvalidDataException( ErrorText.InvalidReferenceSystems );
        }
    }

    /// <summary>
    /// The coordinates whose label or alternative lies in the locator: a single label matches itself and its subdivisions (514 finds
    /// 514a), a range every label from its start to its end and the end's subdivisions. Labels of free text that differ from both bounds
    /// cannot be ordered and are not matched. More than one match for a single label is a duplicate or a subdivision, not a choice.
    /// </summary>
    public ImmutableArray<ReferenceCoordinate> Find( ReferenceLocator locator )
    {
        ArgumentNullException.ThrowIfNull( locator );
        if ( FindScheme( locator.Scheme ) is not { } scheme || !scheme.Accepts( locator ) )
            return [];

        return [ .. Coordinates.Where( coordinate => coordinate.Scheme == scheme.Id && coordinate.Readings().Any( reading => Within( scheme, locator, reading ) ) ) ];
    }

    /// <summary>Every coordinate as the revision places it, in library order, marking labels repeated within their scheme.</summary>
    public ImmutableArray<ReferenceCoordinateState> Resolve( Book revision )
    {
        ArgumentNullException.ThrowIfNull( revision );
        var repeated = Coordinates
            .GroupBy( coordinate => ( coordinate.Scheme, coordinate.Label ) )
            .Where( group => group.Count() > 1 )
            .Select( group => group.Key )
            .ToHashSet();
        return [ .. Coordinates.Select( coordinate => ReferenceCoordinateState.Place( revision, coordinate, repeated.Contains( ( coordinate.Scheme, coordinate.Label ) ) ) ) ];
    }

    internal long HistoryBytes => Works.Sum( work => work.HistoryBytes ) + Sources.Sum( source => source.HistoryBytes ) +
        Schemes.Sum( scheme => scheme.HistoryBytes ) + Coordinates.Sum( coordinate => coordinate.HistoryBytes );

    /// <summary>The anchors that are new or moved relative to <paramref name="previous"/>, which must resolve where they are saved.</summary>
    internal IEnumerable<CitationAnchor> ChangedAnchors( ReferenceSystemLibrary previous )
    {
        var before = previous.Coordinates.ToDictionary( coordinate => coordinate.Id );
        foreach ( var coordinate in Coordinates )
        {
            before.TryGetValue( coordinate.Id, out var existing );
            if ( coordinate.Anchor is { } anchor && anchor != existing?.Anchor )
            {
                yield return anchor;
            }
            if ( coordinate.End is { } end && end != existing?.End )
            {
                yield return end;
            }
        }
    }

    /// <summary>The library with the anchors <paramref name="move"/> relocates, or null when it moves none.</summary>
    internal ReferenceSystemLibrary? Relocate( Func<CitationAnchor, CitationAnchor?> move )
    {
        var changed = false;
        var coordinates = Coordinates.Select( coordinate =>
        {
            var anchor = coordinate.Anchor is { } first ? move( first ) : null;
            var end = coordinate.End is { } last ? move( last ) : null;
            if ( anchor is null && end is null )
                return coordinate;

            changed = true;
            return coordinate with
            {
                Anchor = anchor ?? coordinate.Anchor,
                End = end ?? coordinate.End
            };
        } ).ToImmutableArray();
        return changed ? this with
        {
            Coordinates = coordinates
        } : null;
    }

    /// <summary>The library with every coordinate unplaced, for a replaced revision whose text the anchors no longer describe.</summary>
    internal ReferenceSystemLibrary Unplaced() => Coordinates.All( coordinate => coordinate.Anchor is null ) ? this : this with
    {
        Coordinates = [ .. Coordinates.Select( coordinate => coordinate with
        {
            Anchor = null,
            End = null
        } ) ]
    };

    private static bool IsPlaced( ReferenceCoordinate coordinate ) => coordinate.Anchor is null ? coordinate.End is null :
        coordinate.Anchor.IsValid && coordinate.End is null or { IsValid: true };

    private static bool HasReadings( ReferenceCoordinate coordinate, ReferenceScheme scheme )
    {
        if ( coordinate.Label is null || coordinate.Alternatives.IsDefault || coordinate.Alternatives.Any( label => label is null ) )
            return false;

        var readings = coordinate.Readings().ToArray();
        return readings.All( scheme.Accepts ) && readings.Distinct().Count() == readings.Length;
    }

    private static bool Within( ReferenceScheme scheme, ReferenceLocator locator, ReferenceLabel label )
    {
        if ( locator.End is not { } end )
            return locator.Start.Contains( label );

        return locator.Start.Contains( label ) || end.Contains( label ) ||
            scheme.Compare( locator.Start, label ) is < 0 && scheme.Compare( label, end ) is < 0;
    }
}
