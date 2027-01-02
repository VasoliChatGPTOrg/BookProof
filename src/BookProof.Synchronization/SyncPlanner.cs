using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.Synchronization;

public enum SyncNotice
{
    NoOriginalAnchor, NoRevisionAnchor, PdfTextUnmatched, NoPdfMarker, NeedsPdfCalibration
}

/// <summary>
/// Maps the leader's position to every other member of the sync group. Books follow semantic anchors. The PDF follows a
/// printed page marker that the page mapping resolves to a physical page of the scan, or else the page whose text layer
/// matches the passage; a book without markers and a scan without calibration still synchronize by text.
/// </summary>
public static class SyncPlanner
{
    public static SyncPanes PaneFor( BookSide side ) => side == BookSide.Original ? SyncPanes.Original : SyncPanes.Revision;

    /// <summary>
    /// Plans a synchronization from a book <paramref name="location"/>, or from the shown PDF page when the PDF leads. A reader who scrolls
    /// gives the <paramref name="reading"/> place of the viewport; a caret has none. A word that the reader chose on the scan is given by its
    /// place in the text of the shown page, <paramref name="shownPdfText"/>, and leads the books before the page does (#740).
    /// </summary>
    public static SyncPlan Plan( NavigationMap map, SyncPanes leader, SyncPanes group, DocumentLocation? location, ReadingPosition? reading, int shownPdfPage, PageMapping mapping,
        int pdfPageCount, int? shownPdfText = null )
    {
        ScanPassage? passage = null;
        var targets = new List<NavigationTarget>();
        var messages = new List<SyncNotice>();
        var pdfMarker = leader == SyncPanes.Pdf && map.PrintedPagesOn( shownPdfPage, mapping ) is [ var markerOnScan ] ? markerOnScan : null;
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            var pane = PaneFor( side );
            if ( pane == leader || !group.HasFlag( pane ) )
                continue;
            var chosen = leader == SyncPanes.Pdf && shownPdfText is { } place ? map.FromPdfText( shownPdfPage, place, side ) : null;
            passage ??= chosen is null ? null : map.ScanPassageAt( chosen.Location, shownPdfPage );
            var target = chosen ?? ( leader == SyncPanes.Pdf
                ? ( pdfMarker is null ? null : map.FromPrintedPage( pdfMarker, side ) ) ?? map.FromPdfPage( shownPdfPage, side )
                : reading is not null ? map.MapReading( reading, side ) : map.Map( location!, side ) );
            if ( target is null )
            {
                messages.Add( side == BookSide.Original ? SyncNotice.NoOriginalAnchor : SyncNotice.NoRevisionAnchor );
            }
            else
            {
                targets.Add( target );
            }
        }

        var pdfPage = leader != SyncPanes.Pdf && group.HasFlag( SyncPanes.Pdf ) ? PdfPageFor( map, location!, mapping, pdfPageCount, messages ) : null;
        return new( targets, pdfPage, messages )
        {
            Passage = pdfPage is { } page && reading is null ? map.ScanPassageAt( location!, page ) : passage
        };
    }

    private static int? PdfPageFor( NavigationMap map, DocumentLocation location, PageMapping mapping, int pdfPageCount, List<SyncNotice> messages )
    {
        var marker = map.PageFor( location );
        var resolved = marker is null ? null : mapping.Resolve( marker, map.OriginalPages );
        if ( resolved is >= 1 && resolved <= pdfPageCount )
            return resolved;
        var matched = map.PdfPageAt( location );
        if ( matched is >= 1 && matched <= pdfPageCount )
            return matched;
        messages.Add( map.HasPdfText( location.Side ) ? SyncNotice.PdfTextUnmatched : marker is null ? SyncNotice.NoPdfMarker : SyncNotice.NeedsPdfCalibration );
        return null;
    }
}
