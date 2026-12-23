using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The PDF settings of a print (#461): links, compression, the PDF/A formats and the report of what is not applied.
public sealed partial class CoreSuite
{
    // Issue #461 ("Native typed controls for PDF variants, embedding/subsets ... compression, link/debug options";
    // "report warnings and applied/unsupported settings"; mockup fields pdfFormat, pdfLinks, pdfTagged, pdfCompress,
    // pdfImageDpi, pdfPretty, debugLinks, debugStages, debugUncompressed, verbose): the settings are read as what
    // this version applies, and each one it cannot apply as stated is named instead of being claimed.
    // Issue #596 (follow-up of #461: "tagged PDF/PDF-UA-1 and actual tag recorder, image DPI/quality,
    // pdfPretty/debugLinks/debugStages/verbose"), changing this check of cc62d49a, which named pdfFormat pdf-ua-1,
    // pdfTagged, pdfImageDpi, pdfPretty, debugStages and verbose as not applied: those are applied now and read as what
    // the print does (pdf-ua-1 tags the file, pdfPretty waits for debugStages); debugLinks alone is still named.
    // Issue #596 ("pdfPretty/debugLinks/debugStages/verbose"), changing this check of 7d6c0ad2 once more: debugLinks marks
    // every link with an outline now, so it is read as MarksLinks, named as applied and no longer as not applied.
    [ Fact( DisplayName = "The PDF settings of a print profile are read as the format, links, compression, tagging, images and stages this version applies, and each setting it cannot apply is named" ) ]
    public void PdfSettings()
    {
        Assert.True( PrintPdfSettings.Read( PrintProfileStating() ) is { Format: PrintPdfFormat.Pdf, WritesLinks: true, Compresses: true, NotApplied.IsEmpty: true, Tagged: false, ImageResolution: 300, ImageQuality: 85, RetainsStages: false, Detail: PrintDiagnosticsDetail.Normal }
            && PrintSettingsAreKnown( PrintPdfSettings.SettingKeys ),
            "An unstated profile does not read the registry's PDF defaults" );
        Assert.True( PrintPdfSettings.Read( PrintProfileStating( ( "pdfFormat", "pdf-a-2u" ), ( "pdfLinks", false ), ( "debugUncompressed", true ) ) ) is { Format: PrintPdfFormat.PdfA2U, WritesLinks: false, Compresses: false, NotApplied.IsEmpty: true },
            "The stated format, links and compression were not read" );
        Assert.True( PrintPdfSettings.Read( PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ), ( "pdfPretty", true ) ) ) is { Format: PrintPdfFormat.PdfUa1, Tagged: true, IsPdfA: false, IndentsStages: false, NotApplied.IsEmpty: true },
            "pdf-ua-1 does not tag the file, or pdfPretty took effect without debugStages" );
        var stated = PrintPdfSettings.Read( PrintProfileStating( ( "pdfTagged", true ),
            ( "pdfImageDpi", 150m ),
            ( "pdfImageQuality", 60m ),
            ( "pdfPretty", true ),
            ( "debugLinks", true ),
            ( "debugStages", true ),
            ( "verbose", "trace" ) ) );
        Assert.True( stated is { Format: PrintPdfFormat.Pdf, Tagged: true, ImageResolution: 150, ImageQuality: 60, RetainsStages: true, IndentsStages: true, Detail: PrintDiagnosticsDetail.Trace, MarksLinks: true, NotApplied.IsEmpty: true, Style: PrintPdfSettings.LinkMarkStyle }
            && PrintPdfSettings.Read( PrintProfileStating() ) is { MarksLinks: false, Style: "" }
            && PrintPdfSettings.StatedAndApplied( PrintProfileStating( ( "debugLinks", true ), ( "pdfImageDpi", 150m ), ( "verbose", "trace" ) ) ).SequenceEqual( [ "pdfImageDpi", "debugLinks", "verbose" ] ),
            "The settings this version applies were not read, or the one it cannot apply was not named: " + string.Join( ", ", stated.NotApplied ) );
    }

    // Issue #461 ("link/debug options"; "use actual engine capabilities"; "Test PDF structure/text/vector fidelity";
    // "no fake export/print"): the PDF holds the book's links, a link inside the book leading to the page and place of
    // its target in the layout and a web link keeping its address; switching links off writes none and changes
    // nothing else; the text of a page is text in the PDF.
    [ Fact( DisplayName = "The PDF holds the book's links with the page and place of each target, none when links are switched off, and its pages hold their text as text" ) ]
    public async Task PdfContents()
    {
        var book = await PrintContentsBook( null, "<h1 id='prva'>Prva glava</h1><p>Vidi <a href='druga.xhtml#cilj'>drugu glavu</a> i <a href='https://example.com/knjiga'>sajt</a>.</p>", "<h1>Druga glava</h1><p id='cilj'>Ciljni pasus.</p><p><a href='prva.xhtml'>Nazad</a></p>" );
        var before = ResourceBytes( book );
        var linked = await PrintOnA6( book, PrintProfileStating() );
        Assert.True( Links( linked ) == "0>1 | 0>https://example.com/knjiga | 1>0", "The PDF does not hold the book's links with their target pages: " + Links( linked ) );
        var target = linked.Layout.Pages[ 1 ].TextRuns.First( run => run.Text.Contains( "Ciljni", StringComparison.Ordinal ) );
        var destination = Opened( linked ).GetLinks( 0 )[ 0 ].Destination;
        Assert.NotNull( destination );
        Assert.True( destination.TopPoints <= target.Bounds.Top + PrintMeasureTolerance
            && destination.TopPoints > target.Bounds.Top - target.Bounds.Height * 2,
            $"A link inside the book does not lead to the place of its target: {destination.TopPoints} for a line at {target.Bounds.Top}" );
        var unlinked = await PrintOnA6( book, PrintProfileStating( ( "pdfLinks", false ) ) );
        Assert.True( Links( unlinked ).Length == 0
            && PrintPagesText( unlinked.Layout ) == PrintPagesText( linked.Layout ), "Switching links off did not leave them out, or changed the pages" );
        var text = Opened( linked ).GetText( 0 ).Text;
        Assert.True( text.Contains( "Prva glava", StringComparison.Ordinal )
            && text.Contains( "drugu glavu", StringComparison.Ordinal ), "The first page of the PDF does not hold its text as text: " + text );
        Assert.True( PrintLeftBook( book, before ), "Writing links changed the book" );
    }

    // Issue #418 ("searchable PDF with ... links, bookmarks, metadata"), found while its parts were tested: one letter outside Latin-1 in
    // the name of the place a link leads to, or in the stated producer, stopped the whole print, and a web address had a
    // placeholder for each such letter. A place is found by its name in any script, written as it is or percent-encoded, and an
    // address is the URI a browser requests: percent-encoded, with the name of its host in ASCII form.
    [ Theory( DisplayName = "Links to places named in any script, web addresses and the producer in any script reach the PDF" ) ]
    [ InlineData( "pdf" ) ]
    [ InlineData( "pdf-a-2b" ) ]
    [ InlineData( "pdf-ua-1" ) ]
    public async Task PdfInAnyScript( string format )
    {
        const string producer = "Словослагач", encoded = "%D0%B3%D0%BB%D0%B0%D0%B2%D0%B0";
        var book = await PrintContentsBook( "<nav epub:type='toc'><ol><li><a href='druga.xhtml#глава'>Глава</a></li></ol></nav>",
            $"<p><a href='druga.xhtml#глава'>glava</a>, <a href='druga.xhtml#{encoded}'>opet</a>, <a href='https://sr.wikipedia.org/wiki/глава?č=1#глава'>članak</a>, <a href='https://пример.срб/'>sajt</a></p>",
            "<p>Ispred.</p><p id='глава'>Ciljni pasus.</p>" );
        var output = await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", format ), ( "metaProducer", producer ) ) );
        Assert.Equal( $"0>1 | 0>1 | 0>https://sr.wikipedia.org/wiki/{encoded}?%C4%8D=1#{encoded} | 0>https://xn--e1afmkfd.xn--90a3ac/", Links( output ) );
        var pdf = Opened( output );
        var ( before, target ) = ( Line( "Ispred" ), Line( "Ciljni" ) );
        Assert.All( pdf.GetLinks( 0 ).Take( 2 ), link => Assert.InRange( link.Destination!.TopPoints, before.Top + before.Height, target.Top + PrintMeasureTolerance ) );
        Assert.Equal( ( "Глава", 1 ), pdf.GetOutline().Select( entry => ( entry.Title, entry.PageIndex ) ).Single() );
        Assert.Equal( producer, pdf.GetMetadata().Producer );
        return;

        PrintRect Line( string text ) => output.Layout.Pages[ 1 ].TextRuns.First( run => run.Text.Contains( text, StringComparison.Ordinal ) ).Bounds;
    }

    // Issue #596 ("pdfPretty/debugLinks/debugStages/verbose"; "Test structure/text/vector fidelity"; Calibre's "mark links"
    // debugging option): marking links draws an outline around each link in the pages the preview shows and the PDF holds,
    // and leaves the text, its place on the pages and the links themselves as they were.
    [ Fact( DisplayName = "Marking links outlines every link on the written pages and leaves their text, layout and link targets unchanged" ) ]
    public async Task LinkOutlines()
    {
        var book = await PrintContentsBook( null, "<h1 id='prva'>Prva glava</h1><p>Vidi <a href='druga.xhtml#cilj'>drugu glavu</a> i <a href='https://example.com/knjiga'>sajt</a>.</p>", "<h1>Druga glava</h1><p id='cilj'>Ciljni pasus.</p><p><a href='prva.xhtml'>Nazad</a></p>" );
        // The outline colour #d40000 of PrintPdfSettings.LinkMarkStyle as the PDF writes it: the engine fills the outline's region.
        const string linkMarkFill = "0.831 0 0 rg";
        var before = ResourceBytes( book );
        var plain = await PrintOnA6( book, PrintProfileStating( ( "pdfCompress", false ) ) );
        var marked = await PrintOnA6( book, PrintProfileStating( ( "pdfCompress", false ), ( "debugLinks", true ) ) );
        Assert.True( !marked.Pdf.SequenceEqual( plain.Pdf )
            && Outlines( marked ) > Outlines( plain )
            && Links( marked ) == Links( plain )
            && PrintPagesText( marked.Layout ) == PrintPagesText( plain.Layout )
            && marked.Layout.Findings.IsEmpty
            && marked.Layout.Pages.SequenceEqual( plain.Layout.Pages, ( left, right ) => left.TextRuns.Select( run => run.Bounds ).SequenceEqual( right.TextRuns.Select( run => run.Bounds ) ) )
            && PrintLeftBook( book, before ),
            $"Marked links were not outlined in the PDF alone: {Outlines( marked )} and {Outlines( plain )} red outlines" );
        return;
        static int Outlines( PrintOutput output ) => Encoding.Latin1.GetString( output.Pdf.AsSpan() ).Split( linkMarkFill ).Length - 1;
    }

    // Issue #461 ("PDF variants", "compression"; "validate PDF/A conformance rather than label"; "report matches actual
    // engine"): page contents are written uncompressed when compression is off, by either setting; the PDF/A formats
    // are read back from the written file as the level it claims; the same profile gives the same bytes. The claim is the engine's: no independent validator
    // runs here, see docs/RUNNER-NOTES-FABLE.md.
    // Issue #593 ("sort/rating fields where applicable or explicit unsupported diagnostics"), changing this #461 check of cc62d49a:
    // the book's series has no place in the schemas PDF/A declares, so a PDF/A print reports exactly that finding.
    [ Fact( DisplayName = "A print writes uncompressed page contents on request and the PDF/A level the profile states, and reports each PDF setting it did not apply" ) ]
    public async Task UncompressedPdf()
    {
        var book = await PrintContentsBook( null, "<h1 id='prva'>Prva glava</h1><p>Vidi <a href='druga.xhtml#cilj'>drugu glavu</a> i <a href='https://example.com/knjiga'>sajt</a>.</p>", "<h1>Druga glava</h1><p id='cilj'>Ciljni pasus.</p><p><a href='prva.xhtml'>Nazad</a></p>" );
        var compressed = await PrintOnA6( book, PrintProfileStating() );
        var plain = await PrintOnA6( book, PrintProfileStating( ( "pdfCompress", false ) ) );
        var debugging = await PrintOnA6( book, PrintProfileStating( ( "debugUncompressed", true ) ) );
        Assert.True( ShowsOperators( plain )
            && !ShowsOperators( compressed )
            && plain.Pdf.Length > compressed.Pdf.Length
            && plain.Pdf.SequenceEqual( debugging.Pdf )
            && Opened( plain ).GetText( 0 ).Text == Opened( compressed ).GetText( 0 ).Text,
            $"Compression off did not write plain page contents with the same text: {plain.Pdf.Length} and {compressed.Pdf.Length} bytes" );
        ( string Stated, PdfAConformance Level )[] formats = [ ( "pdf", PdfAConformance.None ), ( "pdf-a-2b", PdfAConformance.PdfA2B ), ( "pdf-a-2u", PdfAConformance.PdfA2U ) ];
        foreach ( var ( stated, level ) in formats )
        {
            var output = await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", stated ) ) );
            string[] findings = level == PdfAConformance.None ? [] : [ ErrorText.Format( PrintText.PrintMetadataNotInPdfA, "metaSeries, metaSeriesIndex" ) ];
            Assert.True( Opened( output ).GetConformance().PdfA == level
                && output.Layout.Findings.Select( finding => finding.Message ).SequenceEqual( findings )
                && Links( output ) == Links( compressed )
                && output.Pdf.SequenceEqual( ( await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", stated ) ) ) ).Pdf ),
                $"The format {stated} was not written as {level}, or not the same twice: {Opened( output ).GetConformance().PdfA}" );
        }

        // Issue #596 ("tagged PDF/PDF-UA-1 and actual tag recorder"; "Do not claim ... PDF/UA without tags"), changing
        // this check of cc62d49a, which wrote pdf-ua-1 untagged, unclaimed and byte for byte the plain file: it is now
        // tagged and claims PDF/UA-1, and still no PDF/A level; the claim and its tags are checked in
        // CoreSuite.PrintPdfDiagnostics.cs. Nothing is reported as not applied, and the text is the same.
        var accessible = await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ), ( "pdfTagged", true ) ) );
        Assert.True( Opened( accessible ).GetConformance().PdfA == PdfAConformance.None
            && PrintPdfInspection.Read( accessible.Pdf.AsSpan() ) is { Claims.PdfUa: 1, Structure.HasStructureTree: true }
            && accessible.Layout.Findings.IsEmpty
            && Opened( accessible ).GetText( 0 ).Text == Opened( compressed ).GetText( 0 ).Text
            && Links( accessible ) == Links( compressed ),
            "pdf-ua-1 was not written tagged and claimed, or changed the text: " + string.Join( "; ", accessible.Layout.Findings.Select( finding => finding.Message ) ) );
        return;
        // An uncompressed content stream shows its text operators; a compressed one does not.
        static bool ShowsOperators( PrintOutput output ) => Encoding.Latin1.GetString( [ .. output.Pdf ] ).Contains( "\nBT\n", StringComparison.Ordinal );
    }

    private static PdfPageSource Opened( PrintOutput output ) => PdfPageSource.Open( [ .. output.Pdf ] );

    private static string Links( PrintOutput output ) => string.Join( " | ",
        Enumerable.Range( 0, output.Layout.PageCount ).SelectMany( page => Opened( output ).GetLinks( page ).Select( link => $"{page}>{link.Uri}{link.Destination?.PageIndex}" ) ) );
}
