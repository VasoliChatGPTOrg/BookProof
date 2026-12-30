using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The signs a math font stretches or builds from parts, as the text of the PDF (#417).
public sealed partial class CoreSuite
{
    private const string TallMath = "<mtable><mtr><mtd><mn>1</mn></mtd></mtr><mtr><mtd><mn>2</mn></mtd></mtr><mtr><mtd><mn>3</mn></mtd></mtr>"
        + "<mtr><mtd><mn>4</mn></mtd></mtr><mtr><mtd><mn>5</mn></mtd></mtr><mtr><mtd><mn>6</mn></mtd></mtr></mtable>";

    // Issue #417 ("never drop unsupported content silently"; "SVG and MathML according to documented capabilities"), server run
    // 2571: a font with a MATH table draws an operator as a size variant or from several parts, and the PDF had an invisible
    // character for each of them, so the sign could not be found or copied. The check SupportedContent saw that only where
    // such a font is installed. Here the book brings the font, so every machine takes the same path: the sign is in the text
    // of the PDF once, also where the font repeats one part to build it. A reader of the PDF orders what stands side by side by
    // its place, and the engine paints a radicand before its radical sign, so the order of the signs is not compared.
    [ Theory( DisplayName = "A formula sign that the math font stretches or builds from parts is once in the text of the PDF" ) ]
    [ InlineData( "<mover><mn>3333333333</mn><mo>→</mo></mover>", "3333333333→" ) ]
    [ InlineData( "<munder><mn>3333333333</mn><mo>⏟</mo></munder>", "3333333333⏟" ) ]
    [ InlineData( "<mrow><mo>(</mo><mn>1</mn><mo>)</mo></mrow>", "(1)" ) ]
    [ InlineData( "<mrow><mo>(</mo>" + TallMath + "<mo>)</mo></mrow>", "(123456)" ) ]
    [ InlineData( "<mrow><mo>|</mo>" + TallMath + "<mo>|</mo></mrow>", "|123456|" ) ]
    [ InlineData( "<mstyle displaystyle='true'><mo>∑</mo><mn>1</mn><mo>∫</mo><mn>2</mn></mstyle>", "∑1∫2" ) ]
    [ InlineData( "<msqrt><mn>7</mn></msqrt>", "√7" ) ]
    [ InlineData( "<msqrt>" + TallMath + "</msqrt>", "√123456" ) ]
    public async Task StretchedSigns( string formula, string expected )
    {
        var output = await PrintMeasuredMath( MathStart + formula + MathEnd );
        Assert.Contains( output.Layout.Fonts, font => font.Face.Contains( "STIX Two Math", StringComparison.Ordinal ) );
        Assert.Equal( ( "Formula:" + expected ).Order(), PdfText( output ).Where( sign => sign != '\u200B' && !char.IsWhiteSpace( sign ) ).Order() );
        Assert.Empty( output.Layout.Findings );
    }

    // Issue #417 ("never drop unsupported content silently"; "SVG and MathML according to documented capabilities"): the engine sets
    // a fenced expression as browsers do, as a plain row, so (a, b) was printed as ab. It was a finding before
    // (PrintUnsupported.UnsupportedContent). The signs and their number are those of MathML 3, section 3.3.8.
    [ Theory( DisplayName = "A fenced expression prints its fences and separators, without a finding" ) ]
    [ InlineData( "<mfenced><mn>1</mn><mn>2</mn><mfrac><mn>3</mn><mfenced open='{' close='}'/></mfrac></mfenced>", "(1,2,3{})" ) ]
    [ InlineData( "<mfenced open='[' close=']' separators=' ; , '><mn>1</mn><mn>2</mn><mn>3</mn><mn>4</mn></mfenced>", "[1;2,3,4]" ) ]
    [ InlineData( "<mfenced open='|' close='' separators=''><mn>1</mn><mn>2</mn></mfenced>", "|12" ) ]
    public async Task Fences( string fenced, string expected ) => await PrintsWithoutFindings( $"<msup>{fenced}<mn>8</mn></msup>", expected + "8" );

    // Issue #417, as above: the engine sets the label of a row as no cell of the table, so an equation lost its number.
    // It was a finding before. MathML 3, section 3.5.3, puts the label beside the row, at the side the table names.
    [ Theory( DisplayName = "A labeled row prints its label at the side of the table, without a finding" ) ]
    [ InlineData( "<mtable><mlabeledtr id='prva'><mtd><mtext>(7)</mtext></mtd><mtd><mn>19</mn></mtd></mlabeledtr><mtr><mtd><mn>5</mn></mtd><mtd><mn>6</mn></mtd></mtr></mtable>", "19(7)56" ) ]
    [ InlineData( "<mtable side='left'><mlabeledtr><mtext>(7)</mtext><mtd><mn>19</mn></mtd></mlabeledtr><mtr><mtd><mn>5</mn></mtd></mtr></mtable>", "(7)195" ) ]
    public async Task RowLabels( string formula, string expected ) => await PrintsWithoutFindings( formula, expected );

    // Issue #417 ("never drop unsupported content silently"; "SVG and MathML according to documented capabilities"): books write
    // both with a namespace prefix too (m:math, svg:svg). The HTML reader took such a name for an unknown element and an attribute
    // like viewBox for viewbox, so a drawing lost its scale and its gradient, and a formula its fences, without a finding.
    [ Theory( DisplayName = "Formulas, drawings and text print the same with and without a namespace prefix" ) ]
    [ InlineData( "http://www.w3.org/1998/Math/MathML", "<~math #><~mfenced><~mfrac><~mn>1</~mn><~mn>2</~mn></~mfrac><~mn>3</~mn></~mfenced><~mspace width='1em'/></~math>" ) ]
    [ InlineData( "http://www.w3.org/2000/svg", "<~svg # width='100' height='50' viewBox='0 0 200 100'><~defs><~linearGradient id='boja'><~stop offset='0' stop-color='red'/>"
        + "<~stop offset='1' stop-color='blue'/></~linearGradient></~defs><~rect width='100' height='100' fill='url(#boja)'/><!-- <~a> --><~text x='5' y='20'>a:b</~text></~svg>" ) ]
    [ InlineData( "http://www.w3.org/1999/xhtml", "<~div #>prvi <~b>red</~b><~br/>drugi</~div>" ) ]
    public async Task NamespacePrefixes( string uri, string markup )
    {
        var plain = await PrintMeasuredMath( Written( "", "xmlns" ) );
        var prefixed = await PrintMeasuredMath( Written( "p:", "xmlns:p" ) );
        Assert.Equal( plain.Pdf.AsSpan(), prefixed.Pdf.AsSpan() );
        Assert.Empty( prefixed.Layout.Findings );
        return;

        string Written( string prefix, string declaration ) => markup.Replace( "~", prefix, StringComparison.Ordinal ).Replace( " #", $" {declaration}='{uri}'", StringComparison.Ordinal );
    }

    private static async Task PrintsWithoutFindings( string formula, string expected )
    {
        var output = await PrintMeasuredMath( MathStart + formula + MathEnd );
        Assert.Equal( "Formula:" + expected, string.Concat( PdfText( output ).Where( sign => sign != '\u200B' && !char.IsWhiteSpace( sign ) ) ) );
        Assert.Empty( output.Layout.Findings );
    }

    /// <summary>The A6 print of a formula and the text around it in the math font the book brings, so that its width is the same on every machine.</summary>
    private static async Task<PrintOutput> PrintMeasuredMath( string body )
    {
        const string stylesheet = $"@font-face {{ font-family: 'Probni math'; src: url({PrintTestFontFile}) }} body, math {{ font-family: 'Probni math'; font-size: 10pt }}";
        var book = await PrintFontBook( stylesheet, body, PrintTestFont( "StixTwoMath-Regular.ttf" ) );
        return await PrintOnA6( book, PrintProfileStating( ( "header", "none" ), ( "footer", "none" ) ) );
    }
}
