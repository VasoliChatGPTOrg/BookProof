using System.Globalization;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// Which declarations hold in a print: what the profile states and the print writes itself against the CSS of the book, and the defaults of
// the print behind it (#444 "resolve author CSS, profile overrides, explicit zero/empty inherit, @page and device defaults deterministically").
// Found by the acceptance audit of #427.
public sealed partial class CoreSuite
{
    // Issues #444 and #448 ("define exact/min/normal precedence"): a value the profile states holds against every declaration of the book,
    // also against important ones in its stylesheet, its style elements and its style attributes, while a value the profile leaves out is
    // the book's. The engine used to let the book's important declarations win.
    [ Fact( DisplayName = "A paragraph value the profile states holds against the book's important declarations, and one it leaves out is the book's" ) ]
    public async Task StatedValuesHoldAgainstImportantOnes()
    {
        const string important = "font-size: 10pt !important; line-height: 30pt !important; text-indent: 40pt !important; margin: 0 !important; text-align: left !important";
        foreach ( var ( stylesheet, styleElement, attribute ) in new[]
        {
            ( $"p {{ {important} }}", "", "" ),
            ( "", $"p#nema, section p, p {{ {important} }}", "" ),
            ( "", "", $" style='{important}'" )
        } )
        {
            var book = await PrintStyleBook( PrintParagraphBase + stylesheet, styleElement, attribute );
            Assert.Equal( ( 30, 40 ), await Measured( book ) );
            Assert.Equal( ( 14, 7.5 ), await Measured( book, ( "exactLine", 14 ), ( "indent", 10 ) ) );
        }

        return;

        static async Task<( double LineHeight, double Indent )> Measured( Book book, params ( string Key, object Value )[] settings )
        {
            var layout = ( await PrintParagraphBook( book, PrintProfileStating( settings ) ) ).Layout;
            var lines = PrintParagraphLines( layout );
            return ( Math.Round( PrintParagraphGaps( layout )[ 0 ], 1 ), Math.Round( lines[ 0 ].Left - lines[ 1 ].Left, 1 ) );
        }
    }

    // Issue #450 (extraCss, applied after the book's own stylesheets): the profile's own CSS is its last word. An important declaration there
    // holds over a value the profile states with a setting, where the selector is as specific, and over an important one of the book, as it
    // did before the settings held over the book's; a normal one holds over the book's rules of the same specificity. A page rule
    // there does not change the sheet and the margins, which the paper and margin settings decide.
    [ Fact( DisplayName = "An important declaration of the profile's print-only CSS holds over the values the profile states, and its page rules leave the sheet as it is" ) ]
    public async Task PrintOnlyCssIsTheLastWord()
    {
        var book = await PrintBodyBook( "p { margin: 0; line-height: 20pt; text-indent: 0 }", "", "<h1>Naslov</h1><p>Prvi pasus.</p><p class='stih' style='text-indent: 12pt !important'>Stih.</p><p>Treci pasus.</p>" );
        Assert.Equal( "15 15 / 0 0 0", await Placed() );
        Assert.Equal( "15 15 / 0 24 0", await Placed( ( "extraCss", ".stih { text-indent: 24pt !important }" ) ) );
        Assert.Equal( "30 30 / 0 0 0", await Placed( ( "extraCss", "@media print { p { line-height: 30pt !important } @page { size: A3 !important } } @page { size: A3 !important; margin: 50mm !important } h1 { color: navy }" ) ) );
        Assert.Equal( "15 15 / 0 0 0", await Placed( ( "extraCss", "p { line-height: 30pt; text-indent: 24pt }" ) ) );
        Assert.Equal( "p { a: b }  @media print {  q { e: f } } h1 { c: d }", PrintExtraCss.Read( "p { a: b } @page { size: A3; @top-left { content: 'x' } } @media print { @page :first { margin: 0 } q { e: f } } h1 { c: d }" ).StyleRules );
        return;

        async Task<string> Placed( params ( string Key, object Value )[] settings )
        {
            var layout = ( await PrintParagraphBook( book, PrintProfileStating( [ ( "exactLine", 15 ), ( "indent", 0 ), .. settings ] ) ) ).Layout;
            var ( gaps, lines ) = ( PrintParagraphGaps( layout ), PrintParagraphLines( layout ) );
            Assert.Equal( 297.64, layout.Pages[ 0 ].WidthPoints, 1 );
            return $"{string.Join( " ", gaps.Select( gap => Math.Round( gap ) ) )} / {string.Join( " ", lines.Select( line => Math.Round( line.Left - lines[ 0 ].Left ) ) )}";
        }
    }

    // Issue #448 ("preserve source unless overridden"): a default of the print yields to every rule of the book, a rule for all elements
    // included, which many books start with (* { margin: 0 }) and which the default space after a paragraph used to win over. The default
    // size of the text stays what such a rule is relative to.
    [ Fact( DisplayName = "The defaults of a print yield to a rule the book has for all its elements, which is relative to the default size of the text" ) ]
    public async Task DefaultsYieldToRulesForAllElements()
    {
        const string body = "<h1>Naslov</h1><p>Prvi pasus.</p><p>Drugi pasus.</p><p>Treci pasus.</p>";
        Assert.Equal( "20 20", await Gaps( "* { margin: 0; line-height: 20pt }" ) );
        Assert.Equal( "20 20", await Gaps( "p { margin: 0; line-height: 20pt }" ) );
        Assert.Equal( "26 26", await Gaps( "* { line-height: 20pt }" ) );

        // The code is as large as the text (11 points unless the profile states a size) where the book says so, and 10 points by default.
        var ( text, plain ) = ( await Width( "p { font-family: monospace }", "<p>Kod</p>" ), await Width( "", "<pre>Kod</pre>" ) );
        Assert.Equal( 11.0 / 10, text / plain, 2 );
        Assert.Equal( text, await Width( "* { font-size: 100% }", "<pre>Kod</pre>" ), 2 );
        Assert.Equal( text, await Width( "* { font-size: 100% } p { font-family: monospace }", "<p>Kod</p>" ), 2 );
        return;

        static async Task<string> Gaps( string stylesheet ) => string.Join( " ",
            PrintParagraphGaps( ( await PrintOnA6( await PrintBodyBook( stylesheet, "", body ), PrintProfileStating() ) ).Layout ).Select( gap => Math.Round( gap ).ToString( CultureInfo.InvariantCulture ) ) );

        static async Task<double> Width( string stylesheet, string code ) => ( await PrintOnA6( await PrintBodyBook( stylesheet, "", code ), PrintProfileStating() ) ).Layout.Pages[ 0 ].TextRuns.Single().Bounds.Width;
    }

    // Issue #453 (setting chapterMark) and #460 ("print placement at page/section/end according to profile"): the breaks and
    // the notes the profile asks for do not depend on what the book's CSS says of the same elements.
    [ Fact( DisplayName = "The chapter breaks and the notes at the foot of the page hold against the book's own breaks and floats, important ones included" ) ]
    public async Task StructureHoldsAgainstBook()
    {
        const string text = "<h1 class='glava'>Prva</h1><p>Tekst prve.</p><h1 class='glava' id='druga'>Druga</h1><p>Tekst druge.</p>";
        foreach ( var css in new[]
        {
            "", ".glava { break-before: auto }", "#druga { page-break-before: avoid }", "h1 { break-before: avoid !important }"
        } )
        {
            var layout = ( await PrintOnA6( await PrintBodyBook( css, "", text ), PrintProfileStating( ( "chapterXpath", "//h:h1" ), ( "chapterMark", "page-break" ) ) ) ).Layout;
            Assert.Equal( $"{css}: Prva Tekst prve. | Druga Tekst druge.", $"{css}: {PrintFlowText( layout )}" );
        }

        const string notes = "<p>Tekst<a href='#n' epub:type='noteref'>1</a>.</p><aside id='n' class='nap' epub:type='footnote'><p>Napomena.</p></aside><p>Kraj.</p>";
        foreach ( var css in new[]
        {
            "", ".nap { float: left }", "aside { float: none !important }", ".nap::footnote-call { content: 'x'; font-size: 20pt } .nap::footnote-marker { content: 'y' }"
        } )
        {
            var layout = ( await PrintOnA6( await PrintBodyBook( css, "", notes, rootAttributes: " xmlns:epub='http://www.idpf.org/2007/ops'" ), PrintProfileStating() ) ).Layout;
            Assert.Equal( $"{css}: Tekst 1 . Kraj. Napomena.", $"{css}: {PrintFlowText( layout )}" );
            Assert.True( layout.Pages[ 0 ].TextRuns.Single( run => run.Text.Contains( "Napomena", StringComparison.Ordinal ) ).Bounds.Top > layout.Pages[ 0 ].HeightPoints * 0.75,
                css );
        }
    }

    // Issues #457 ("optional title/metadata page"), #458 ("Printable TOC") and #595 (printed index): the pages the print writes itself
    // keep their form whatever the profile and the book say of paragraphs: the title page is centred, the contents start at the side their
    // language starts at, each level further in.
    [ Fact( DisplayName = "The generated title page stays centred and the generated contents keep their levels whatever the profile and the book say of paragraphs" ) ]
    public async Task GeneratedPagesKeepTheirForm()
    {
        const string text = "<h1>Prva</h1><p>Tekst prve.</p><h2>Druga</h2><p>Tekst druge.</p>";
        ( string Css, ( string Key, object Value )[] Settings )[] cases =
        [
            ( "", [] ),
            ( "", [ ( "align", "right" ), ( "indent", 30 ), ( "spaceBefore", 1 ), ( "spaceAfter", 2 ) ] ),
            ( "h1 { text-align: left; text-indent: 1em; margin: 0 } p { text-align: justify; text-indent: 2em; margin: 0 0 1em }", [] ),
            ( "p { text-align: right !important; text-indent: 30pt !important; margin: 12pt 12pt 24pt !important }", [] ),
            ( "", [ ( "blankLine", true ) ] )
        ];
        ( double Centre, double Left )? form = null;
        foreach ( var ( css, settings ) in cases )
        {
            var profile = PrintProfileStating( [ ( "metaAuthor", "Pisac" ), ( "coverMode", "generated-title-page" ), ( "tocPlacement", "beginning" ), ( "tocMode", "generate-from-headings" ), ( "tocTitle", "Sadrzaj" ), .. settings ] );
            var pages = ( await PrintOnA6( await PrintBodyBook( css, "", text ), profile ) ).Layout.Pages;
            var ( title, author ) = ( Run( pages[ 0 ], "Stilovi" ), Run( pages[ 0 ], "Pisac" ) );
            var ( first, second ) = ( Run( pages[ 1 ], "Prva" ), Run( pages[ 1 ], "Druga" ) );
            var ( centre, left ) = form ??= ( title.Left + title.Width / 2, first.Left );
            Assert.Equal( centre, title.Left + title.Width / 2, 1 );
            Assert.Equal( centre, author.Left + author.Width / 2, 1 );
            Assert.Equal( left, first.Left, 1 );
            Assert.Equal( left + 16.5, second.Left, 1 );
            Assert.True( second.Top - first.Top < 22, $"The lines of the contents stand {second.Top - first.Top} points apart: {css} {string.Join( " ", settings )}" );
        }

        return;

        static PrintRect Run( PrintPage page, string text ) => page.TextRuns.First( run => run.Text.Trim() == text ).Bounds;
    }
}
