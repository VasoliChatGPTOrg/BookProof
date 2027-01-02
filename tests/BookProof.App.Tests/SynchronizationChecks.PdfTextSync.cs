using System.Text.RegularExpressions;
using Vipl.BookProof.Synchronization.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    [ GeneratedRegex( "<a role=\"doc-pagebreak\"[^>]*></a>" ) ]
    private static partial Regex PageBreakMarker();

    // Issue #224: a scan follows a book without printed page markers by its text layer, and the book follows the scan.
    [ AvaloniaFact( DisplayName = "A scan synchronizes by its text layer with a book that has no printed page markers, in both directions" ) ]
    public void ScanSynchronizesByTextLayerWithBook()
    {
        var original = Sample( "original.html" );
        var markerless = PageBreakMarker().Replace( original.GetDocumentSource( "original.html" ), "" );
        Pump( original.ReplaceDocumentSourceAsync( "original.html", markerless ) );
        var studio = OpenBooks( original, Sample( "revision.epub" ) );
        Pump( studio.LoadLivePdfAsync( SampleBytes( "source.pdf" ), "source.pdf" ) );
        Pump( studio.WhenIdleAsync() );
        Execute( studio, "three-way", "sync-pdf-original", "sync-locked" );
        PlaceCodeCaret( studio, BookSide.Original, "original.html", "Numbers matter", 3 );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.Session.Project.PdfPage == 3, $"The scan did not follow the markerless book to the page with its text: page {studio.Session.Project.PdfPage} · {studio.GlobalStatus.Text}" );

        Execute( studio, "pdf-previous" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.Session.Project.PdfPage == 2 && studio.State.ViewFor( BookSide.Original, "original.html" ).Position is { BlockIndex: 2 },
            $"The markerless book did not follow the scan's page by its text: {studio.State.ViewFor( BookSide.Original, "original.html" ).Position} · {studio.GlobalStatus.Text}" );
    }

    // #740: "Select a matched passage in each direction and check source page and highlighted region. For missing coordinates show page-level
    // fallback." Before, the scan showed only its page, and a place on the scan was no place in the books. The sample scan reads "error" where
    // the original has "eror", so the first difference has no words of its own on the scan.
    [ AvaloniaTheory( DisplayName = "A passage chosen in a book or in the changes is marked on the scan, and a word chosen on the scan leads both books to it" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public void ScanMarksThePassage( bool continuous )
    {
        var studio = OpenComparedScan( SampleBytes( "source.pdf" ), continuous );
        var pdf = studio.Session.Project.PdfContent;
        var text = studio.PdfPages.TextLayer.Text!;
        var project = ProjectBytes.Capture( studio );
        Assert.Equal( ( 3, SynchronizationText.SyncPassageMarked ), SyncFromThirdPage( studio ) );
        Assert.Equal( [ Place( 3, "Numbers matter: 1790 is not 1791. Punctuation matters, too." ) ], PageImage( 3 ).Passage );
        SaveCapture( studio, $"win19-740-passage-on-scan-{( continuous ? "continuous" : "single" )}.png" );

        // A word of the scan waits for Sync now in the manual mode and leads at once in the locked one.
        Execute( studio, "pdf-previous" );
        Choose( "negation" );
        Execute( studio, "sync-now" );
        CheckBooksAt( "negation" );
        Assert.Equal( [ Place( 2, "The original contains an OCR error and an important negation:" ), Place( 2, "the claim is not universal." ) ], PageImage( 2 ).Passage );
        SaveCapture( studio, $"win19-740-word-of-scan-{( continuous ? "continuous" : "single" )}.png" );
        Execute( studio, "pdf-next", "pdf-previous" );
        Assert.Null( studio.PdfPages.ChosenText );
        Execute( studio, "sync-locked" );
        Choose( "splits" );
        CheckBooksAt( "splits" );

        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        SelectChange( studio, 1 );
        Assert.Equal( ( 2, DocumentSurfacesText.ChangeLocatedInGroup ), ( studio.Session.Project.PdfPage, studio.GlobalStatus.Text ) );
        var removed = Assert.Single( PageImage( 2 ).Passage );
        Assert.True( removed.Intersects( Place( 2, "not", "claim is " ) ) && removed.Width < Place( 2, "universal" ).Width, $"{removed}" );
        SelectFirstChange( studio );
        Assert.Equal( 2, PageImage( 2 ).Passage.Length );
        Assert.True( project.Preserved( studio, ProjectPart.Original | ProjectPart.Revision | ProjectPart.Pdf ) && !studio.Session.HasDrafts );
        return;

        PdfReferenceImage PageImage( int page ) =>
            studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single( shown => !continuous || Equals( shown.Tag, page ) );

        Rect Place( int page, string run, string after = "" )
        {
            var start = text.Pages[ page - 1 ].IndexOf( after + run, StringComparison.Ordinal ) + after.Length;
            return Assert.IsType<Rect>( Assert.Single( PdfTextReader.Rectangles( pdf, [ ( page, start, run ) ], CancellationToken.None ) ) );
        }

        void Choose( string word )
        {
            Pump( studio.WhenIdleAsync() );
            studio.UpdateLayout();
            var image = PageImage( 2 );
            WaitForUi( () => image.Source is not null );
            image.Reveal( Place( 2, word ) );
            using ( studio.CaptureRenderedFrame() )
            {
            }

            var center = Place( 2, word ).Center;
            ClickAt( studio, image.TranslatePoint( new( center.X * image.Bounds.Width, center.Y * image.Bounds.Height ), studio )!.Value );
            var start = text.Pages[ 1 ].IndexOf( word, StringComparison.Ordinal );
            WaitForUi( () => studio.PdfPages.ChosenText >= start && studio.PdfPages.ChosenText < start + word.Length,
                () => $"{word} {start}: {studio.PdfPages.ChosenText}" );
            Pump( studio.WhenIdleAsync() );
        }

        void CheckBooksAt( string word )
        {
            Pump( studio.WhenIdleAsync() );
            Assert.True( studio.Session.Project.PdfPage == 2 && studio.State.PdfFocused, studio.GlobalStatus.Text );
            foreach ( var ( side, path ) in new[]
            {
                ( BookSide.Original, "original.html" ), ( BookSide.Revision, "book.xhtml" )
            } )
            {
                var source = studio.Session.Open( side, path ).Draft;
                Assert.StartsWith( word, source[ studio.State.ViewFor( side, path ).Position!.SourceOffset!.Value .. ], StringComparison.Ordinal );
            }
        }
    }

    // #740: "For missing coordinates show page-level fallback. Test damaged scans, empty results". One scan has words, and none are the book's;
    // in the other the content of every page is damaged, so the pages open and have no text.
    [ AvaloniaTheory( DisplayName = "A scan without the words of the book and a scan with damaged pages show the page alone and say that the place on it is not known" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public void ScanWithoutTheWordsShowsThePage( bool damaged )
    {
        var studio = OpenComparedScan( damaged ? DamagedScan() : PreparationChecks.LargeScanPdf( 3 ), continuous: false );
        Assert.Equal( !damaged, studio.PdfPages.TextLayer.Text?.HasText );
        Execute( studio, "sync-locked" );
        Assert.Equal( ( 3, SynchronizationText.SelectedSourcesAlignedPDFLinkageUsesPageAnchors ), SyncFromThirdPage( studio ) );
        SelectFirstChange( studio );
        Assert.Equal( ( 2, DocumentSurfacesText.ChangeNavigationPdfPageOnly ), ( studio.Session.Project.PdfPage, studio.GlobalStatus.Text ) );
        Assert.Empty( studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single().Passage );
        return;

        static byte[] DamagedScan()
        {
            var scan = SampleBytes( "source.pdf" );
            for ( var at = 0; scan.AsSpan( at ).IndexOf( "\nstream"u8 ) is >= 0 and var next; )
            {
                at += next + "\nstream\n".Length;
                scan.AsSpan( at, scan.AsSpan( at ).IndexOf( "endstream"u8 ) ).Fill( ( byte ) '%' );
            }

            return scan;
        }
    }

    /// <summary>Leads the others by the caret in the original's paragraph on its third page, and gives the shown scan page and the status.</summary>
    private static ( int Page, string? Status ) SyncFromThirdPage( StudioWindow studio )
    {
        PlaceCodeCaret( studio, BookSide.Original, "original.html", "Numbers matter", 3 );
        Execute( studio, "sync-now" );
        Pump( studio.WhenIdleAsync() );
        return ( studio.Session.Project.PdfPage, studio.GlobalStatus.Text );
    }

    /// <summary>The sample edition and its revision beside a scan, with all three in one group that waits for Sync now.</summary>
    private StudioWindow OpenComparedScan( byte[] scan, bool continuous )
    {
        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        Pump( studio.LoadLivePdfAsync( scan, "scan.pdf" ) );
        Pump( studio.WhenIdleAsync() );
        Execute( studio, "three-way", "sync-all", "sync-manual" );
        if ( continuous )
        {
            Execute( studio, "pdf-continuous" );
        }

        return studio;
    }
}
