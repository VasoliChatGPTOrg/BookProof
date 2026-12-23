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

    /// <summary>The A6 print of a formula and the text around it in the math font the book brings, so that its width is the same on every machine.</summary>
    private static async Task<PrintOutput> PrintMeasuredMath( string body )
    {
        const string stylesheet = $"@font-face {{ font-family: 'Probni math'; src: url({PrintTestFontFile}) }} body, math {{ font-family: 'Probni math'; font-size: 10pt }}";
        var book = await PrintFontBook( stylesheet, body, PrintTestFont( "StixTwoMath-Regular.ttf" ) );
        return await PrintOnA6( book, PrintProfileStating( ( "header", "none" ), ( "footer", "none" ) ) );
    }
}
