using PeachDrawing.PDF;
using PeachImage;
using PeachImage.Formats.Jpeg;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.PrintModel.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// Issue #596, the follow-up of #461 (complete PDF conformance, advanced options and stage diagnostics): what the written
// PDF actually holds is read back from its bytes, the tagged structure and the PDF/UA-1 claim come from the engine's tag
// recorder, images are resampled to the stated resolution and quality, and the stages and diagnostics are kept without
// the book's text unless the user includes it.
public sealed partial class CoreSuite
{
    private const string PrintSecretText = "TAJNA-RECENICA", PrintSecretAlt = "TAJNI-OPIS", PrintSecretAddress = "https://tajna.example/put", PrintSecretTitle = "TAJNI-NASLOV", PrintSecretResource = "nema-TAJNE.png";
    // Issue #596 ("Preflight actual trim/media/bleed, resources/fonts"; "Test structure/text/vector fidelity"): the
    // inspection reads the boxes and fonts of the written file itself, independently of the engine, and the checks
    // state them against the size and bleed the profile states, warning where the file differs.
    [ Fact( DisplayName = "The preflight reads the actual page boxes and fonts of the written PDF and compares them with the size and bleed the profile states" ) ]
    public async Task PreflightEvidence()
    {
        var book = await PrintContentsBook( null, $"<h1 id='prva'>Prva glava</h1><p>{PrintSecretText} i <a href='{PrintSecretAddress}'>sajt</a>.</p><table><tr><th>Ime</th></tr><tr><td>Ana</td></tr></table>", "<h1>Druga glava</h1><p>Drugi pasus.</p>" );
        var output = await PrintOnA6( book, PrintProfileStating() );
        var inspection = PrintPdfInspection.Read( output.Pdf.AsSpan() );
        Assert.True( inspection.Pages.Length == output.Layout.PageCount
            && inspection.Pages.All( page => Math.Abs( page.Media.Width - output.Layout.Pages[ 0 ].WidthPoints ) < 0.01
            && page is { Trim: null, Bleed: null } )
            && !inspection.Fonts.IsEmpty
            && inspection.Fonts.All( font => font is { Embedded: true, Subset: true } )
            && inspection.Images.IsEmpty,
            "The inspection did not read the pages and embedded subset fonts of the file: " + string.Join( ", ", inspection.Fonts ) );
        var a6 = new PrintPdfExpectation( 105_000, 148_000, 3_000 );
        var checks = PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( PrintProfileStating() ), a6 );
        var a5 = PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( PrintProfileStating() ), new( 148_000, 210_000, 0 ) );
        var a6Box = ErrorText.Format( PrintModelText.PrintPdfBoxSize, 105.0, 148.0 );
        Assert.True( checks.Any( check => check.Message == ErrorText.Format( PrintModelText.PrintPdfPageBoxes, inspection.Pages.Length, a6Box, PrintModelText.PrintPdfNoBox, PrintModelText.PrintPdfNoBox ) )
            && checks.Any( check => check.Message == ErrorText.Format( PrintModelText.PrintPdfNoBleedBox, 3.0 ) )
            && checks.All( check => check.Severity == PrintPdfCheckSeverity.Note )
            && a5.Any( check => check.Severity == PrintPdfCheckSeverity.Warning
            && check.Message == ErrorText.Format( PrintModelText.PrintPdfPageSizeDiffers, 1, a6Box, 148.0, 210.0 ) ),
            "The checks did not state the actual boxes, the missing bleed box or the different size: " + string.Join( " | ", checks.Concat( a5 ).Select( check => check.Message ) ) );
    }

    // Issue #427 (acceptance audit): the print says which paper it was asked for, so that a check of the written file knows
    // it without the book. The book's own @page rule states it while the profile leaves the paper out, and yields to a
    // profile that states one (the precedence of #444), also where it is important. The paper is the trim of every page
    // (#415): a rule of the book for single pages, such as its first one, gives no page another size.
    [ Theory( DisplayName = "A print names the paper it was asked for, the one the book's page rule states or the profile's own, and every page has it" ) ]
    [ InlineData( "@page { size: A4 landscape }" ) ]
    [ InlineData( "@page { size: A4 landscape !important } @page :first { size: A5 } @page wide { size: A3 !important } p { page: wide }" ) ]
    public async Task PrintNamesItsPaper( string pageCss )
    {
        var book = await PrintBodyBook( pageCss, "", "<h1>Naslov</h1><p>Jedan pasus.</p>" );
        Assert.Equal( ( 297_000, 210_000, PrintSettingOrigin.Document ), await Paper() );
        Assert.Equal( ( 105_000, 148_000, PrintSettingOrigin.Profile ), await Paper( ( "paper", "A6" ), ( "orientation", "portrait" ) ) );
        return;

        async Task<( long Width, long Height, PrintSettingOrigin Origin )> Paper( params ( string Key, object Value )[] settings )
        {
            var print = await PrintEngine.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating( settings ), TestContext.Current.CancellationToken );
            var paper = print.Paper!.Value;
            var pages = PdfPageSource.Open( [ .. print.PagesPdf ] );
            Assert.All( Enumerable.Range( 0, pages.PageCount ).Select( pages.GetPageSize ),
                page =>
                {
                    Assert.Equal( paper.WidthMicrometers / 1000.0, page.Width * 25.4 / 72, 0.1 );
                    Assert.Equal( paper.HeightMicrometers / 1000.0, page.Height * 25.4 / 72, 0.1 );
                } );
            return ( paper.WidthMicrometers, paper.HeightMicrometers, paper.Origin );
        }
    }

    // Issue #596 ("Do not claim PDF/A solely from metadata or PDF/UA without tags"; "Independent PDF/A validator"): a file
    // whose XMP metadata claims PDF/A-2B and PDF/UA-1 while it has no output intent, an unembedded font and no structure
    // tree is a contradiction the preflight blocks, read from the file and not from any label; and every claim says that no
    // independent validator checked it.
    [ Fact( DisplayName = "A file that only claims PDF/A and PDF/UA in its metadata is contradicted by its missing output intent, unembedded font and missing structure tree" ) ]
    public void InvalidPdf()
    {
        var inspection = PrintPdfInspection.Read( ClaimingPdf() );
        var checks = PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( PrintProfileStating( ( "pdfFormat", "pdf-a-2b" ) ) ), new( 210_000, 297_000, 0 ) );
        string[] contradicted = [ ErrorText.Format( PrintModelText.PrintPdfClaimContradicted, "PDF/A-2B", PrintModelText.PrintPdfMissingOutputIntent ),
            ErrorText.Format( PrintModelText.PrintPdfClaimContradicted, "PDF/A-2B", PrintModelText.PrintPdfMissingEmbeddedFonts ),
            ErrorText.Format( PrintModelText.PrintPdfClaimContradicted, "PDF/UA-1", PrintModelText.PrintPdfMissingStructureTree ),
            ErrorText.Format( PrintModelText.PrintPdfFontNotEmbedded, "Helvetica" ) ];
        Assert.True( inspection is { Claims: { PdfA: "2B", PdfUa: 1, HasXmpMetadata: true, HasOutputIntent: false }, Fonts: [ { Name: "Helvetica", Embedded: false } ], Images: [ { PixelWidth: 2, PixelHeight: 2 } image ] }
            && Math.Abs( image.WidthPoints - 144 ) < 0.01
            && Math.Abs( image.Resolution - 1 ) < 0.01
            && contradicted.All( message => checks.Any( check => check.Severity == PrintPdfCheckSeverity.Contradiction
            && check.Message == message ) )
            && checks.Any( check => check.Message == ErrorText.Format( PrintModelText.PrintPdfClaimNotValidated, "PDF/A-2B, PDF/UA-1" ) ),
            "A claim made only in the metadata was not contradicted by the file: " + string.Join( " | ", checks.Select( check => $"{check.Severity} {check.Message}" ) ) );
        Assert.True( Throws<InvalidDataException>( () => PrintPdfInspection.Read( "no PDF"u8 ) ), "Bytes that are no PDF were inspected" );
    }

    // Issue #596 ("tagged PDF/PDF-UA-1 and actual tag recorder"; "Do not claim ... PDF/UA without tags"), superseding
    // the #461 behavior of cc62d49a that wrote pdfTagged and pdf-ua-1 untagged and unclaimed: the engine's tag recorder
    // writes the book's structure, the file claims PDF/UA-1 only with a structure tree, a language and a title, the
    // running matter does not change the text, and a book without a language is tagged without the claim and reported.
    [ Fact( DisplayName = "pdfTagged writes the book's structure, pdf-ua-1 claims PDF/UA-1 only with tags and a language, and a book without a language is reported instead of claimed" ) ]
    public async Task TaggedPdf()
    {
        var book = await PrintContentsBook( null, $"<h1 id='prva'>Prva glava</h1><p>{PrintSecretText} i <a href='{PrintSecretAddress}'>sajt</a>.</p><table><tr><th>Ime</th></tr><tr><td>Ana</td></tr></table>", "<h1>Druga glava</h1><p>Drugi pasus.</p>" );
        var plain = await PrintOnA6( book, PrintProfileStating() );
        var tagged = await PrintOnA6( book, PrintProfileStating( ( "pdfTagged", true ) ) );
        var structure = PrintPdfInspection.Read( tagged.Pdf.AsSpan() ).Structure;
        Assert.True( structure is { HasStructureTree: true, Marked: true, TablesWithoutHeaders: 0 }
            && structure.Elements.GetValueOrDefault( "H1" ) == 2
            && structure.Elements.ContainsKey( "P" )
            && structure.Elements.ContainsKey( "Link" )
            && structure.Elements.ContainsKey( "TH" )
            && !PrintPdfInspection.Read( plain.Pdf.AsSpan() ).Structure.HasStructureTree
            && PdfPageSource.Open( [ .. tagged.Pdf ] ).GetText( 0 ).Text.Contains( PrintSecretText, StringComparison.Ordinal )
            && tagged.Layout.Findings.IsEmpty,
            "The tagged print does not hold the book's structure: " + string.Join( ", ", structure.Elements ) );
        var accessible = await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ) ) );
        var inspection = PrintPdfInspection.Read( accessible.Pdf.AsSpan() );
        var checks = PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ) ) ), new( 105_000, 148_000, 0 ) );
        Assert.True( inspection is { Claims: { PdfUa: 1, PdfA: null }, Structure: { HasStructureTree: true, Marked: true, Language: "sr-Latn", DisplaysTitle: true } }
            && checks.All( check => check.Severity != PrintPdfCheckSeverity.Contradiction )
            && checks.Any( check => check.Message == ErrorText.Format( PrintModelText.PrintPdfClaimNotValidated, "PDF/UA-1" ) )
            && accessible.Layout.Findings.IsEmpty
            && PrintPagesText( accessible.Layout ) == PrintPagesText( plain.Layout ),
            "PDF/UA-1 was not claimed with its tags and language: " + string.Join( " | ", checks.Select( check => check.Message ) ) );
        var unstated = await PrintOnA6( await PrintBodyBook( "", "", "<h1>Naslov</h1><p>Pasus.</p>", null ), PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ) ) );
        var unclaimed = PrintPdfInspection.Read( unstated.Pdf.AsSpan() );
        Assert.True( unclaimed is { Claims.PdfUa: null, Structure.HasStructureTree: true }
            && unstated.Layout.Findings.Select( finding => ( finding.Kind, finding.Message ) ).SequenceEqual( [ ( PrintFindingKind.PdfAccessibilityNotClaimed, PrintText.PrintAccessibilityNeedsLanguage ) ] )
            && PrintPdfPreflight.Read( unclaimed, PrintPdfSettings.Read( PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ) ) ), new( 105_000, 148_000, 0 ) ).Any( check => check is { Severity: PrintPdfCheckSeverity.Warning }
            && check.Message == PrintModelText.PrintPdfAccessibleNotClaimed ),
            "A book without a language claimed PDF/UA-1, or was not reported: " + string.Join( "; ", unstated.Layout.Findings.Select( finding => finding.Message ) ) );
    }

    // Issue #596 ("image DPI/quality"; registry pdfImageDpi "Image target DPI (0 = original)"): an image drawn smaller
    // than its pixels is resampled to the stated resolution and re-encoded at the stated JPEG quality, zero keeps it as
    // the book has it, and an image with too few pixels for the stated resolution is a warning of the preflight.
    [ Fact( DisplayName = "Images are resampled to the stated resolution and JPEG quality, kept with zero, and one with too few pixels is reported" ) ]
    public async Task ImageResampling()
    {
        var photo = await PrintBodyBook( "img { width: 40mm }", "", $"<h1>Slike</h1><p><img alt='Fotografija' src='data:image/jpeg;base64,{SampleJpegBase64( 1200, 900 )}'/></p>" + $"<p><img alt='Sitna' src='data:image/jpeg;base64,{SampleJpegBase64( 60, 45 )}'/></p>" );
        var standard = await PrintOnA6( photo, PrintProfileStating( ( "sourceCss", true ) ) );
        var coarse = await PrintOnA6( photo, PrintProfileStating( ( "sourceCss", true ), ( "pdfImageDpi", 150m ) ) );
        var original = await PrintOnA6( photo, PrintProfileStating( ( "sourceCss", true ), ( "pdfImageDpi", 0m ) ) );
        var rough = await PrintOnA6( photo, PrintProfileStating( ( "sourceCss", true ), ( "pdfImageQuality", 20m ) ) );
        Assert.True( Large( standard ) is { PixelWidth: >= 470 and <= 474 } at300
            && Math.Abs( at300.Resolution - 300 ) < 2
            && Large( coarse ).PixelWidth is >= 235 and <= 238
            && Large( original ).PixelWidth == 1200
            && rough.Pdf.Length < standard.Pdf.Length
            && Large( rough ).PixelWidth == at300.PixelWidth,
            $"Images were not resampled as stated: {Large( standard )}, {Large( coarse )}, {Large( original )}; {rough.Pdf.Length} and {standard.Pdf.Length} bytes" );
        var checks = PrintPdfPreflight.Read( PrintPdfInspection.Read( standard.Pdf.AsSpan() ), PrintPdfSettings.Read( PrintProfileStating() ), new( 105_000, 148_000, 0 ) );
        var low = checks.Where( check => check.Severity == PrintPdfCheckSeverity.Warning ).ToList();
        Assert.True( low is [ { } warning ]
            && warning.Message.Contains( "60 × 45 px", StringComparison.Ordinal )
            && warning.Message.Contains( "300", StringComparison.Ordinal ),
            "The image with too few pixels was not the one warning: " + string.Join( " | ", checks.Select( check => check.Message ) ) );
        return;
        static PrintPdfImage Large( PrintOutput output ) => PrintPdfInspection.Read( output.Pdf.AsSpan() ).Images.MaxBy( image => image.PixelWidth * image.PixelHeight )!;
    }

    // Issue #688 (finding of 2026-12-22, "JPEG images are encoded twice"), which completes #596 ("image DPI/quality"; registry
    // pdfImageDpi "Image target DPI (0 = original)") and #419 ("Export imposed PDF"): encoding a JPEG again only loses detail,
    // so a print does it at most once. An image that keeps its size keeps the book's own bytes on the page and on the sheet. A
    // resampled one is encoded on its page, with the quality the profile states, and the sheet takes those bytes. Every JPEG
    // without a color profile used to be encoded at quality 75 instead, once for the page and once more for the sheet.
    [ Fact( DisplayName = "A JPEG that keeps its size keeps its bytes on the page and on the sheet, and a resampled one is encoded only on its page" ) ]
    public async Task JpegEncodedOnce()
    {
        var file = SampleJpegBase64( 1200, 900 );
        var photo = await PrintBodyBook( "img { width: 40mm }", "", $"<h1>Slika</h1><p><img alt='Fotografija' src='data:image/jpeg;base64,{file}'/></p>" );
        var original = await PageAndSheet( 0 );
        Assert.Equal( Convert.FromBase64String( file ), original.Page );
        Assert.Equal( original.Page, original.Sheet );

        var resampled = await PageAndSheet( 300 );
        Assert.True( resampled.Page.Length < original.Page.Length, "The image was not resampled to 300 pixels per inch" );
        Assert.Equal( resampled.Page, resampled.Sheet );
        return;

        async Task<( byte[] Page, byte[] Sheet )> PageAndSheet( decimal resolution )
        {
            var print = await PrintOnA6( photo, PrintProfileStating( ( "sourceCss", true ), ( "pdfImageDpi", resolution ) ) );
            var ( imposed, _ ) = await PrintImposed( print, ( "sheetOrientation", "portrait" ), ( "duplex", "off" ) );
            return ( EmbeddedJpeg( print.Pdf.AsSpan() ), EmbeddedJpeg( imposed.Pdf.AsSpan() ) );
        }

        static byte[] EmbeddedJpeg( ReadOnlySpan<byte> pdf )
        {
            var start = pdf.IndexOf( JpegStart );
            Assert.True( start >= 0 && start == pdf.LastIndexOf( JpegStart ), "The PDF does not hold exactly one JPEG" );
            var image = pdf[ start .. ];
            return [ .. image[ .. ( image.IndexOf( JpegEnd ) + JpegEnd.Length ) ] ];
        }
    }

    /// <summary>The start-of-image marker with the first byte of the marker that follows it, and the end-of-image marker.</summary>
    private static ReadOnlySpan<byte> JpegStart => [ 0xFF, 0xD8, 0xFF ];

    private static ReadOnlySpan<byte> JpegEnd => [ 0xFF, 0xD9 ];

    // Issue #596 ("pdfPretty/debugLinks/debugStages/verbose, prepared tree/CSS/layout snapshots and downloadable
    // diagnostics with no source-data leakage"; "report warnings and applied/unsupported settings" of #461): debugStages
    // keeps the prepared markup, indented with pdfPretty, the print stylesheet and the layout; the diagnostics without the
    // book's text hold none of its words, addresses, paths, free-text settings or finding explanations, with it they do;
    // verbose decides how much they list; debugLinks alone stays reported as not applied.
    // Issue #596 ("pdfPretty/debugLinks/debugStages/verbose"), changing this check: debugLinks outlines the links now, so its
    // rule is in the kept print stylesheet, no finding reports it as not applied and the settings list it as applied.
    [ Fact( DisplayName = "Diagnostics keep the stages debugStages retains, leak no book text unless the user includes it, follow verbose, and name each setting as applied or not" ) ]
    public async Task DiagnosticEvidence()
    {
        var source = await PrintContentsBook( null, $"<h1>Prva glava</h1><p>{PrintSecretText} <a href='{PrintSecretAddress}'>veza</a> <img id='tajni-id' alt='{PrintSecretAlt}' src='{PrintSecretResource}'/></p>" );
        ( string, object )[] debugging = [ ( "debugStages", true ), ( "pdfPretty", true ), ( "verbose", "trace" ), ( "metaTitle", PrintSecretTitle ), ( "debugLinks", true ) ];
        var profile = PrintProfileStating( debugging );
        var output = await PrintOnA6( source, profile );
        var stages = output.Stages ?? throw new InvalidOperationException( "debugStages kept no stages" );
        Assert.True( stages.PreparedMarkup.Contains( "\n  ", StringComparison.Ordinal )
            && stages.PreparedMarkup.Contains( PrintSecretText, StringComparison.Ordinal )
            && stages.PrintStylesheet.Contains( PrintPdfSettings.LinkMarkStyle, StringComparison.Ordinal )
            && stages.Layout.Length == output.Layout.PageCount
            && stages.Layout.SelectMany( page => page.Lines ).Any( line => line.Text.Contains( PrintSecretText, StringComparison.Ordinal ) )
            && output.Layout.Findings.All( finding => finding.Kind != PrintFindingKind.PdfSettingNotApplied )
            && output.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.UnavailableResource ),
            "debugStages did not keep the indented markup, the stylesheet and the layout" );
        Assert.True( ( await PrintOnA6( source, PrintProfileStating() ) ).Stages is null
            && !( await PrintOnA6( source, PrintProfileStating( ( "debugStages", true ) ) ) ).Stages!.PreparedMarkup.Contains( "\n  ", StringComparison.Ordinal ),
            "Stages were kept without debugStages, or indented without pdfPretty" );
        var content = Diagnosed( output, profile );
        var redacted = ArchiveEntries( PrintDiagnostics.Write( content, false ) );
        var included = ArchiveEntries( PrintDiagnostics.Write( content, true ) );
        string[] secrets = [ PrintSecretText, PrintSecretAlt, PrintSecretAddress, "tajna.example", PrintSecretTitle, PrintSecretResource, "tajni-id", "TAJN" ];
        Assert.True( redacted.Keys.Order( StringComparer.Ordinal ).SequenceEqual( [ "README.txt", "checks.txt", "findings.txt", "inspection.txt", "settings.txt", "stages/layout.txt", "stages/prepared.xhtml", "stages/print.css", "summary.txt" ] )
            && !redacted.Values.Any( text => text.Contains( "TAJN", StringComparison.OrdinalIgnoreCase )
            || text.Contains( "tajna", StringComparison.OrdinalIgnoreCase ) )
            && redacted[ "settings.txt" ].Contains( $"metaTitle = [{PrintSecretTitle.Length}]", StringComparison.Ordinal )
            && redacted[ "settings.txt" ].Contains( "debugLinks = true (applied)", StringComparison.Ordinal )
            && redacted[ "settings.txt" ].Contains( "pdfImageDpi = 300 (applied)", StringComparison.Ordinal )
            && redacted[ "findings.txt" ].Contains( "UnavailableResource | page", StringComparison.Ordinal )
            && redacted[ "stages/prepared.xhtml" ].Contains( "<h1", StringComparison.Ordinal )
            && redacted[ "stages/prepared.xhtml" ].Contains( $"[{PrintSecretText.Length + 1}]", StringComparison.Ordinal )
            && redacted[ "stages/layout.txt" ].Contains( "  [", StringComparison.Ordinal )
            && redacted[ "inspection.txt" ].Contains( "page 1 media:", StringComparison.Ordinal )
            && redacted[ "README.txt" ] == PrintModelText.PrintDiagnosticsWithoutBookText,
            "The diagnostics without the book's text leak it or lack an entry: " + string.Join( "\n---\n", redacted.Select( entry => entry.Key + "\n" + entry.Value ) ) );
        Assert.True( secrets.Take( 6 ).All( secret => included.Values.Any( text => text.Contains( secret, StringComparison.Ordinal ) ) )
            && included.ContainsKey( "report.txt" )
            && included[ "README.txt" ] == PrintModelText.PrintDiagnosticsWithBookText
            && PrintDiagnostics.Write( content, false ).SequenceEqual( PrintDiagnostics.Write( content, false ) ),
            "The diagnostics with the book's text do not hold it, or the same content gave other bytes" );
        var quiet = PrintProfileStating( ( "debugStages", true ) );
        var normal = ArchiveEntries( PrintDiagnostics.Write( Diagnosed( await PrintOnA6( source, quiet ), quiet ), false ) );
        Assert.True( !normal[ "inspection.txt" ].Contains( "page 1 media:", StringComparison.Ordinal )
            && !normal[ "stages/layout.txt" ].Contains( "  [", StringComparison.Ordinal )
            && !normal.ContainsKey( "report.txt" ), "Normal diagnostics list the detail of the detailed and trace levels" );
        return;
        static PrintDiagnosticsContent Diagnosed( PrintOutput output, PrintProfile profile )
        {
            var inspection = PrintPdfInspection.Read( output.Pdf.AsSpan() );
            return new( profile,
                "pages",
                output.Layout.PageCount,
                0,
                inspection,
                PrintPdfPreflight.Read( inspection, PrintPdfSettings.Read( profile ), new( 105_000, 148_000, 0 ) ),
                [ .. output.Layout.Findings.Select( finding => new PrintDiagnosticFinding( finding.Kind.ToString(), finding.Message, finding.DocumentPath, finding.PageIndex ) ) ],
                output.Stages,
                string.Join( "\n", output.Layout.Findings.Select( finding => finding.Message ) ) );
        }

        static Dictionary<string, string> ArchiveEntries( byte[] zip )
        {
            using var archive = new ZipArchive( new MemoryStream( zip ), ZipArchiveMode.Read );
            Dictionary<string, string> entries = [];
            foreach ( var entry in archive.Entries )
            {
                using var data = new MemoryStream();
                using ( var stream = entry.Open() )
                {
                    stream.CopyTo( data );
                }

                entries[ entry.FullName ] = Encoding.UTF8.GetString( data.ToArray() );
            }

            return entries;
        }
    }

    // A JPEG of the given size whose pixels vary, so that resampling and quality change its bytes.
    private static string SampleJpegBase64( int width, int height )
    {
        using var image = Image.Create( width, height, PixelFormat.Rgb24 );
        for ( var y = 0; y < height; y ++ )
        {
            var row = image.GetRowSpan( y );
            for ( var x = 0; x < row.Length; x ++ )
            {
                row[ x ] = ( byte ) ( ( x * 7 + y * 13 ) % 256 );
            }
        }

        using var encoded = new MemoryStream();
        image.Save( encoded, "jpeg", new JpegEncoderOptions
        {
            Quality = 95
        } );
        return Convert.ToBase64String( encoded.ToArray() );
    }

    // A hand-written PDF that claims PDF/A-2B and PDF/UA-1 in its XMP metadata only: an unembedded Helvetica, no
    // output intent, no structure tree, and a 2 × 2 pixel image drawn two inches wide.
    private static byte[] ClaimingPdf()
    {
        const string xmp = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description rdf:about='' " + "xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' xmlns:pdfuaid='http://www.aiim.org/pdfua/ns/id/' pdfaid:part='2' pdfaid:conformance='B'><pdfuaid:part>1</pdfuaid:part>" + "</rdf:Description></rdf:RDF></x:xmpmeta>";
        const string content = "q 144 0 0 72 36 700 cm /Im1 Do Q BT /F1 12 Tf 72 650 Td (Hi) Tj ET";
        string[] objects = [ "<< /Type /Catalog /Pages 2 0 R /Metadata 6 0 R >>", "<< /Type /Pages /Kids [ 3 0 R ] /Count 1 /MediaBox [ 0 0 595.28 841.89 ] >>", "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 4 0 R >> /XObject << /Im1 7 0 R >> >> /Contents 5 0 R >>", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", $"<< /Length {content.Length} >>\nstream\n{content}\nendstream", $"<< /Type /Metadata /Subtype /XML /Length {xmp.Length} >>\nstream\n{xmp}\nendstream", "<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Length 4 >>\nstream\nabcd\nendstream" ];
        var text = "%PDF-1.7\n" + string.Concat( objects.Select( ( body, index ) => $"{index + 1} 0 obj\n{body}\nendobj\n" ) ) + "trailer\n<< /Root 1 0 R /Size 8 >>\n%%EOF\n";
        return Encoding.Latin1.GetBytes( text );
    }
}
