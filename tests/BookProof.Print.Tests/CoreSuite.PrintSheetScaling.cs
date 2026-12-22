using System.Globalization;
using PeachDrawing.PDF;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The "actual size/fit policy" of imposed sheets (#419, extending #462 and #597): the PDF of sheets whose profile asks for pages that fit them.
public sealed partial class CoreSuite
{
    // Issue #419 ("actual size/fit policy", "no undocumented scaling", "Export imposed PDF", "trim box and exact
    // dimensions"): two A6 pages need 210 × 148 mm and landscape A5 prints 204 × 142 mm. At actual size there is still no
    // PDF. Fitted, every page stands once where the plan puts it, its text scaled by exactly the plan's scale, and the
    // pages the sheets were made from stay as they were.
    [ Fact( DisplayName = "An imposed PDF of fitted pages holds every page once where the plan puts it, its text scaled by the plan's scale, and none at actual size when the sheet is too small" ) ]
    public async Task FittedPagePlacement()
    {
        var print = await PrintFourNamedPages();
        var printed = print.Pdf;
        ( string Key, object Value )[] small = [ ( "imposition", "2-up" ), ( "duplex", "off" ), ( "sheetPaper", "A5" ) ];
        var refused = await PrintImposer.ImposeAsync( print, PrintProfileStating( [ .. PrintNamedFooters, .. small ] ), TestContext.Current.CancellationToken );
        Assert.True( refused.Pdf.IsEmpty );

        var ( imposed, sheets ) = await PrintImposed( print, [ .. small, ( "sheetScale", "fit" ) ] );
        Assert.Empty( imposed.Plan.Problems );
        Assert.Equal( "1F[1,2] 2F[3,4]", PrintSides( imposed.Plan ) );
        var logical = PdfPageSource.Open( [ .. print.Pdf ] );
        var ( width, height ) = ( PageMicrometers( print.Layout.Pages[ 0 ].WidthPoints ), PageMicrometers( print.Layout.Pages[ 0 ].HeightPoints ) );
        var scale = ( double ) imposed.Plan.Scale.Factor;
        Assert.Equal( 142.0 / 148, scale, 0.0001 );
        for ( var page = 0; page < 4; page ++ )
        {
            var ( side, position, footer ) = ( page / 2, page % 2, $"Strana {page + 1}" );
            var ( onSheet, onPage ) = ( PrintTextBounds( sheets, side, footer ), PrintTextBounds( logical, page, footer ) );
            var trim = imposed.Plan.Trim( imposed.Plan.Sides[ side ], position, width, height );
            Assert.Equal( onPage.Width * scale, onSheet.Width, 0.05 );
            Assert.Equal( trim.Left / PrintArtifacts.MicrometersPerPoint + onPage.Left * scale, onSheet.Left, 0.05 );
            Assert.Equal( trim.Top / PrintArtifacts.MicrometersPerPoint + onPage.Top * scale, onSheet.Top, 0.05 );
            Assert.Single( sheets.GetText( side ).Text.Split( footer ).Skip( 1 ) );
        }

        Assert.Equal( printed, print.Pdf );
        return;

        static long PageMicrometers( double points ) => ( long ) Math.Round( points * PrintArtifacts.MicrometersPerPoint );
    }

    // Issue #419 ("Export imposed PDF", "no undocumented scaling") with #596 ("image DPI/quality"). A regression of the
    // imposed PDF since #462: the sheets reduced every image of a page to the 96 pixels per inch of a screen, whatever
    // resolution the profile states. Sheets keep the pixels of the pages. Pages enlarged to fit their sheet spread those
    // pixels over more paper, and the preflight measures them there, so the lower resolution is a warning.
    [ Fact( DisplayName = "Imposed sheets keep the pixels of the images on their pages, and enlarging the pages to fit reports the lower resolution" ) ]
    public async Task SheetImageResolution()
    {
        var photo = await PrintBodyBook( "img { width: 40mm }", "", $"<h1>Slika</h1><p><img alt='Fotografija' src='data:image/jpeg;base64,{SampleJpegBase64( 1200, 900 )}'/></p>" );
        var print = await PrintOnA6( photo, PrintProfileStating( ( "sourceCss", true ) ) );
        ( string Key, object Value )[] oneSided = [ ( "sheetOrientation", "portrait" ), ( "duplex", "off" ) ];
        var ( actual, _ ) = await PrintImposed( print, oneSided );
        var ( fitted, _ ) = await PrintImposed( print, [ .. oneSided, ( "sheetScale", "fit" ) ] );
        var ( onPage, onActual, onFitted ) = ( PrintPdfInspection.Read( print.Pdf.AsSpan() ), PrintPdfInspection.Read( actual.Pdf.AsSpan() ), PrintPdfInspection.Read( fitted.Pdf.AsSpan() ) );
        var ( page, own, larger ) = ( Assert.Single( onPage.Images ), Assert.Single( onActual.Images ), Assert.Single( onFitted.Images ) );
        Assert.Equal( ( page.PixelWidth, page.PixelHeight ), ( own.PixelWidth, own.PixelHeight ) );
        Assert.Equal( ( page.PixelWidth, page.PixelHeight ), ( larger.PixelWidth, larger.PixelHeight ) );
        Assert.Equal( page.Resolution, own.Resolution, 0.5 );
        Assert.Equal( page.Resolution / ( double ) fitted.Plan.Scale.Factor, larger.Resolution, 0.5 );
        Assert.Empty( Warnings( onPage, 105_000, 148_000 ) );
        Assert.Empty( Warnings( onActual, 210_000, 297_000 ) );
        Assert.Contains( Math.Round( larger.Resolution ).ToString( CultureInfo.CurrentCulture ), Assert.Single( Warnings( onFitted, 210_000, 297_000 ) ), StringComparison.Ordinal );
        return;

        static IEnumerable<string> Warnings( PrintPdfInspection inspection, long width, long height ) =>
            PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( PrintProfileStating() ), new( width, height, 0 ) )
                .Where( check => check.Severity == PrintPdfCheckSeverity.Warning )
                .Select( check => check.Message );
    }

    // Issue #419 ("crop/fold marks", "sheet fit/printable bounds") with #597 ("fold marks", "duplex edges"): fitted pages
    // leave room for the marks, which keep their length, so every mark is inside the printable area. The finishing
    // simulation reads the fitted book in order and upright; a page lies at most the rounding of one micrometre from the
    // page behind it.
    [ Theory( DisplayName = "Fitted pages leave their crop and fold marks inside the printable area and finish as a book read in order" ) ]
    [ InlineData( "booklet" ) ]
    [ InlineData( "n-up" ) ]
    [ InlineData( "signature-16" ) ]
    public void FittedSheetsKeepMarksPrintable( string imposition )
    {
        var plan = PrintPlan( 22, ( "imposition", imposition ), ( "sheetScale", "fit" ), ( "cropMarks", true ), ( "bleed", 3m ), ( "hardMargin", 4m ) );
        var settings = plan.Settings;
        var printable = new PrintBox( 0, 0, settings.SheetWidthMicrometers, settings.SheetHeightMicrometers ).Inset( 4_000, 4_000, 4_000, 4_000 );
        var marks = PrintSheetMarks.Of( plan, PrintA5Width, PrintA5Height );
        Assert.NotEmpty( marks );
        Assert.All( marks,
            mark =>
        {
            Assert.True( printable.Contains( new( Math.Min( mark.X1, mark.X2 ),
                Math.Min( mark.Y1, mark.Y2 ),
                Math.Abs( mark.X2 - mark.X1 ),
                Math.Abs( mark.Y2 - mark.Y1 ) ) ),
                $"The mark {mark} is outside the printable area" );
            Assert.Equal( PrintImpositionSettings.MarkLengthMicrometers, Math.Abs( mark.X2 - mark.X1 ) + Math.Abs( mark.Y2 - mark.Y1 ) );
        } );

        var book = PrintFinishing.Simulate( plan, PrintA5Width, PrintA5Height );
        Assert.Equal( Enumerable.Range( 0, 22 ), book.Order );
        Assert.True( book is { Upright: true, FedInOrder: true, MisregistrationMicrometers: <= 1 }, $"The fitted {imposition} does not finish as a book: {book.MisregistrationMicrometers} µm" );
    }
}
