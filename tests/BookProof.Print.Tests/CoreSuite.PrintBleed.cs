using System.Numerics;
using PeachDrawing;
using PeachDrawing.Core;
using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.PrintModel.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// Issue #688, the points of #596 ("Preflight actual trim/media/bleed") and #597 ("bleed") that stayed open: the bleed of the profile is
// part of the written pages, not only a space between the pages of a sheet.
public sealed partial class CoreSuite
{
    private const string PrintRedPages = "body { background: #ff0000 }";

    private const long PrintBleed = 3_000;

    // The pages of the PDF have the trim and the bleed the profile states, a viewer and a printer see them at their trim, and the background of
    // the page is drawn as far as the bleed. Without a bleed of the profile the pages end at the trim, whatever the book's @page rule states,
    // because the trim and what lies outside it are the profile's (#427, #444).
    [ Fact( DisplayName = "The pages of a print carry the profile's bleed around their trim and are shown and printed at the trim" ) ]
    public async Task PagesHaveTheBleedOfTheProfile()
    {
        var book = await PrintBodyBook( PrintRedPages + " @page { bleed: 9mm; marks: crop }", "", "<h1>Naslov</h1><p>Jedan pasus.</p>" );
        var bled = await PrintOnA6( book, PrintProfileStating( ( "bleed", 3m ) ) );
        var plain = await PrintOnA6( book, PrintProfileStating() );
        var ( width, height, bleed ) = ( Points( 105_000 ), Points( 148_000 ), Points( PrintBleed ) );

        var inspection = PrintPdfInspection.Read( bled.Pdf.AsSpan() );
        var page = Assert.Single( inspection.Pages );
        Near( new( 0, 0, width, height ), page.Trim );
        Near( new( 0, 0, width, height ), page.Shown );
        Near( new( - bleed, - bleed, width + bleed, height + bleed ), page.Bleed );
        Near( page.Bleed!.Value, page.Media );
        var checks = PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( PrintProfileStating() ), new( 105_000, 148_000, PrintBleed ) );
        Assert.All( checks, check => Assert.Equal( PrintPdfCheckSeverity.Note, check.Severity ) );
        Assert.DoesNotContain( checks, check => check.Message == ErrorText.Format( PrintModelText.PrintPdfNoBleedBox, 3.0 ) );

        // The text stands where it stands without a bleed, and red reaches three millimetres past the trim.
        Assert.Equal( plain.Layout.Pages[ 0 ].TextRuns, bled.Layout.Pages[ 0 ].TextRuns );
        var source = PdfPageSource.Open( [ .. bled.Pdf ] );
        Assert.Equal( PdfPageSource.Open( [ .. plain.Pdf ] ).GetPageSize( 0 ), source.GetPageSize( 0 ) );
        var margin = Points( 10_000 );
        Assert.Equal( ( margin - bleed, margin + width + bleed ), RedAcross( canvas => source.PaintWithBleed( 0, canvas ), margin, height / 2 ), NearEnds );

        Assert.True( PrintPdfInspection.Read( plain.Pdf.AsSpan() ).Pages is [ { Trim: null, Bleed: null, Crop: null } ], "The bleed of the book's page rule is in the print although the profile states none" );
        return;

        static void Near( PrintPdfBox expected, PrintPdfBox? actual )
        {
            var box = Assert.NotNull( actual );
            Assert.Equal( expected.Left, box.Left, 0.1 );
            Assert.Equal( expected.Bottom, box.Bottom, 0.1 );
            Assert.Equal( expected.Right, box.Right, 0.1 );
            Assert.Equal( expected.Top, box.Top, 0.1 );
        }
    }

    // Two pages that are cut apart stand 6 mm apart, and the background of both fills that space, so that a cut that is a little off shows no
    // white edge. The part of a print (#418) keeps the boxes of its pages.
    [ Fact( DisplayName = "The bleed of cut pages is filled on their sheet, and a part of a print keeps the boxes of its pages" ) ]
    public async Task SheetsAndPartsKeepTheBleed()
    {
        var book = await PrintBodyBook( PrintRedPages + " p { break-before: page }", "", "<h1>Naslov</h1><p>Jedan pasus.</p>" );
        var profile = PrintProfileStating( ( "bleed", 3m ), ( "imposition", "2-up" ), ( "duplex", "off" ), ( "paper", "A6" ), ( "orientation", "portrait" ), ( "hardMargin", 5m ) );
        var print = await PrintEngine.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), profile, TestContext.Current.CancellationToken );
        Assert.Equal( 2, print.PageCount );
        var guides = PrintPreviewGuides.ForSide( print.Sheets, 0, print.PageWidthMicrometers, print.PageHeightMicrometers );
        var ( first, second ) = ( guides.Pages[ 0 ], guides.Pages[ 1 ] );
        Assert.Equal( first.Bleed.Left + first.Bleed.Width, second.Bleed.Left );
        var sheets = PdfPageSource.Open( [ .. print.SheetsPdf ] );
        Assert.Equal( ( Points( first.Bleed.Left ), Points( second.Bleed.Left + second.Bleed.Width ) ),
            RedAcross( canvas => sheets.Paint( 0, canvas ), 0, Points( first.Trim.Top + first.Trim.Height / 2 ) ),
            NearEnds );

        var part = await PrintEngine.TakeAsync( print, new( PrintPreviewSurface.Pages, [ 1 ], [ 1 ], [ 1 ], print.PageCount ), TestContext.Current.CancellationToken );
        Assert.Equal( PrintPdfInspection.Read( print.PagesPdf.AsSpan() ).Pages[ 1 ] with
        {
            Index = 0
        },
            Assert.Single( PrintPdfInspection.Read( part.AsSpan() ).Pages ) );
    }

    private static double Points( long micrometers ) => micrometers * 72 / 25_400.0;

    private static bool NearEnds( ( double Left, double Right ) expected, ( double Left, double Right ) actual ) =>
        Math.Abs( expected.Left - actual.Left ) < 1.5 && Math.Abs( expected.Right - actual.Right ) < 1.5;

    /// <summary>Where unbroken red begins and ends on one line of what is painted, in points of a canvas whose origin lies that far left of and above the page.</summary>
    private static ( double Left, double Right ) RedAcross( Action<Canvas> paint, double origin, double line )
    {
        using var canvas = new RasterRenderContext().CreateCanvas( 900, 900 );
        canvas.PushTransform( Matrix3x2.CreateTranslation( ( float ) origin, ( float ) origin ) );
        paint( canvas );
        canvas.PopTransform();
        var pixels = canvas.ToPixelBuffer();
        var row = pixels.PremultipliedRgba.Slice( ( int ) ( origin + line ) * pixels.Width * 4, pixels.Width * 4 ).ToArray();
        var red = Enumerable.Range( 0, pixels.Width ).Where( x => row[ x * 4 ] > 200 && row[ x * 4 + 1 ] < 60 && row[ x * 4 + 3 ] > 200 ).ToList();
        Assert.Equal( red.Count, red[ ^ 1 ] - red[ 0 ] + 1 );
        return ( red[ 0 ], red[ ^ 1 ] + 1 );
    }
}
