using PeachDrawing.PDF;
using Vipl.BookProof.Print;
using Vipl.BookProof.PrintModel.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// A part of a print (#418), taken out of its finished PDF: the pages a range names, or the sheets that carry them.
public sealed partial class CoreSuite
{
    private const string RangeSite = "https://example.com/knjiga";

    // Issue #418 ("print ranges"; "output same page count/positions as preview"; "searchable PDF with ... links, bookmarks,
    // metadata"): the pages of a part are the pages of the whole print, text and place alike. A link or a bookmark leads to its
    // page where that is taken and is left out where it is not, but the headings above a bookmark that stays are kept. A viewer
    // numbers the pages as in the whole print. The same part gives the same bytes, and neither the print nor the book changes.
    [ Fact( DisplayName = "A part of a print holds its pages as the whole print has them, with the links, bookmarks and page labels that lead to them" ) ]
    public async Task TakesPagesOfPrint()
    {
        var book = await RangeBook();
        var before = ResourceBytes( book );
        var print = await PrintRangeBook( book, ( "pageMap", "1-2 = i; 3- = 10" ) );
        var whole = PdfPageSource.Open( [ .. print.PagesPdf ] );
        Assert.Equal( [ "i", "ii", "10", "11", "12" ], whole.GetPageLabels() );
        Assert.Equal( $"10 > 11, 10 > i, 10 > {RangeSite}, 11 > 10", RangeLinks( whole ) );
        Assert.Equal( "1 Prva i | 2 Druga ii | 2 Treća 10 | 1 Četvrta 11 | 1 Peta 12", RangeOutline( whole ) );

        var taken = await TakeRange( print, PrintPreviewSurface.Pages, "3-4" );
        var part = PdfPageSource.Open( [ .. taken ] );
        Assert.Equal( [ "10", "11" ], part.GetPageLabels() );
        Assert.Equal( RangePages( whole )[ 2 .. 4 ], RangePages( part ) );
        Assert.Equal( $"10 > 11, 10 > {RangeSite}, 11 > 10", RangeLinks( part ) );
        Assert.Equal( "1 Prva - | 2 Treća 10 | 1 Četvrta 11", RangeOutline( part ) );

        Assert.Equal( taken, await TakeRange( print, PrintPreviewSurface.Pages, "4, 3" ) );
        Assert.True( taken.Length < print.PagesPdf.Length && PrintLeftBook( book, before ), "The part is no smaller than the print, or the book changed" );
    }

    // Issue #418 ("searchable PDF with ... metadata"; "no output claim before backend"), #461 ("validate PDF/A conformance rather
    // than label") and #596 ("Do not claim ... PDF/UA without tags"): a part says the same of itself as the whole print, its PDF/A
    // level included. It holds no structure tree, so a part of a PDF/UA print claims no PDF/UA, and the preflight can say so.
    [ Theory( DisplayName = "A part of a print states the document information and the PDF/A level of the whole print, and claims no PDF/UA without a structure tree" ) ]
    [ InlineData( "pdf", PdfAConformance.None ) ]
    [ InlineData( "pdf-a-2b", PdfAConformance.PdfA2B ) ]
    [ InlineData( "pdf-a-2u", PdfAConformance.PdfA2U ) ]
    [ InlineData( "pdf-ua-1", PdfAConformance.None ) ]
    public async Task PartStatesWhatPrintStates( string format, PdfAConformance level )
    {
        var print = await PrintRangeBook( await RangeBook(), ( "pdfFormat", format ), ( "metaProducer", "Slovoslagač" ) );
        var ( whole, part ) = ( PdfPageSource.Open( [ .. print.PagesPdf ] ), PdfPageSource.Open( [ .. await TakeRange( print, PrintPreviewSurface.Pages, "2, 5" ) ] ) );
        Assert.Equal( ( level, level ), ( whole.GetConformance().PdfA, part.GetConformance().PdfA ) );
        Assert.Equal( whole.GetMetadata(), part.GetMetadata() );

        var read = PrintPdfInspection.Read( ( await TakeRange( print, PrintPreviewSurface.Pages, "2, 5" ) ).AsSpan() );
        Assert.Equal( ( null, false ), ( read.Claims.PdfUa, read.Structure.HasStructureTree ) );
        Assert.Equal( format == "pdf-ua-1", PrintPdfPreflight.Read( read, print.PdfIdentity!.Settings, new( 105_000, 148_000, 0 ) ).Any( check => check.Message == PrintModelText.PrintPdfAccessibleNotClaimed ) );
    }

    // Issue #418 ("print ranges"; "copies, duplex, scaling/orientation") with #419 (booklet, manual duplex; "no undocumented
    // scaling"): a page is written with its whole sheet, whose sides stand as they do among all sheets. A viewer is asked to print
    // them at their own size and to turn the paper over where the plan counts on it, by the part as by the whole print.
    [ Theory( DisplayName = "A part of the imposed sheets holds both sides of its sheets as they stand in the whole print, and asks for the same printing" ) ]
    [ InlineData( "booklet", "long-edge", "DuplexFlipLongEdge", new[] { 2, 3 } ) ]
    [ InlineData( "booklet", "short-edge", "DuplexFlipShortEdge", new[] { 2, 3 } ) ]
    [ InlineData( "2-up", "manual", "Simplex", new[] { 0, 2 } ) ]
    public async Task TakesSheetsOfPrint( string imposition, string duplex, string printing, int[] sides )
    {
        var print = await PrintRangeBook( await RangeBook(), ( "imposition", imposition ), ( "duplex", duplex ), ( "cropMarks", true ) );
        var taken = await TakeRange( print, PrintPreviewSurface.Sheets, "3" );
        var ( whole, part ) = ( PdfPageSource.Open( [ .. print.SheetsPdf ] ), PdfPageSource.Open( [ .. taken ] ) );
        Assert.Equal( sides.Select( side => RangePages( whole )[ side ] ), RangePages( part ) );
        Assert.Equal( whole.GetMetadata(), part.GetMetadata() );
        foreach ( var pdf in new[] { print.SheetsPdf, taken } )
        {
            var source = Encoding.Latin1.GetString( pdf.AsSpan() );
            Assert.Matches( @"/PrintScaling\s*/None", source );
            Assert.Matches( @$"/Duplex\s*/{printing}\b", source );
        }
    }

    // Issues #418 ("print ranges"; "cancel/progress") and #618 ("page-progression-direction="rtl" orders ... page sheets from right to
    // left"): a viewer that shows two pages of a part at once still reads them from the right, and taking a part can be stopped.
    [ Fact( DisplayName = "A part of a book that is read from right to left is still read that way, and taking a part can be cancelled" ) ]
    public async Task PartKeepsReadingOrder()
    {
        var book = await PrintBodyBook( "", "", string.Concat( Enumerable.Range( 1, 60 ).Select( number => $"<p>Red {number}</p>" ) ), spineAttributes: RightToLeftSpine );
        var print = await PrintRangeBook( book );
        Assert.Matches( @"/Direction\s*/R2L", Encoding.Latin1.GetString( ( await TakeRange( print, PrintPreviewSurface.Pages, "2" ) ).AsSpan() ) );
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => PrintEngine.TakeAsync( print, PrintOutputPart.All( print, PrintPreviewSurface.Pages ), new( true ) ) );
    }

    private static Task<PrintArtifacts> PrintRangeBook( Book book, params ( string Key, object Value )[] settings ) =>
        PrintEngine.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating( [ ( "paper", "A6" ), .. settings ] ), TestContext.Current.CancellationToken );

    private static Task<ImmutableArray<byte>> TakeRange( PrintArtifacts print, PrintPreviewSurface surface, string pages )
    {
        var part = PrintOutputRange.Read( PrintProfileStating( ( "range", "selection" ), ( "rangeCustom", pages ) ) ).Of( print, PrintPreviewView.Default with
        {
            Surface = surface
        } );
        Assert.Equal( ( null, false ), ( part.Problem, part.Whole ) );
        return PrintEngine.TakeAsync( print, part, TestContext.Current.CancellationToken );
    }

    /// <summary>The text of every page with the place of each of its characters.</summary>
    private static string[] RangePages( PdfPageSource pdf ) => [ .. Enumerable.Range( 0, pdf.PageCount ).Select( pdf.GetText ).Select( page =>
        page.Text + string.Concat( page.GetBounds( 0, page.Text.Length ).Select( bounds => FormattableString.Invariant( $" {bounds.X:0.###}/{bounds.Y:0.###}/{bounds.Width:0.###}" ) ) ) ) ];

    /// <summary>Every link as the label of its page and the label of the page, or the address, it leads to.</summary>
    private static string RangeLinks( PdfPageSource pdf )
    {
        var labels = pdf.GetPageLabels();
        return string.Join( ", ",
            labels.SelectMany( ( label, page ) => pdf.GetLinks( page ).Select( link => $"{label} > {( link.Destination is { } target ? labels[ target.PageIndex ] : link.Uri )}" ) ) );
    }

    /// <summary>Every bookmark as its level, its title and the label of its page, a dash where it leads to none.</summary>
    private static string RangeOutline( PdfPageSource pdf )
    {
        var labels = pdf.GetPageLabels();
        return string.Join( " | ",
            pdf.GetOutline().Select( entry => $"{entry.Level} {entry.Title} {( entry.PageIndex is { } page ? labels[ page ] : "-" )}" ) );
    }

    /// <summary>Five chapters of one page, two of them under the first in the contents. The third leads to the fourth, to the first and to a site, the fourth back to the third.</summary>
    private static Task<Book> RangeBook() => PrintContentsBook( "<nav epub:type='toc'><ol><li><a href='prva.xhtml'>Prva</a><ol><li><a href='druga.xhtml'>Druga</a></li><li><a href='treca.xhtml'>Treća</a></li></ol></li><li><a href='cetvrta.xhtml'>Četvrta</a></li><li><a href='peta.xhtml'>Peta</a></li></ol></nav>",
        "<h1>Prva</h1><p>Tekst prve.</p>",
        "<h1>Druga</h1><p>Tekst druge.</p>",
        $"<h1>Treća</h1><p>Vidi <a href='cetvrta.xhtml#циљ'>četvrtu</a>, <a href='prva.xhtml'>prvu</a> i <a href='{RangeSite}'>sajt</a>.</p>",
        "<h1>Četvrta</h1><p id='циљ'>Ciljni pasus.</p><p><a href='treca.xhtml'>Nazad</a></p>",
        "<h1>Peta</h1><p>Kraj.</p>" );
}
