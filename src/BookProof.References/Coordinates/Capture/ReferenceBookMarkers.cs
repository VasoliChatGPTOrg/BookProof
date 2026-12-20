using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>One page of the book's own pagination as a capture took it: what was done, how it was placed and the coordinate concerned.</summary>
public sealed record PageMarkerResult( SourcePage Page, ScanMarkerOutcome Outcome, ReferenceCaretStatus Placement, Guid Coordinate );

/// <summary>
/// One reference marker of an export as a capture took it. <paramref name="End"/> is how the end of an explicit range was placed, or
/// null for a marker without an end marker; a range whose end is not placed is captured as a milestone.
/// </summary>
public sealed record ExportMarkerResult( ExportedReference Marker, ScanMarkerOutcome Outcome, ReferenceCaretStatus Placement, Guid Coordinate, ReferenceCaretStatus? End = null );

/// <summary>
/// The library after a capture from the markers a book carries: what happened to each page and to each reference marker of the scheme,
/// the pages and reference markers whose label the scheme cannot read, and the reference markers that name another scheme and are not
/// pages of the book.
/// </summary>
public sealed record BookMarkerCaptureResult( ReferenceSystemLibrary Library, ImmutableArray<PageMarkerResult> Pages, ImmutableArray<SourcePage> Unreadable )
{
    public ImmutableArray<ExportMarkerResult> References { get; init; } = [];
    public ImmutableArray<ExportedReference> UnreadableReferences { get; init; } = [];
    public ImmutableArray<ExportedReference> OtherSchemes { get; init; } = [];

    public int Count( ScanMarkerOutcome outcome ) => Pages.Count( page => page.Outcome == outcome ) + References.Count( marker => marker.Outcome == outcome );

    /// <summary>The labels added without a place.</summary>
    public int Unplaced => Pages.Count( page => page.Outcome == ScanMarkerOutcome.Added && page.Placement != ReferenceCaretStatus.Placed ) +
        References.Count( marker => marker.Outcome == ScanMarkerOutcome.Added && marker.Placement != ReferenceCaretStatus.Placed );

    /// <summary>The explicit ranges added as milestones because the end marker's place could not be anchored.</summary>
    public int EndsLost => References.Count( marker => marker is { Outcome: ScanMarkerOutcome.Added, Placement: ReferenceCaretStatus.Placed, End: not null and not ReferenceCaretStatus.Placed } );
}

/// <summary>
/// Capture from the markers a book already carries (#686): its page-break markers and page-list targets (from #607's open point; the
/// pages are read by #435's <see cref="SourcePages"/>) and the reference markers an export wrote (#608's open point, read by
/// <see cref="ReferenceExport.Read"/>). Each label the chosen scheme reads becomes an observed coordinate on the book's side, anchored by
/// the text after its marker (or at the start of a listed element's text) through <see cref="ReferenceCaretAnchors"/>, with the label as
/// written as its evidence. A reference marker is taken only when it names the chosen scheme; nothing is guessed for another scheme's
/// marker. Its end marker anchors the last words before it, so an explicit range returns as a range, and the other readings an
/// uncertain marker shows return as alternatives. A page break that is also a reference marker of the scheme is taken once, as the
/// reference marker. As for a scan, nothing is overwritten: a coordinate of the scheme already at the place is reported as captured
/// before, confirmed or conflicting, an unplaceable label stays unplaced, and the book is only read.
/// </summary>
public static class ReferenceBookMarkers
{
    public static BookMarkerCaptureResult Capture( ReferenceSystemLibrary library, Book book, BookSide side, string scheme, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( book );
        var definition = library.FindScheme( scheme ) ?? throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeNotFound );
        Capturing capture = new( library, book, side, definition, ct );
        var written = ReferenceExport.Read( book );
        var references = ImmutableArray.CreateBuilder<ExportMarkerResult>();
        var unreadableReferences = ImmutableArray.CreateBuilder<ExportedReference>();
        HashSet<( string Path, string Id )> taken = [];
        foreach ( var marker in written.Where( marker => marker.Scheme == definition.Id ) )
        {
            ct.ThrowIfCancellationRequested();
            taken.Add( ( marker.Path, marker.Id ) );
            if ( definition.Parse( marker.Label ) is not { } label )
            {
                unreadableReferences.Add( marker );
                continue;
            }

            references.Add( capture.Take( marker, label ) );
        }

        var pages = ImmutableArray.CreateBuilder<PageMarkerResult>();
        var unreadable = ImmutableArray.CreateBuilder<SourcePage>();
        foreach ( var page in SourcePages.Read( book ).Pages.Where( page => page.ElementId is not { } id || !taken.Contains( ( page.Path, id ) ) ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( definition.Parse( page.Label ) is not { } label )
            {
                unreadable.Add( page );
                continue;
            }

            pages.Add( capture.Take( page, label ) );
        }

        return new( capture.Library, pages.ToImmutable(), unreadable.ToImmutable() )
        {
            References = references.ToImmutable(),
            UnreadableReferences = unreadableReferences.ToImmutable(),
            OtherSchemes = [ .. written.Where( marker => marker.Scheme != definition.Id && !marker.PageBreak ) ]
        };
    }

    /// <summary>
    /// The coordinates of one capture as they grow, and the body elements of the documents read for it. Owns the rule both kinds of
    /// marker share: a written label is added as an observed coordinate, or reported against the coordinate already at its place.
    /// </summary>
    private sealed class Capturing( ReferenceSystemLibrary library, Book book, BookSide side, ReferenceScheme scheme, CancellationToken ct )
    {
        private readonly ImmutableArray<ReferenceCoordinate>.Builder _coordinates = library.Coordinates.ToBuilder();
        private readonly Dictionary<string, SourceElement[]> _elements = new( StringComparer.Ordinal );

        public ReferenceSystemLibrary Library => library with
        {
            Coordinates = _coordinates.ToImmutable()
        };

        /// <summary>A page starts after its marker, whose own text is the printed label, or at the start of a listed element's text.</summary>
        public PageMarkerResult Take( SourcePage page, ReferenceLabel label )
        {
            var elements = Elements( page.Path );
            var element = elements.FirstOrDefault( candidate => candidate.Start == page.Offset ) ??
                ( page.ElementId is { } id ? elements.FirstOrDefault( candidate => candidate.Id == id ) : null );
            var placement = element is null ? new( ReferenceCaretStatus.NoText )
                : element.IsPageMarker ? After( page.Path, element )
                : ReferenceCaretAnchors.At( book, page.Path, book.GetDocumentSource( page.Path ), element.OpenEnd, elements );
            var ( outcome, coordinate ) = Record( label, page.Label, placement.Anchor, null, [] );
            return new( page, outcome, placement.Status, coordinate );
        }

        /// <summary>
        /// A reference starts after its marker and, as an explicit range, ends with the last words before its end marker. A range
        /// needs both places, so an unplaced start or end leaves a milestone or an unplaced label.
        /// </summary>
        public ExportMarkerResult Take( ExportedReference marker, ReferenceLabel label )
        {
            var placement = Marker( marker.Path, marker.Id ) is { } element ? After( marker.Path, element ) : new( ReferenceCaretStatus.NoText );
            var end = marker is not { EndPath: { } path, EndId: { } id } ? null
                : Marker( path, id ) is { } last ? Before( path, last )
                : new( ReferenceCaretStatus.NoText );
            ImmutableArray<ReferenceLabel> alternatives = [ .. marker.Alternatives
                .Select( scheme.Parse )
                .OfType<ReferenceLabel>()
                .Where( reading => reading != label )
                .Distinct() ];
            var ( outcome, coordinate ) = Record( label, marker.Label, placement.Anchor, placement.Anchor is null ? null : end?.Anchor, alternatives );
            return new( marker, outcome, placement.Status, coordinate, end?.Status );
        }

        private ( ScanMarkerOutcome Outcome, Guid Coordinate ) Record( ReferenceLabel label, string written, CitationAnchor? anchor, CitationAnchor? end, ImmutableArray<ReferenceLabel> alternatives )
        {
            var there = _coordinates.FirstOrDefault( coordinate => coordinate.Side == side && coordinate.Scheme == scheme.Id &&
                ( anchor is not null ? ReferenceCapture.SamePlace( coordinate.Anchor, anchor ) : coordinate.Anchor is null && FromMarker( coordinate, written ) ) );
            if ( there is not null )
            {
                var outcome = !there.Readings().Contains( label ) ? ScanMarkerOutcome.Conflict
                    : FromMarker( there, written ) ? ScanMarkerOutcome.AlreadyCaptured
                    : ScanMarkerOutcome.Confirmed;
                return ( outcome, there.Id );
            }

            ReferenceCoordinate added = new( Guid.NewGuid(), scheme.Id, label, anchor, end )
            {
                Side = side,
                Alternatives = alternatives,
                Provenance = new( ReferenceCertainty.Observed )
                {
                    Source = scheme.Source,
                    Evidence = written
                }
            };
            _coordinates.Add( added );
            return ( ScanMarkerOutcome.Added, added.Id );
        }

        /// <summary>
        /// The anchor of the text after a marker. Reference markers that follow it directly are passed over, so that a label is anchored
        /// by the book's text and never by the visible label of the next marker.
        /// </summary>
        private ReferenceCaretPlacement After( string path, SourceElement marker )
        {
            var elements = Elements( path );
            var offset = marker.End;
            while ( elements.FirstOrDefault( element => element.Start == offset && IsReferenceMarker( element ) ) is { } next )
            {
                offset = next.End;
            }

            return ReferenceCaretAnchors.At( book, path, book.GetDocumentSource( path ), offset, elements );
        }

        /// <summary>The anchor of the text that ends at an end marker, quoted from the text after the last reference marker before it.</summary>
        private ReferenceCaretPlacement Before( string path, SourceElement end )
        {
            var elements = Elements( path );
            var floor = elements
                .Where( element => element.End <= end.Start && IsReferenceMarker( element ) )
                .Select( element => element.End )
                .DefaultIfEmpty()
                .Max();
            return ReferenceCaretAnchors.Before( book, path, book.GetDocumentSource( path ), end.Start, floor, elements );
        }

        /// <summary>The element of a read reference marker: the only body element with its ID, which a reference export writes.</summary>
        private SourceElement? Marker( string path, string id ) =>
            id.Length > 0 && Elements( path ).Where( element => element.Id == id && IsReferenceMarker( element ) ).Take( 2 ).ToArray() is [ var only ] ? only : null;

        private static bool IsReferenceMarker( SourceElement element ) => element.Attribute( ReferenceExport.SchemeAttribute, "" ) is not null;

        /// <summary>Whether a coordinate records this label as read from the book's markup: observed, without a scan, with the label as written.</summary>
        private static bool FromMarker( ReferenceCoordinate coordinate, string written ) =>
            coordinate.Provenance is { Certainty: ReferenceCertainty.Observed, Scan: null } provenance && provenance.Evidence == written;

        private SourceElement[] Elements( string path )
        {
            if ( _elements.TryGetValue( path, out var elements ) )
                return elements;
            elements = [ .. SourceXml.Read( book.GetDocumentSource( path ), ct ).Where( element => element.InBody ) ];
            _elements.Add( path, elements );

            return elements;
        }
    }
}
