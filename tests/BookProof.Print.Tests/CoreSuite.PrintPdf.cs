using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Tests;

// The PDF settings of a print (#461): links, compression, the PDF/A formats and the report of what is not applied.
internal sealed partial class CoreSuite
{
    private async Task PrintPdfChecks()
    {
        var book = await PrintContentsBook( null,
            "<h1 id='prva'>Prva glava</h1><p>Vidi <a href='druga.xhtml#cilj'>drugu glavu</a> i <a href='https://example.com/knjiga'>sajt</a>.</p>",
            "<h1>Druga glava</h1><p id='cilj'>Ciljni pasus.</p><p><a href='prva.xhtml'>Nazad</a></p>" );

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
        await Test( "The PDF settings of a print profile are read as the format, links, compression, tagging, images and stages this version applies, and each setting it cannot apply is named",
            () =>
            {
                Check( PrintPdfSettings.Read( PrintProfileStating() ) is
                {
                    Format: PrintPdfFormat.Pdf, WritesLinks: true, Compresses: true, NotApplied.IsEmpty: true, Tagged: false, ImageResolution: 300, ImageQuality: 85, RetainsStages: false,
                    Detail: PrintDiagnosticsDetail.Normal
                }
                       && PrintSettingsAreKnown( PrintPdfSettings.SettingKeys ),
                    "An unstated profile does not read the registry's PDF defaults" );
                Check( PrintPdfSettings.Read( PrintProfileStating( ( "pdfFormat", "pdf-a-2u" ), ( "pdfLinks", false ), ( "debugUncompressed", true ) ) )
                        is { Format: PrintPdfFormat.PdfA2U, WritesLinks: false, Compresses: false, NotApplied.IsEmpty: true },
                    "The stated format, links and compression were not read" );
                Check( PrintPdfSettings.Read( PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ), ( "pdfPretty", true ) ) ) is
                { Format: PrintPdfFormat.PdfUa1, Tagged: true, IsPdfA: false, IndentsStages: false, NotApplied.IsEmpty: true },
                    "pdf-ua-1 does not tag the file, or pdfPretty took effect without debugStages" );

                var stated = PrintPdfSettings.Read( PrintProfileStating( ( "pdfTagged", true ),
                    ( "pdfImageDpi", 150m ),
                    ( "pdfImageQuality", 60m ),
                    ( "pdfPretty", true ),
                    ( "debugLinks", true ),
                    ( "debugStages", true ),
                    ( "verbose", "trace" ) ) );
                Check( stated is
                {
                    Format: PrintPdfFormat.Pdf, Tagged: true, ImageResolution: 150, ImageQuality: 60, RetainsStages: true, IndentsStages: true, Detail: PrintDiagnosticsDetail.Trace,
                    MarksLinks: true, NotApplied.IsEmpty: true, Style: PrintPdfSettings.LinkMarkStyle
                }
                       && PrintPdfSettings.Read( PrintProfileStating() ) is { MarksLinks: false, Style: "" }
                       && PrintPdfSettings.StatedAndApplied( PrintProfileStating( ( "debugLinks", true ), ( "pdfImageDpi", 150m ), ( "verbose", "trace" ) ) )
                           .SequenceEqual( [ "pdfImageDpi", "debugLinks", "verbose" ] ),
                    "The settings this version applies were not read, or the one it cannot apply was not named: " + string.Join( ", ", stated.NotApplied ) );
                return Task.CompletedTask;
            } );

        // Issue #461 ("link/debug options"; "use actual engine capabilities"; "Test PDF structure/text/vector fidelity";
        // "no fake export/print"): the PDF holds the book's links, a link inside the book leading to the page and place of
        // its target in the layout and a web link keeping its address; switching links off writes none and changes
        // nothing else; the text of a page is text in the PDF.
        await Test( "The PDF holds the book's links with the page and place of each target, none when links are switched off, and its pages hold their text as text",
            async () =>
            {
                var before = ResourceBytes( book );
                var linked = await PrintOnA6( book, PrintProfileStating() );
                Check( Links( linked ) == "0>1 | 0>https://example.com/knjiga | 1>0", "The PDF does not hold the book's links with their target pages: " + Links( linked ) );

                var target = linked.Layout.Pages[ 1 ].TextRuns.First( run => run.Text.Contains( "Ciljni", StringComparison.Ordinal ) );
                var destination = Opened( linked ).GetLinks( 0 )[ 0 ].Destination;
                Check( destination is not null && destination.TopPoints <= target.Bounds.Top + PrintMeasureTolerance && destination.TopPoints > target.Bounds.Top - target.Bounds.Height * 2,
                    $"A link inside the book does not lead to the place of its target: {destination?.TopPoints} for a line at {target.Bounds.Top}" );

                var unlinked = await PrintOnA6( book, PrintProfileStating( ( "pdfLinks", false ) ) );
                Check( Links( unlinked ).Length == 0 && PrintPagesText( unlinked.Layout ) == PrintPagesText( linked.Layout ), "Switching links off did not leave them out, or changed the pages" );

                var text = Opened( linked ).GetText( 0 ).Text;
                Check( text.Contains( "Prva glava", StringComparison.Ordinal ) && text.Contains( "drugu glavu", StringComparison.Ordinal ), "The first page of the PDF does not hold its text as text: " + text );
                Check( PrintLeftBook( book, before ), "Writing links changed the book" );
            } );

        // Issue #596 ("pdfPretty/debugLinks/debugStages/verbose"; "Test structure/text/vector fidelity"; Calibre's "mark links"
        // debugging option): marking links draws an outline around each link in the pages the preview shows and the PDF holds,
        // and leaves the text, its place on the pages and the links themselves as they were.
        await Test( "Marking links outlines every link on the written pages and leaves their text, layout and link targets unchanged",
            async () =>
            {
                // The outline colour #d40000 of PrintPdfSettings.LinkMarkStyle as the PDF writes it: the engine fills the outline's region.
                const string linkMarkFill = "0.831 0 0 rg";
                var before = ResourceBytes( book );
                var plain = await PrintOnA6( book, PrintProfileStating( ( "pdfCompress", false ) ) );
                var marked = await PrintOnA6( book, PrintProfileStating( ( "pdfCompress", false ), ( "debugLinks", true ) ) );
                Check( !marked.Pdf.SequenceEqual( plain.Pdf ) && Outlines( marked ) > Outlines( plain ) && Links( marked ) == Links( plain )
                       && PrintPagesText( marked.Layout ) == PrintPagesText( plain.Layout ) && marked.Layout.Findings.IsEmpty
                       && marked.Layout.Pages.SequenceEqual( plain.Layout.Pages, ( left, right ) => left.TextRuns.Select( run => run.Bounds ).SequenceEqual( right.TextRuns.Select( run => run.Bounds ) ) )
                       && PrintLeftBook( book, before ),
                    $"Marked links were not outlined in the PDF alone: {Outlines( marked )} and {Outlines( plain )} red outlines" );
                return;

                static int Outlines( PrintOutput output ) => Encoding.Latin1.GetString( output.Pdf.AsSpan() ).Split( linkMarkFill ).Length - 1;
            } );

        // Issue #461 ("PDF variants", "compression"; "validate PDF/A conformance rather than label"; "report matches actual
        // engine"): page contents are written uncompressed when compression is off, by either setting; the PDF/A formats
        // are read back from the written file as the level it claims; the same profile gives the same bytes. The claim is the engine's: no independent validator
        // runs here, see docs/RUNNER-NOTES-FABLE.md.
        // Issue #593 ("sort/rating fields where applicable or explicit unsupported diagnostics"), changing this #461 check of cc62d49a:
        // the book's series has no place in the schemas PDF/A declares, so a PDF/A print reports exactly that finding.
        await Test( "A print writes uncompressed page contents on request and the PDF/A level the profile states, and reports each PDF setting it did not apply",
            async () =>
            {
                var compressed = await PrintOnA6( book, PrintProfileStating() );
                var plain = await PrintOnA6( book, PrintProfileStating( ( "pdfCompress", false ) ) );
                var debugging = await PrintOnA6( book, PrintProfileStating( ( "debugUncompressed", true ) ) );

                Check( ShowsOperators( plain ) && !ShowsOperators( compressed ) && plain.Pdf.Length > compressed.Pdf.Length && plain.Pdf.SequenceEqual( debugging.Pdf )
                       && Opened( plain ).GetText( 0 ).Text == Opened( compressed ).GetText( 0 ).Text,
                    $"Compression off did not write plain page contents with the same text: {plain.Pdf.Length} and {compressed.Pdf.Length} bytes" );

                ( string Stated, PdfAConformance Level )[] formats = [ ( "pdf", PdfAConformance.None ), ( "pdf-a-2b", PdfAConformance.PdfA2B ), ( "pdf-a-2u", PdfAConformance.PdfA2U ) ];
                foreach ( var ( stated, level ) in formats )
                {
                    var output = await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", stated ) ) );
                    string[] findings = level == PdfAConformance.None ? [] : [ ErrorText.Format( PrintText.PrintMetadataNotInPdfA, "metaSeries, metaSeriesIndex" ) ];
                    Check( Opened( output ).GetConformance().PdfA == level && output.Layout.Findings.Select( finding => finding.Message ).SequenceEqual( findings ) && Links( output ) == Links( compressed )
                           && output.Pdf.SequenceEqual( ( await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", stated ) ) ) ).Pdf ),
                        $"The format {stated} was not written as {level}, or not the same twice: {Opened( output ).GetConformance().PdfA}" );
                }

                // Issue #596 ("tagged PDF/PDF-UA-1 and actual tag recorder"; "Do not claim ... PDF/UA without tags"), changing
                // this check of cc62d49a, which wrote pdf-ua-1 untagged, unclaimed and byte for byte the plain file: it is now
                // tagged and claims PDF/UA-1, and still no PDF/A level; the claim and its tags are checked in
                // CoreSuite.PrintPdfDiagnostics.cs. Nothing is reported as not applied, and the text is the same.
                var accessible = await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ), ( "pdfTagged", true ) ) );
                Check( Opened( accessible ).GetConformance().PdfA == PdfAConformance.None && PrintPdfInspection.Read( accessible.Pdf.AsSpan() ) is { Claims.PdfUa: 1, Structure.HasStructureTree: true }
                       && accessible.Layout.Findings.IsEmpty && Opened( accessible ).GetText( 0 ).Text == Opened( compressed ).GetText( 0 ).Text && Links( accessible ) == Links( compressed ),
                    "pdf-ua-1 was not written tagged and claimed, or changed the text: " + string.Join( "; ", accessible.Layout.Findings.Select( finding => finding.Message ) ) );
                return;

                // An uncompressed content stream shows its text operators; a compressed one does not.
                static bool ShowsOperators( PrintOutput output ) => Encoding.Latin1.GetString( [ .. output.Pdf ] ).Contains( "\nBT\n", StringComparison.Ordinal );
            } );
        return;

        static PdfPageSource Opened( PrintOutput output ) => PdfPageSource.Open( [ .. output.Pdf ] );

        static string Links( PrintOutput output ) => string.Join( " | ",
            Enumerable.Range( 0, output.Layout.PageCount )
                .SelectMany( page => Opened( output ).GetLinks( page ).Select( link => $"{page}>{link.Uri}{link.Destination?.PageIndex}" ) ) );
    }
}
