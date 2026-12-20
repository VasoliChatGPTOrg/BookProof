using System.Text.Json.Serialization;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// The project's works, sources, reference schemes and the coordinates that place their labels in the revision
/// (docs/design/reference-coordinates.md), and the correspondences a person confirmed between locators of different schemes (#609). It is
/// independent of the citation library, whose stable anchors (#383) it reuses. Two libraries are equal when they hold equal entries in
/// the same order.
/// </summary>
public sealed record ReferenceSystemLibrary : IProjectSection<ReferenceSystemLibrary>
{
    static string IProjectSection<ReferenceSystemLibrary>.Entry => ReferenceSystemFile.ArchiveEntry;

    static ReferenceSystemLibrary IProjectSection<ReferenceSystemLibrary>.Read( ImmutableArray<byte> content ) =>
        content.IsDefault ? new() : ReferenceSystemFile.Read( [ .. content ] );

    byte[]? IProjectSection.Write() => IsEmpty ? null : ReferenceSystemFile.Write( this );

    /// <summary>
    /// Version 5 (#686) adds the scan rectangle of a label's provenance; versions 1 (#606), 2 (#607), 3 (#609) and 4 (#686) are read and
    /// migrated.
    /// </summary>
    public const int CurrentVersion = 5;

    /// <summary>
    /// The format of the #686 source identifiers and parallel relations of a correspondence between two works, without scan rectangles.
    /// </summary>
    public const int IdentifierVersion = 4;

    /// <summary>The format of #609, with sides and correspondences but without source identifiers.</summary>
    public const int CorrespondenceVersion = 3;

    /// <summary>The first format (#606), without provenance.</summary>
    public const int FirstVersion = 1;

    /// <summary>The format of #607, with provenance but without sides and correspondences.</summary>
    public const int ProvenanceVersion = 2;

    [ JsonRequired ] public int SchemaVersion { get; init; } = CurrentVersion;
    [ JsonRequired ] public ImmutableArray<ReferenceWork> Works { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<ReferenceSource> Sources { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<ReferenceScheme> Schemes { get; init; } = [];
    [ JsonRequired ] public ImmutableArray<ReferenceCoordinate> Coordinates { get; init; } = [];
    public ImmutableArray<ReferenceCorrespondence> Correspondences { get; init; } = [];

    /// <summary>Whether the library defines nothing; a project then stores no reference systems at all.</summary>
    [ JsonIgnore ]
    public bool IsEmpty => Works.IsEmpty && Sources.IsEmpty && Schemes.IsEmpty && Coordinates.IsEmpty && Correspondences.IsEmpty;

    public bool Equals( ReferenceSystemLibrary? other ) => other is not null && SchemaVersion == other.SchemaVersion && ContentEquality.Same( Works, other.Works ) &&
        ContentEquality.Same( Sources, other.Sources ) && ContentEquality.Same( Schemes, other.Schemes ) && ContentEquality.Same( Coordinates, other.Coordinates ) &&
        ContentEquality.Same( Correspondences, other.Correspondences );

    public override int GetHashCode() => HashCode.Combine( SchemaVersion, ContentEquality.Hash( Works ), ContentEquality.Hash( Sources ),
        ContentEquality.Hash( Schemes ), ContentEquality.Hash( Coordinates ), ContentEquality.Hash( Correspondences ) );

    public ReferenceScheme? FindScheme( string id ) => Schemes.FirstOrDefault( scheme => scheme.Id == id );

    /// <summary>
    /// Refuses an unsupported version, a duplicate or dangling identity, a scheme whose labels cannot be read back, a source of another
    /// work, a label or alternative its scheme does not accept, a repeated reading, an end anchor without a start anchor and provenance
    /// that names an unknown source or is not well formed, a coordinate of an unknown side, and a correspondence that is not valid
    /// (<see cref="ReferenceCorrespondence.IsValid"/>) or repeats another.
    /// </summary>
    public void Validate()
    {
        if ( SchemaVersion != CurrentVersion || Works.IsDefault || Sources.IsDefault || Schemes.IsDefault || Coordinates.IsDefault || Correspondences.IsDefault )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidReferenceSystems );
        }

        var works = new HashSet<string>( StringComparer.Ordinal );
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );
        var schemes = new Dictionary<string, ReferenceScheme>( StringComparer.Ordinal );
        var identities = new HashSet<Guid>();
        var invalid = Works.Any( work => work is not { IsValid: true } || !works.Add( work.Id ) ) ||
            Sources.Any( source => source is not { IsValid: true } || !works.Contains( source.Work ) || !sources.TryAdd( source.Id, source.Work ) ) ||
            Schemes.Any( scheme => scheme is not { IsValid: true } || !works.Contains( scheme.Work ) ||
                scheme.Source is { } edition && sources.GetValueOrDefault( edition ) != scheme.Work || !schemes.TryAdd( scheme.Id, scheme ) ) ||
            Coordinates.Any( InvalidCoordinate );
        HashSet<( ReferenceLocator, ReferenceLocator )> pairs = [];
        invalid = invalid || Correspondences.Any( InvalidCorrespondence );
        if ( invalid )
        {
            throw new InvalidDataException( ReferencesErrors.InvalidReferenceSystems );
        }

        return;

        bool InvalidCoordinate( ReferenceCoordinate? coordinate ) => coordinate is null || coordinate.Id == Guid.Empty ||
            !identities.Add( coordinate.Id ) || !Enum.IsDefined( coordinate.Side ) || !schemes.TryGetValue( coordinate.Scheme, out var scheme ) ||
            !IsPlaced( coordinate ) || !HasReadings( coordinate, scheme ) || coordinate.Provenance is { } provenance && !provenance.IsValid( sources.ContainsKey );

        bool InvalidCorrespondence( ReferenceCorrespondence? correspondence ) => correspondence is null || !identities.Add( correspondence.Id ) ||
            !correspondence.IsValid( schemes.GetValueOrDefault, sources.ContainsKey ) || !pairs.Add( correspondence.Pair );
    }

    /// <summary>
    /// The coordinates whose label or alternative lies in the locator: a single label matches itself and its subdivisions (514 finds
    /// 514a), a range every label from its start to its end and the end's subdivisions. Labels of free text that differ from both bounds
    /// cannot be ordered and are not matched. More than one match for a single label is a duplicate or a subdivision, not a choice.
    /// Coordinates of every side are found; a lookup in one text keeps those of its side.
    /// </summary>
    public ImmutableArray<ReferenceCoordinate> Find( ReferenceLocator locator )
    {
        ArgumentNullException.ThrowIfNull( locator );
        if ( FindScheme( locator.Scheme ) is not { } scheme || !scheme.Accepts( locator ) )
            return [];

        return [ .. Coordinates.Where( coordinate => coordinate.Scheme == scheme.Id && coordinate.Readings().Any( reading => Within( scheme, locator, reading ) ) ) ];
    }

    /// <summary>
    /// Every coordinate of one side as <paramref name="text"/>, that side's book, places it, in library order, marking labels repeated
    /// within their scheme on that side. The same label on the revision and on the original is not a repetition: they are two texts.
    /// </summary>
    public ImmutableArray<ReferenceCoordinateState> Resolve( Book text, BookSide side = BookSide.Revision )
    {
        ArgumentNullException.ThrowIfNull( text );
        var coordinates = Coordinates.Where( coordinate => coordinate.Side == side ).ToArray();
        var repeated = coordinates
            .GroupBy( coordinate => ( coordinate.Scheme, coordinate.Label ) )
            .Where( group => group.Count() > 1 )
            .Select( group => group.Key )
            .ToHashSet();
        return [ .. coordinates.Select( coordinate => ReferenceCoordinateState.Place( text, coordinate, repeated.Contains( ( coordinate.Scheme, coordinate.Label ) ) ) ) ];
    }

    long IProjectSection.HistoryBytes => Works.Sum( work => work.HistoryBytes ) + Sources.Sum( source => source.HistoryBytes ) +
        Schemes.Sum( scheme => scheme.HistoryBytes ) + Coordinates.Sum( coordinate => coordinate.HistoryBytes ) +
        Correspondences.Sum( correspondence => correspondence.HistoryBytes );

    /// <summary>
    /// The anchors that are new or moved relative to <paramref name="previous"/>, with the side whose text they must resolve in where they
    /// are saved.
    /// </summary>
    internal IEnumerable<( BookSide Side, CitationAnchor Anchor )> ChangedAnchors( ReferenceSystemLibrary previous )
    {
        var before = previous.Coordinates.ToDictionary( coordinate => coordinate.Id );
        foreach ( var coordinate in Coordinates )
        {
            before.TryGetValue( coordinate.Id, out var existing );
            var moved = existing is null || existing.Side != coordinate.Side;
            if ( coordinate.Anchor is { } anchor && ( moved || anchor != existing!.Anchor ) )
            {
                yield return ( coordinate.Side, anchor );
            }
            if ( coordinate.End is { } end && ( moved || end != existing!.End ) )
            {
                yield return ( coordinate.Side, end );
            }
        }
    }

    /// <summary>
    /// The library with the revision anchors <paramref name="move"/> relocates after a rename or split of the revision, or null when it
    /// moves none; the original is read-only and its anchors stay.
    /// </summary>
    IProjectSection? IProjectSection.Relocate( Func<CitationAnchor, CitationAnchor?> move )
    {
        var changed = false;
        var coordinates = Coordinates.Select( coordinate =>
        {
            if ( coordinate.Side != BookSide.Revision )
                return coordinate;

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

    /// <summary>The library with every coordinate of the side unplaced, for a replaced book whose text the anchors no longer describe.</summary>
    IProjectSection IProjectSection.Unplaced( BookSide side ) => Coordinates.All( coordinate => coordinate.Side != side || coordinate.Anchor is null ) ? this : this with
    {
        Coordinates = [ .. Coordinates.Select( coordinate => coordinate.Side != side ? coordinate : coordinate with
        {
            Anchor = null,
            End = null
        } ) ]
    };

    private static bool IsPlaced( ReferenceCoordinate coordinate ) => coordinate.Anchor is null ? coordinate.End is null :
        coordinate.Anchor.IsValid && coordinate.End is null or { IsValid: true };

    private static bool HasReadings( ReferenceCoordinate coordinate, ReferenceScheme scheme )
    {
        if ( !HaveLabels( coordinate.Label, coordinate.Alternatives ) )
            return false;

        var readings = coordinate.Readings().ToArray();
        return readings.All( scheme.Accepts ) && readings.Distinct().Count() == readings.Length;
    }

    private static bool HaveLabels( ReferenceLabel? label, ImmutableArray<ReferenceLabel> alternatives ) =>
        !MissingLabel( label ) && !alternatives.IsDefault && !alternatives.Any( MissingLabel );

    private static bool MissingLabel( ReferenceLabel? label ) => label is null;

    /// <summary>Whether two locators of one scheme share a label: one starts within the other.</summary>
    public static bool Overlap( ReferenceScheme scheme, ReferenceLocator left, ReferenceLocator right ) =>
        Within( scheme, left, right.Start ) || Within( scheme, right, left.Start );

    private static bool Within( ReferenceScheme scheme, ReferenceLocator locator, ReferenceLabel label )
    {
        if ( locator.End is not { } end )
            return locator.Start.Contains( label );

        return locator.Start.Contains( label ) || end.Contains( label ) ||
            scheme.Compare( locator.Start, label ) is < 0 && scheme.Compare( label, end ) is < 0;
    }
}
