using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// Content the print engine cannot set (#417, "never drop unsupported content silently"), by the smallest markup of each.
public sealed partial class CoreSuite
{
    // Issue #417 ("never drop unsupported content silently"; "SVG and MathML according to documented capabilities"): each
    // of these leaves something of the book out of the print or prints something else than the book says. The print
    // cannot do better yet, so the finding that names the document is what the reader of the print has. mfenced and mlabeledtr
    // were two of them until the print wrote out what they stand for; PrintMathText.Fences and RowLabels hold what they print now.
    [ Theory( DisplayName = "Content the engine leaves out or sets as something else is a finding of the print that names its document" ) ]
    [ InlineData( "iframe", "<iframe src='druga.xhtml'>rezerva</iframe>" ) ]
    [ InlineData( "canvas", "<canvas>rezerva</canvas>" ) ]
    [ InlineData( "video", "<video src='film.mp4'></video>" ) ]
    [ InlineData( "audio", "<audio controls='controls' src='zvuk.mp3'></audio>" ) ]
    [ InlineData( "object", "<object data='film.swf'></object>" ) ]
    [ InlineData( "embed", "<embed src='glava.xhtml'/>" ) ]
    [ InlineData( "input", "<input type='image' src='nema.png' alt='opis'/>" ) ]
    [ InlineData( "select", "<select multiple='multiple'><option>prvi</option><option>drugi</option></select>" ) ]
    [ InlineData( "select", "<select><optgroup label='grupa'><option>prvi</option></optgroup></select>" ) ]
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

    // Issue #417 ("never drop unsupported content silently"): every element of HTML, today's and the old ones a book may still
    // have, is printed with a text in it. The text is on the page or the element is a finding. The exceptions are the elements
    // whose text a browser does not show either: what they hold is a fallback, a source for something else or closed. A dialog
    // without its open attribute is one of the closed ones (HTML, section 15.3.3: dialog:not([open]) has display: none); the print showed it
    // until the engine got that rule, so it stood among the shown ones. An open dialog is printed.
    [ Fact( DisplayName = "The text of every HTML element is printed or its element is a finding, except where a browser hides it too" ) ]
    public async Task EveryElement()
    {
        const string text = "rezerva";
        const string shown = "a abbr acronym address applet area article aside audio b bdi bdo big blink blockquote br button canvas center cite code col colgroup data dd del "
            + "dfn dir div dl dt em embed fieldset figcaption figure font footer form h1 h2 h3 h4 h5 h6 header hgroup hr i iframe img input ins kbd label legend li listing main map "
            + "mark marquee menu nav nobr noscript object ol optgroup option output p param picture pre q rb rt rtc ruby s samp search section slot small source span strike strong sub summary "
            + "sup table tbody td textarea tfoot th thead time tr track tt u ul var video wbr xmp";
        const string hidden = "datalist details dialog meter noembed noframes progress rp script select style template title";
        List<string> lost = [];
        foreach ( var name in $"{shown} {hidden}".Split( ' ' ) )
        {
            var output = await PrintCapability( $"<{name}>{text}</{name}>" );
            if ( output.Layout.Findings.IsEmpty && !PdfText( output ).Contains( text, StringComparison.Ordinal ) )
            {
                lost.Add( name );
            }
        }

        Assert.Equal( hidden.Split( ' ' ), lost );
        Assert.Contains( text, PdfText( await PrintCapability( $"<dialog open='open'>{text}</dialog>" ) ), StringComparison.Ordinal );
    }

    // Issue #417 ("overflow"; "never drop unsupported content silently"): the engine reports words the page cuts off, but
    // not the signs of a formula. A formula that is wider than its page is found by its laid-out width; one that fits is not.
    // In server run 2589 the row with 11 digits was reported: with a font whose digits are wider, such as DejaVu Serif, it does
    // leave the page. The book brings the font now, so 13 digits are the last inside the page and 14 the first past its edge.
    [ Theory( DisplayName = "A formula that runs past the edge of its page is reported with its document, and one that fits is not" ) ]
    [ InlineData( 28, "", true ) ]
    [ InlineData( 28, " aria-hidden='true'", true ) ]
    [ InlineData( 14, "", true ) ]
    [ InlineData( 13, "", false ) ]
    [ InlineData( 11, "", false ) ]
    [ InlineData( 3, "", false ) ]
    public async Task WideFormula( int digits, string attributes, bool cut )
    {
        var number = $"<mn>{new string( '7', digits )}</mn>";
        var findings = ( await PrintMeasuredMath( $"{MathStart.Replace( "<math", "<math" + attributes, StringComparison.Ordinal )}<mrow>{number}<mo>+</mo>{number}<mo>+</mo>{number}</mrow>{MathEnd}" ) ).Layout.Findings;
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
