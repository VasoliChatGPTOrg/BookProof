using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>
/// A place in the committed revision source: the spine document by its reading-order index and path, and an offset in its XHTML
/// source. It depends on the text alone, never on reflow, fonts, zoom, the reading view or a print profile (#608).
/// </summary>
public sealed record ReferencePlace( int Document, string Path, int Offset )
{
    /// <summary>Whether this place comes before the other in reading order.</summary>
    public bool Before( ReferencePlace other ) => Document != other.Document ? Document < other.Document : Offset < other.Offset;
}

/// <summary>
/// The text a placed coordinate labels: from its anchor to its explicit end or, for a milestone, to the next coordinate of its scheme
/// in reading order (the end of the book after the last one). <paramref name="Exact"/> is false when the anchored text is not written
/// in the source as it reads, so the start is its whole element.
/// </summary>
public sealed record ReferenceExtent( ReferenceCoordinateState State, ReferencePlace Start, ReferencePlace End, bool Exact )
{
    public ReferenceCoordinate Coordinate => State.Coordinate;

    /// <summary>Whether a reader cannot rely on the label: another coordinate of the scheme has it, or it has other readings.</summary>
    public bool Ambiguous => State.Duplicate || State.Uncertain;

    /// <summary>Where a marker before the labelled text goes in the source: the anchored text, or the start of its element's content.</summary>
    internal int MarkerOffset { get; init; }

    /// <summary>Where a marker after an explicit range's last characters goes in the source; null for a milestone or an end not written as it reads.</summary>
    internal int? EndMarkerOffset { get; init; }
}

/// <summary>
/// The placed coordinates of one scheme in reading order with their extents (#608). It is built from the committed revision and the
/// reference systems only, so canonical locators stay the same under reflow, font and zoom changes, the reading position and any print
/// profile; generated print page numbers and the book's own source page markers are separate systems. Coordinates that do not resolve
/// are kept with their state and never placed by guess. A map of the read-only original (#609) places that side's coordinates in the
/// original in the same way.
/// </summary>
public sealed class ReferenceMap
{
    private ReferenceMap( ReferenceScheme scheme, BookSide side, ImmutableArray<ReferenceExtent> extents, ImmutableArray<ReferenceCoordinateState> unresolved )
    {
        Scheme = scheme;
        Side = side;
        Extents = extents;
        Unresolved = unresolved;
    }

    public ReferenceScheme Scheme { get; }

    /// <summary>The text whose coordinates the map places.</summary>
    private BookSide Side { get; }

    /// <summary>The placed coordinates ordered by their start, ties in library order.</summary>
    public ImmutableArray<ReferenceExtent> Extents { get; }

    /// <summary>The scheme's coordinates that are unplaced, missing, changed or ambiguous in the revision.</summary>
    public ImmutableArray<ReferenceCoordinateState> Unresolved { get; }

    /// <summary>Places every revision coordinate of the scheme in the committed revision; reads each document's source once.</summary>
    public static ReferenceMap Build( Book revision, ReferenceSystemLibrary library, string scheme, CancellationToken ct = default ) =>
        Build( revision, BookSide.Revision, library, scheme, ct );

    /// <summary>Places every coordinate of the scheme on <paramref name="side"/> in that side's committed book; reads each document once.</summary>
    public static ReferenceMap Build( Book book, BookSide side, ReferenceSystemLibrary library, string scheme, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( library );
        return new Builder( book, side, library, ct ).ForScheme( scheme );
    }

    /// <summary>One operation on one committed book side. Resolve its anchors once and parse each source document at most once.</summary>
    internal sealed class Builder( Book book, BookSide side, ReferenceSystemLibrary library, CancellationToken ct )
    {
        private readonly CitationSourceMap _sources = new( book, ct );
        private readonly Dictionary<string, ReferenceMap> _maps = new( StringComparer.Ordinal );
        private Dictionary<string, int>? _documents;
        private ILookup<string, ReferenceCoordinateState>? _states;

        internal ImmutableArray<ReferenceMap> All() => [ .. library.Schemes.Select( scheme => ForScheme( scheme.Id ) ) ];

        internal ReferenceMap ForScheme( string scheme )
        {
            ct.ThrowIfCancellationRequested();
            if ( _maps.TryGetValue( scheme, out var cached ) )
                return cached;

            var definition = library.FindScheme( scheme ) ?? throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeUnavailable );
            _documents ??= book.Documents
                .Select( ( document, index ) => ( document.Path, index ) )
                .ToDictionary( entry => entry.Path, entry => entry.index, StringComparer.Ordinal );
            _states ??= library.Resolve( book, side ).ToLookup( state => state.Coordinate.Scheme, StringComparer.Ordinal );
            List<Placement> placed = [];
            List<ReferenceCoordinateState> unresolved = [];
            foreach ( var state in _states[ definition.Id ] )
            {
                ct.ThrowIfCancellationRequested();
                if ( state.Status != ReferenceCoordinateStatus.Resolved || _sources.Place( state.Start!, state.Coordinate.Anchor! ) is not { } start )
                {
                    unresolved.Add( state );
                    continue;
                }

                var finish = state is { End: { } last, Coordinate.End: { } anchor } ? _sources.Place( last, anchor ) : null;
                var end = finish is null ? null : new ReferencePlace( _documents[ finish.Path ], finish.Path, finish.Offset + finish.Length );
                placed.Add( new( state,
                    new( _documents[ start.Path ], start.Path, start.Offset ),
                    end,
                    start.Exact,
                    start.Exact ? start.Offset : start.ContentStart,
                    finish is { Exact: true } ? finish.Offset + finish.Length : null ) );
            }

            var extents = CompleteMilestones( placed, book, ct );
            var map = new ReferenceMap( definition, side, extents, [ .. unresolved ] );
            _maps.Add( definition.Id, map );
            return map;
        }
    }

    private readonly record struct Placement( ReferenceCoordinateState State, ReferencePlace Start, ReferencePlace? End, bool Exact, int Marker, int? EndMarker );

    private static ImmutableArray<ReferenceExtent> CompleteMilestones( List<Placement> placed, Book book, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( placed.Count == 0 )
            return [];

        // OrderBy is stable. Keep library order for equal starts and give them the same next distinct boundary.
        var ordered = placed.OrderBy( entry => entry.Start.Document ).ThenBy( entry => entry.Start.Offset ).ToArray();
        var last = book.Documents[ ^ 1 ].Path;
        var boundary = new ReferencePlace( book.Documents.Count - 1, last, book.GetDocumentSource( last ).Length );
        var extents = ImmutableArray.CreateBuilder<ReferenceExtent>( ordered.Length );
        extents.Count = ordered.Length;
        for ( var index = ordered.Length - 1; index >= 0; index -- )
        {
            ct.ThrowIfCancellationRequested();
            var entry = ordered[ index ];
            if ( index + 1 < ordered.Length && entry.Start.Before( ordered[ index + 1 ].Start ) )
            {
                boundary = ordered[ index + 1 ].Start;
            }

            extents[ index ] = new( entry.State, entry.Start, entry.End ?? boundary, entry.Exact )
            {
                MarkerOffset = entry.Marker,
                EndMarkerOffset = entry.EndMarker
            };
        }

        return extents.MoveToImmutable();
    }

    /// <summary>The place of a source offset in a spine document of the revision, or null for a resource outside the spine.</summary>
    public static ReferencePlace? PlaceOf( Book revision, string path, int offset )
    {
        ArgumentNullException.ThrowIfNull( revision );
        for ( var index = 0; index < revision.Documents.Count; index ++ )
        {
            if ( revision.Documents[ index ].Path == path )
                return new( index, path, offset );
        }

        return null;
    }

    /// <summary>The coordinates whose text holds the place, innermost (latest start) first; empty before the first or in a gap.</summary>
    public ImmutableArray<ReferenceExtent> At( ReferencePlace place ) => [ .. Extents
        .Where( extent => !place.Before( extent.Start ) && place.Before( extent.End ) )
        .Reverse() ];

    /// <summary>
    /// Finds a locator: every placed coordinate whose label or alternative lies in it. A label that only an unplaced or unresolved
    /// coordinate has is reported as unresolved, one that no coordinate has as missing; a duplicate or uncertain label (of a range: of a
    /// bound), or a range whose bound is not placed, is reported rather than narrowed to one place.
    /// </summary>
    public ReferenceLookup Locate( ReferenceSystemLibrary library, ReferenceLocator locator )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( locator );
        var matches = library.Find( locator )
            .Where( coordinate => coordinate.Side == Side )
            .Select( coordinate => coordinate.Id )
            .ToHashSet();
        var places = Extents.Where( extent => matches.Contains( extent.Coordinate.Id ) ).ToImmutableArray();
        var unresolved = Unresolved.Where( state => matches.Contains( state.Coordinate.Id ) ).ToImmutableArray();
        var status = matches.Count == 0 ? ReferenceLookupStatus.Missing
            : places.IsEmpty ? ReferenceLookupStatus.Unresolved
            : places.Any( extent => extent.Ambiguous && ( locator.End is not { } last || Bound( extent, locator.Start ) || Bound( extent, last ) ) ) ? ReferenceLookupStatus.Ambiguous
            : locator.End is { } end && !( Placed( locator.Start ) && Placed( end ) ) ? ReferenceLookupStatus.Incomplete
            : ReferenceLookupStatus.Found;
        return new( Scheme, locator, status, places, unresolved );

        bool Placed( ReferenceLabel bound ) => places.Any( extent => Bound( extent, bound ) );

        static bool Bound( ReferenceExtent extent, ReferenceLabel bound ) => extent.Coordinate.Readings().Any( bound.Contains );
    }

    /// <summary>
    /// The locator of the text between two places of one selection: the coordinate that holds its first character and the one that holds
    /// its last, as one label when they are the same and otherwise as a range at the depth they share. Null when the selection starts
    /// before the first coordinate or in a gap between explicit ranges.
    /// </summary>
    public ReferenceCitation? Cite( ReferencePlace start, ReferencePlace end )
    {
        ArgumentNullException.ThrowIfNull( start );
        ArgumentNullException.ThrowIfNull( end );
        var last = end.Before( start ) || end == start ? start : end with
        {
            Offset = end.Offset - 1
        };
        if ( At( start ).FirstOrDefault() is not { } first || At( last ).FirstOrDefault() is not { } final )
            return null;

        var depth = Math.Min( first.Coordinate.Label.Values.Length, final.Coordinate.Label.Values.Length );
        var from = new ReferenceLabel( first.Coordinate.Label.Values[ .. depth ] );
        var to = new ReferenceLabel( final.Coordinate.Label.Values[ .. depth ] );
        ReferenceLocator locator = from == to ? new( Scheme.Id, from ) : new( Scheme.Id, from, to );
        if ( !Scheme.Accepts( locator ) )
            return null;

        return new( Scheme, locator, first.Ambiguous || final.Ambiguous );
    }
}

/// <summary>What a lookup of a locator found.</summary>
public enum ReferenceLookupStatus
{
    /// <summary>Every matching coordinate is placed and unambiguous; the text runs from the first match to the end of the last.</summary>
    Found,

    /// <summary>A matching label is repeated in the scheme or has other readings; every place is offered, none is chosen.</summary>
    Ambiguous,

    /// <summary>A range bound has no placed coordinate, so the range's extent is not known.</summary>
    Incomplete,

    /// <summary>Coordinates have the label, but none is placed in the revision.</summary>
    Unresolved,

    /// <summary>No coordinate of the scheme has the label.</summary>
    Missing
}

/// <summary>The places of a locator in one scheme, with the coordinates that match it but are not placed.</summary>
public sealed record ReferenceLookup( ReferenceScheme Scheme, ReferenceLocator Locator, ReferenceLookupStatus Status, ImmutableArray<ReferenceExtent> Places,
    ImmutableArray<ReferenceCoordinateState> Unresolved )
{
    /// <summary>The text the locator names when it was found: from the first match's start to the last end.</summary>
    public ( ReferencePlace Start, ReferencePlace End )? Span => Status == ReferenceLookupStatus.Found
        ? ( Places.Aggregate( Places[ 0 ].Start, ( first, extent ) => extent.Start.Before( first ) ? extent.Start : first ),
            Places.Aggregate( Places[ 0 ].End, ( last, extent ) => last.Before( extent.End ) ? extent.End : last ) )
        : null;
}

/// <summary>A selection's locator in one scheme; Ambiguous when a label it uses is repeated or uncertain.</summary>
public sealed record ReferenceCitation( ReferenceScheme Scheme, ReferenceLocator Locator, bool Ambiguous )
{
    public string Text => Scheme.Format( Locator );
}
