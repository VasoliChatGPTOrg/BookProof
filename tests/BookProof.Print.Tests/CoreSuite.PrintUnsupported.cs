using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// Content the print engine cannot set (#417, "never drop unsupported content silently"), by the smallest markup of each.
public sealed partial class CoreSuite
{
    // Issue #417 ("never drop unsupported content silently"; "SVG and MathML according to documented capabilities"): each
    // of these leaves something of the book out of the print or prints something else than the book says. The print
    // cannot do better yet, so the finding that names the document is what the reader of the print has.
    [ Theory( DisplayName = "Content the engine leaves out or sets as something else is a finding of the print that names its document" ) ]
    [ InlineData( "iframe", "<iframe src='druga.xhtml'>rezerva</iframe>" ) ]
    [ InlineData( "canvas", "<canvas>rezerva</canvas>" ) ]
    [ InlineData( "video", "<video src='film.mp4'></video>" ) ]
    [ InlineData( "audio", "<audio controls='controls' src='zvuk.mp3'></audio>" ) ]
    [ InlineData( "mfenced", MathStart + "<mfenced><mi>a</mi><mi>b</mi></mfenced>" + MathEnd ) ]
    [ InlineData( "mlabeledtr", MathStart + "<mtable><mlabeledtr><mtd><mtext>oznaka</mtext></mtd><mtd><mn>19</mn></mtd></mlabeledtr></mtable>" + MathEnd ) ]
    [ InlineData( "apply", MathStart + "<apply><plus/><ci>x</ci><cn>41</cn></apply>" + MathEnd ) ]
    [ InlineData( "mstack", MathStart + "<mstack><mn>424</mn><msrow><mo>+</mo><mn>33</mn></msrow><msline/></mstack>" + MathEnd ) ]
    [ InlineData( "mlongdiv", MathStart + "<mlongdiv><mn>5</mn><mn>25</mn></mlongdiv>" + MathEnd ) ]
    [ InlineData( "menclose", MathStart + "<menclose notation='box'><mn>93</mn></menclose>" + MathEnd ) ]
    [ InlineData( "epub:switch", "<epub:switch><epub:case required-namespace='http://www.w3.org/1998/Math/MathML'><p>slučaj</p></epub:case><epub:default><p>podrazumevano</p></epub:default></epub:switch>" ) ]
    public async Task UnsupportedContent( string element, string body )
    {
        var findings = ( await PrintCapability( body ) ).Layout.Findings;
        Assert.Contains( findings, finding => finding.DocumentPath == PrintStyleChapter && finding.Message.Contains( element, StringComparison.Ordinal ) );
    }

    // Issue #417 ("overflow"; "never drop unsupported content silently"): the engine reports words the page cuts off, but
    // not the signs of a formula. A formula that is wider than its page is found by its laid-out width; one that fits is not.
    [ Theory( DisplayName = "A formula that runs past the edge of its page is reported with its document, and one that fits is not" ) ]
    [ InlineData( 28, true ) ]
    [ InlineData( 11, false ) ]
    [ InlineData( 3, false ) ]
    public async Task WideFormula( int digits, bool cut )
    {
        var number = $"<mn>{new string( '7', digits )}</mn>";
        var findings = ( await PrintCapability( $"{MathStart}<mrow>{number}<mo>+</mo>{number}<mo>+</mo>{number}</mrow>{MathEnd}" ) ).Layout.Findings;
        Assert.Equal( cut ? [ ( PrintFindingKind.ContentCutOff, PrintStyleChapter ) ] : [], findings.Select( finding => ( finding.Kind, finding.DocumentPath ) ) );
    }

    // Issue #417 ("source anchors"): the HTML reader adds a tbody the source of a table does not have. The anchor of a cell
    // names the element of the book, so its path must lead to that cell in the book's own XML.
    [ Fact( DisplayName = "A line of a table without a tbody is anchored to an element that the book has" ) ]
    public async Task ImpliedTableBody()
    {
        var book = await PrintBodyBook( "", "", "<table><tr><td>levo</td></tr></table>" );
        var line = ( await PrintOnA6( book, PrintProfileStating() ) ).Layout.Pages[ 0 ].TextRuns.Single();
        Assert.Equal( "/html/body[1]/table[1]/tr[1]/td[1]", line.Source?.ElementPath );
        Assert.Equal( "levo", SourceText( book, line.Source! ) );
    }
}
