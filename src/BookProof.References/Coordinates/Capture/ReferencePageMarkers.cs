using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>One page of the book's own pagination as a capture took it: what was done, how it was placed and the coordinate concerned.</summary>
public sealed record PageMarkerResult( SourcePage Page, ScanMarkerOutcome Outcome, ReferenceCaretStatus Placement, Guid Coordinate );

/// <summary>The library after a capture from page markers, what happened to each page, and the pages whose label the scheme cannot read.</summary>
public sealed record PageMarkerCaptureResult( ReferenceSystemLibrary Library, ImmutableArray<PageMarkerResult> Pages, ImmutableArray<SourcePage> Unreadable )
{
    public int Count( ScanMarkerOutcome outcome ) => Pages.Count( page => page.Outcome == outcome );
}

/// <summary>
/// Capture from the page-break markers and page-list targets a book already carries (#686, from #607's open point; the pages are read by
/// #435's <see cref="SourcePages"/>). Each label the chosen scheme reads becomes an observed coordinate on the book's side, anchored by the
/// text after its marker (or at the start of a listed element's text) through <see cref="ReferenceCaretAnchors"/>, with the label as
/// written as its evidence. As for a scan, nothing is overwritten: a coordinate of the scheme already at the place is reported as
/// captured before, confirmed or conflicting, an unplaceable page stays unplaced, and the book is only read.
/// </summary>
public static class ReferencePageMarkers
{
    public static PageMarkerCaptureResult Capture( ReferenceSystemLibrary library, Book book, BookSide side, string scheme, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( book );
        var definition = library.FindScheme( scheme ) ?? throw new BookOperationRefusedException( ReferencesErrors.ReferenceSchemeNotFound );
        var coordinates = library.Coordinates.ToBuilder();
        var results = ImmutableArray.CreateBuilder<PageMarkerResult>();
        var unreadable = ImmutableArray.CreateBuilder<SourcePage>();
        Dictionary<string, SourceElement[]> read = new( StringComparer.Ordinal );
        foreach ( var page in SourcePages.Read( book ).Pages )
        {
            ct.ThrowIfCancellationRequested();
            if ( definition.Parse( page.Label ) is not { } label )
            {
                unreadable.Add( page );
                continue;
            }

            var placement = Place( book, page, Elements( page.Path ) );
            var there = coordinates.FirstOrDefault( coordinate => coordinate.Side == side && coordinate.Scheme == definition.Id &&
                ( placement.Anchor is { } anchor ? ReferenceCapture.SamePlace( coordinate.Anchor, anchor ) : coordinate.Anchor is null && FromMarker( coordinate, page ) ) );
            if ( there is not null )
            {
                var outcome = !there.Readings().Contains( label ) ? ScanMarkerOutcome.Conflict
                    : FromMarker( there, page ) ? ScanMarkerOutcome.AlreadyCaptured
                    : ScanMarkerOutcome.Confirmed;
                results.Add( new( page, outcome, placement.Status, there.Id ) );
                continue;
            }

            ReferenceCoordinate added = new( Guid.NewGuid(), definition.Id, label, placement.Anchor )
            {
                Side = side,
                Provenance = new( ReferenceCertainty.Observed )
                {
                    Source = definition.Source,
                    Evidence = page.Label
                }
            };
            coordinates.Add( added );
            results.Add( new( page, ScanMarkerOutcome.Added, placement.Status, added.Id ) );
        }

        return new( library with
        {
            Coordinates = coordinates.ToImmutable()
        }, results.ToImmutable(), unreadable.ToImmutable() );

        SourceElement[] Elements( string path )
        {
            if ( read.TryGetValue( path, out var elements ) )
                return elements;
            elements = [ .. SourceXml.Read( book.GetDocumentSource( path ), ct ).Where( element => element.InBody ) ];
            read.Add( path, elements );

            return elements;
        }
    }

    /// <summary>A page starts after its marker, whose own text is the printed label, or at the start of a listed element's text.</summary>
    private static ReferenceCaretPlacement Place( Book book, SourcePage page, SourceElement[] elements )
    {
        var element = elements.FirstOrDefault( candidate => candidate.Start == page.Offset ) ??
            ( page.ElementId is { } id ? elements.FirstOrDefault( candidate => candidate.Id == id ) : null );
        return element is null ? new( ReferenceCaretStatus.NoText ) : ReferenceCaretAnchors.At( book, page.Path, book.GetDocumentSource( page.Path ), element.IsPageMarker ? element.End : element.OpenEnd, elements );
    }

    /// <summary>Whether a coordinate records this page as read from the book's markup: observed, without a scan, with the label as written.</summary>
    private static bool FromMarker( ReferenceCoordinate coordinate, SourcePage page ) =>
        coordinate.Provenance is { Certainty: ReferenceCertainty.Observed, Scan: null } provenance && provenance.Evidence == page.Label;
}
