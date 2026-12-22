using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>
    /// Budgets the Studio must meet with large inputs before acceptance, measured on the CI runner: opening a book whose two
    /// resources hold <see cref="LargeResourceParagraphs"/> paragraphs each, one Design scroll step through it, applying and
    /// saving an edit, and opening and turning pages of a <see cref="LargeScanPages"/>-page scan.
    /// </summary>
    private static class LargeWorkBudgets
    {
        internal static readonly TimeSpan Open = TimeSpan.FromSeconds( 15 );
        internal static readonly TimeSpan ScrollStep = TimeSpan.FromSeconds( 3 );
        internal static readonly TimeSpan ApplyAndSave = TimeSpan.FromSeconds( 15 );
        internal static readonly TimeSpan OpenScan = TimeSpan.FromSeconds( 15 );
        internal static readonly TimeSpan PageTurn = TimeSpan.FromSeconds( 5 );
    }

    private const int LargeResourceParagraphs = 2000;
    private const int LargeScanPages = 400;
    private const int LargeScrollSteps = 8;

    /// <summary>A scan-like PDF with one line of text on each page, written with exact cross-reference offsets.</summary>
    private static byte[] LargeScanPdf( int pages )
    {
        List<string> objects = [ "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [ {string.Join( " ", Enumerable.Range( 0, pages ).Select( page => $"{4 + page * 2} 0 R" ) )} ] /Count {pages} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>" ];
        foreach ( var page in Enumerable.Range( 1, pages ) )
        {
            var content = $"BT /F1 14 Tf 72 720 Td (Scanned page {page}) Tj ET";
            objects.Add( $"<< /Type /Page /Parent 2 0 R /MediaBox [ 0 0 612 792 ] /Resources << /Font << /F1 3 0 R >> >> /Contents {3 + page * 2} 0 R >>" );
            objects.Add( $"<< /Length {content.Length} >>\nstream\n{content}\nendstream" );
        }

        var output = new StringBuilder( "%PDF-1.4\n" );
        List<int> offsets = [];
        foreach ( var ( body, index ) in objects.Select( ( body, index ) => ( body, index ) ) )
        {
            offsets.Add( output.Length );
            output.Append( CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{body}\nendobj\n" );
        }
        var table = output.Length;
        output.Append( CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n" );
        foreach ( var offset in offsets )
        {
            output.Append( CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n" );
        }
        output.Append( CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n" );
        return Encoding.ASCII.GetBytes( output.ToString() );
    }

    private void LargeWorkChecks()
    {
        Test( "Large books and scans open, scroll, apply, save and turn pages within their measured budgets",
            () =>
        {
            var book = NavigationBook();
            foreach ( var path in new[] { "book.xhtml", "second.xhtml" } )
            {
                var paragraphs = string.Join( "\n", Enumerable.Range( 0, LargeResourceParagraphs )
                    .Select( index => $"<p id='large-{index}'>Large paragraph {index} of {path} keeps enough text to wrap across the Design width and test layout.</p>" ) );
                Pump( book.ReplaceDocumentSourceAsync( path, book.GetDocumentSource( path ).Replace( "</body>", paragraphs + "</body>", StringComparison.Ordinal ) ) );
            }

            var studio = OpenStudio( "edit" );
            var watch = Stopwatch.StartNew();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "view-design" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Pump( studio.RefreshLiveAsync( false ) );
            var pane = studio.Views[ BookSide.Revision ];
            WaitForUi( () => pane.DesignFlow!.DeferredBlocks.Any( block => block.Child is not null ) );
            var open = watch.Elapsed;

            var slowest = TimeSpan.Zero;
            foreach ( var step in Enumerable.Range( 1, LargeScrollSteps ) )
            {
                watch.Restart();
                pane.DesignScroll!.Offset = new( 0, pane.DesignScroll.Extent.Height * step / LargeScrollSteps );
                studio.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                slowest = watch.Elapsed > slowest ? watch.Elapsed : slowest;
            }
            Check( pane.DesignFlow!.DeferredBlocks.Count( block => block.Child is not null ) < LargeResourceParagraphs / 4, "Scrolling realized most of the large resource" );

            watch.Restart();
            var buffer = RewriteDraft( studio, "second.xhtml", "Large paragraph 1999 ", "Edited large paragraph 1999 " );
            Execute( studio, "apply-drafts" );
            Pump( studio.SaveProjectToAsync( Path.Combine( TempDirectory, "large-work.bookproof" ) ) );
            var save = watch.Elapsed;
            Check( !buffer.Modified && studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ).Contains( "Edited large paragraph 1999", StringComparison.Ordinal ),
                "The large edit was not applied" );

            watch.Restart();
            Pump( studio.LoadLivePdfAsync( LargeScanPdf( LargeScanPages ), "large-scan.pdf" ) );
            Pump( studio.PdfPages.PdfRenderTask );
            var scan = watch.Elapsed;
            Check( studio.PdfPages.Scan.PageCount == LargeScanPages, $"The large scan reported {studio.PdfPages.Scan.PageCount} pages" );

            // TD-87 (#640): the idle wait of Execute now includes the read of the scan's text layer, which is no part of a
            // page turn, so it finishes before the turn is timed. The open time above still ends at the first rendered page.
            Pump( studio.WhenIdleAsync() );
            watch.Restart();
            Execute( studio, "pdf-next" );
            Pump( studio.PdfPages.PdfRenderTask );
            var turn = watch.Elapsed;

            Console.WriteLine( $"  Large work: open {open.TotalMilliseconds:N0} ms, slowest scroll step {slowest.TotalMilliseconds:N0} ms, apply and save {save.TotalMilliseconds:N0} ms, " +
                $"{LargeScanPages}-page scan {scan.TotalMilliseconds:N0} ms, page turn {turn.TotalMilliseconds:N0} ms." );
            Check( open <= LargeWorkBudgets.Open && slowest <= LargeWorkBudgets.ScrollStep && save <= LargeWorkBudgets.ApplyAndSave
                && scan <= LargeWorkBudgets.OpenScan && turn <= LargeWorkBudgets.PageTurn, "A large-input operation exceeded its budget" );
        } );
    }
}
