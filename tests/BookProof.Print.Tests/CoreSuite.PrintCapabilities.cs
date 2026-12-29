using PeachDrawing.PDF;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// What the print engine sets and what it cannot (#417, "Handle ... SVG and MathML according to documented capabilities;
// never drop unsupported content silently"). docs/design/PRINT-CAPABILITIES.md lists the same capabilities and limits.
public sealed partial class CoreSuite
{
    private const string MathStart = "<p>Formula: <math xmlns='http://www.w3.org/1998/Math/MathML'>", MathEnd = "</math></p>";
    private const string PrintDrawnText = "<svg xmlns='http://www.w3.org/2000/svg' width='200' height='40'><text x='5' y='20'>Crtež</text></svg>";
    private const string PrintVerticalText = "<p style='writing-mode: vertical-rl'>Uspravno</p>";

    // Issue #417 ("SVG and MathML according to documented capabilities"): formulas and drawings are set as text and
    // lines of the PDF, not as pictures, so every sign of them can be found and copied there, and nothing is reported.
    [ Theory( DisplayName = "Formulas, drawings and vertical text print as text of the PDF, without a finding" ) ]
    [ InlineData( MathStart + "<mfrac><mn>71</mn><mn>82</mn></mfrac><msqrt><mn>93</mn></msqrt><msup><mn>10</mn><mn>64</mn></msup>" + MathEnd, "71 82 93 10 64" ) ]
    [ InlineData( MathStart + "<mtable><mtr><mtd><mn>11</mn></mtd><mtd><mn>22</mn></mtd></mtr></mtable><mover><mn>33</mn><mo>→</mo></mover>" + MathEnd, "11 22 33 →" ) ]
    [ InlineData( "<svg xmlns='http://www.w3.org/2000/svg' width='200' height='70'><text x='5' y='20'>Crtež</text><foreignObject x='0' y='25' width='150' height='40'>"
        + "<p xmlns='http://www.w3.org/1999/xhtml'>Tekst</p></foreignObject></svg>", "Crtež Tekst" ) ]
    [ InlineData( PrintVerticalText, "Uspravno" ) ]
    [ InlineData( "<p><ruby>osnova<rt>izgovor</rt></ruby></p>", "osnova izgovor" ) ]
    public async Task SupportedContent( string body, string signs )
    {
        var output = await PrintCapability( body );
        var text = PdfText( output );
        Assert.All( signs.Split( ' ' ), sign => Assert.Contains( sign, text, StringComparison.Ordinal ) );
        Assert.Empty( output.Layout.Findings );
    }

    // Issue #417 ("overflow"; "never drop unsupported content silently"): text that is wider than the page cannot be
    // printed whole. It stays in the page model and the finding names the text the page cuts off.
    [ Theory( DisplayName = "Text too wide for its page is reported by the words that are cut off and stays in the page model" ) ]
    [ InlineData( "<p style='white-space: nowrap'>početak AAAAAAAAAAAAAAAAAAAAAAAAA BBBBBBBBBBBBBBBBBBBBBBBBB kraj</p>", "kraj" ) ]
    [ InlineData( "<table><tr><td style='min-width: 300pt'>prva</td><td>druga</td></tr></table>", "druga" ) ]
    public async Task OverflowingContent( string body, string lost )
    {
        var output = await PrintCapability( body );
        Assert.Contains( output.Layout.Findings, finding => finding.Kind == PrintFindingKind.ClippedText && finding.Message.Contains( lost, StringComparison.Ordinal ) );
        Assert.Contains( output.Layout.Pages.SelectMany( page => page.TextRuns ), run => run.Text.Contains( lost, StringComparison.Ordinal ) );
        Assert.DoesNotContain( lost, PdfText( output ), StringComparison.Ordinal );
    }

    // Issue #417 ("overflow"): what is taller than a page goes on behind it. A row, a box kept together and a float that no
    // page holds do not take what follows them out of the print.
    [ Theory( DisplayName = "Content taller than a page loses nothing that follows it" ) ]
    [ InlineData( "<table><tr><td style='height: 700pt'>visoko</td></tr><tr><td>posle</td></tr></table>" ) ]
    [ InlineData( "<div style='height: 900pt; break-inside: avoid'>visoko</div><p>posle</p>" ) ]
    [ InlineData( "<div style='float: left; width: 60pt; height: 800pt'>visoko</div><p>posle</p>" ) ]
    public async Task TallContent( string body )
    {
        var output = await PrintCapability( body );
        var pdf = PdfPageSource.Open( [ .. output.Pdf ] );
        var text = string.Join( ' ', Enumerable.Range( 0, pdf.PageCount ).Select( page => pdf.GetText( page ).Text ) );
        Assert.Contains( "visoko", text, StringComparison.Ordinal );
        Assert.Contains( "posle", text, StringComparison.Ordinal );
        Assert.Empty( output.Layout.Findings );
    }

    // Issue #417 ("Expose immutable page layout with source anchors, glyph/text ... data"; "Document limitations"): two limits
    // of the page model that a reader of it must know. A formula and a drawing are in the PDF but have no line in the
    // model, so a page with nothing else counts as one without text. Vertical text was such a limit until the engine said
    // where it stands (#459, running headers on the pages of a vertical book); it has its lines like any other text. Text that the book's own CSS hides behind
    // a box has its lines in the model but is not in the PDF, and is no finding, because the author asked for it.
    [ Theory( DisplayName = "The page model leaves out the text of formulas and drawings, and keeps the text the book's own CSS hides" ) ]
    [ InlineData( MathStart + "<mn>71</mn>" + MathEnd, "71", false, true ) ]
    [ InlineData( PrintDrawnText, "Crtež", false, true ) ]
    [ InlineData( PrintVerticalText, "Uspravno", true, true ) ]
    [ InlineData( "<div style='overflow: hidden; height: 0'><p>sakriveno</p></div>", "sakriveno", true, false ) ]
    public async Task PageModelLimits( string body, string text, bool inModel, bool inPdf )
    {
        var output = await PrintCapability( body );
        Assert.Empty( output.Layout.Findings );
        Assert.Equal( inModel, output.Layout.Pages.SelectMany( page => page.TextRuns ).Any( run => run.Text.Contains( text, StringComparison.Ordinal ) ) );
        Assert.Equal( inPdf, PdfText( output ).Contains( text, StringComparison.Ordinal ) );
    }

    // Issue #417 ("never drop unsupported content silently"): a picture that is not in the book, remote or damaged leaves its
    // alternate text on the page and a finding that names it. A print loads nothing from a network.
    [ Theory( DisplayName = "A picture that cannot be drawn prints its alternate text and is reported by its address" ) ]
    [ InlineData( "nema.png", "OEBPS/nema.png" ) ]
    [ InlineData( "https://example.invalid/slika.png", "https://example.invalid/slika.png" ) ]
    [ InlineData( "data:image/png;base64,AAAA", "data:image/png;base64,AAAA" ) ]
    public async Task PictureNotDrawn( string address, string named )
    {
        var output = await PrintCapability( $"<p><img src='{address}' alt='opis slike'/></p>" );
        Assert.Contains( output.Layout.Findings, finding => finding.Kind == PrintFindingKind.ImageNotDrawn && finding.Message.Contains( named, StringComparison.Ordinal ) );
        Assert.Contains( "opis slike", PdfText( output ), StringComparison.Ordinal );
    }

    private static async Task<PrintOutput> PrintCapability( string body ) =>
        await PrintOnA6( await PrintBodyBook( "body { font-size: 10pt }", "", body, rootAttributes: " xmlns:epub='http://www.idpf.org/2007/ops'" ), PrintProfileStating( ( "sourceCss", true ) ) );
}
