using Vipl.BookProof.DocumentNavigation;
using Xunit;

namespace Vipl.BookProof.PdfEvidence.Tests;

// #740: "Select a matched passage in each direction and check source page and highlighted region. For missing coordinates show page-level
// fallback. Test damaged scans, empty results, unavailable sources and equal texts."
public sealed partial class PdfEvidenceSuite
{
    [ Fact( DisplayName = "The character at a point of a page is the one shown there, on a turned page too, and a blank place or a missing page has none" ) ]
    public void FindsCharacterAtPoint()
    {
        var pdf = LaidOutPdf();
        var pages = PdfTextReader.Read( pdf, CancellationToken.None ).Pages;
        foreach ( var ( page, run ) in new[]
        {
            ( 1, "17" ), ( 1, "line" ), ( 2, "23" )
        } )
        {
            var start = pages[ page - 1 ].IndexOf( run, StringComparison.Ordinal );
            var first = Assert.Single( PdfTextReader.Rectangles( pdf, [ ( page, start, run[ .. 1 ] ) ], CancellationToken.None ) );
            Assert.Equal( start, PdfTextReader.IndexAt( pdf, page, first!.Value.Center, CancellationToken.None ) );
        }

        Assert.Null( PdfTextReader.IndexAt( pdf, 1, new( .5, .9 ), CancellationToken.None ) );
        Assert.Null( PdfTextReader.IndexAt( pdf, 3, new( .5, .5 ), CancellationToken.None ) );
    }

    [ Fact( DisplayName = "A passage is marked on its page of the scan, and one without a place there, another page and another scan show no marks" ) ]
    public Task MarksPassage() => ShowScan( ( _, page ) => ScanPng( page ),
        async scan =>
    {
        Assert.False( await scan.Pages.MarkPassageAsync( new( 1, [ new( 0, "See" ) ] ), CancellationToken.None ) );
        await scan.OpenAsync( "scan.pdf" );
        var start = PdfTextReader.Read( LaidOutPdf(), CancellationToken.None ).Pages[ 0 ].IndexOf( "and", StringComparison.Ordinal );
        ScanPassage passage = new( 1, [ new( 0, "See A 17" ), new( start, "and A 18" ), new( start, "gone" ) ] );
        Assert.True( await scan.Pages.MarkPassageAsync( passage, CancellationToken.None ) );
        Assert.Equal( 2, scan.Image.Passage.Length );
        await scan.Pages.SetLivePdfPageAsync( 2, synchronize: false );
        Assert.Empty( scan.Image.Passage );
        await scan.Pages.SetLivePdfPageAsync( 1, synchronize: false );
        Assert.Equal( 2, scan.Image.Passage.Length );
        Assert.False( await scan.Pages.MarkPassageAsync( new( 1, [ new( 0, "gone" ) ] ), CancellationToken.None ) );
        Assert.Empty( scan.Image.Passage );
        Assert.True( await scan.Pages.MarkPassageAsync( passage, CancellationToken.None ) );
        Assert.False( await scan.Pages.MarkPassageAsync( null, CancellationToken.None ) );
        Assert.Empty( scan.Image.Passage );
    } );
}
