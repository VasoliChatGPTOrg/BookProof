using System.Text.RegularExpressions;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    [ GeneratedRegex( "<a role=\"doc-pagebreak\"[^>]*></a>" ) ]
    private static partial Regex PageBreakMarker();

    private void PdfTextSyncChecks()
    {
        // Issue #224: a scan follows a book without printed page markers by its text layer, and the book follows the scan.
        Test( "A scan synchronizes by its text layer with a book that has no printed page markers, in both directions",
            () =>
        {
            var original = Sample( "original.html" );
            var markerless = PageBreakMarker().Replace( original.GetDocumentSource( "original.html" ), "" );
            Pump( original.ReplaceDocumentSourceAsync( "original.html", markerless ) );
            var studio = OpenBooks( original, Sample( "revision.epub" ) );
            Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" ) );
            Pump( () => studio.PdfTextTask );
            Execute( studio, "three-way", "sync-pdf-original", "sync-locked" );
            PlaceCodeCaret( studio, BookSide.Original, "original.html", "Numbers matter", 3 );
            Pump( () => studio.SynchronizationTask );
            Check( studio.Session.Project.PdfPage == 3, $"The scan did not follow the markerless book to the page with its text: page {studio.Session.Project.PdfPage} · {studio.GlobalStatus.Text}" );

            Execute( studio, "pdf-previous" );
            Pump( () => studio.SynchronizationTask );
            Check( studio.Session.Project.PdfPage == 2 && studio.State.ViewFor( BookSide.Original, "original.html" ).Position is { BlockIndex: 2 },
                $"The markerless book did not follow the scan's page by its text: {studio.State.ViewFor( BookSide.Original, "original.html" ).Position} · {studio.GlobalStatus.Text}" );
            studio.CloseTestSession();
        } );
    }
}
