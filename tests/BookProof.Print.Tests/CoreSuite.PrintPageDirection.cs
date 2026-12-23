using PeachDrawing.PDF;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The print of a book that is read from right to left (#618): its binding edge and the pages the print writes itself.
public sealed partial class CoreSuite
{
    private const string RightToLeftSpine = " page-progression-direction='rtl'";

    // Issue #618 ("page-progression-direction="rtl" orders reading columns and page sheets from right to left"): the engine lays such a
    // book out as one bound on its right edge, so its first page has the outer margin on the left, its sheets hold the pages from
    // the right, and the PDF says that it is read that way. It is byte for byte the print of the same book with the right edge in
    // the profile, and with the left edge in the profile that of a book whose spine states nothing. The book keeps its bytes.
    [ Fact( DisplayName = "A book whose pages run from right to left prints bound on its right edge, in its pages, its sheets and its PDF, unless the profile states the left edge" ) ]
    public async Task PrintsBoundRight()
    {
        var rightToLeft = await LinesBook( RightToLeftSpine );
        var before = ResourceBytes( rightToLeft );
        var print = await Render( rightToLeft );
        Assert.True( print.PageCount > 2, "The sample does not fill three pages" );

        const double outer = 16 * 72 / 25.4, inner = ( 23 + 4 ) * 72 / 25.4;
        var pages = PdfPageSource.Open( [ .. print.PagesPdf ] );
        Assert.Equal( [ outer, inner, outer ], Enumerable.Range( 0, 3 ).Select( page => LeftOf( pages.GetText( page ) ) ), NearlyEqual );
        Assert.Equal( [ 1, 0 ], print.Sheets.Sides[ 0 ].Pages );
        Assert.Matches( @"/Direction\s*/R2L", Encoding.Latin1.GetString( print.PagesPdf.AsSpan() ) );

        var unstated = await LinesBook( "" );
        AssertSamePrint( await Render( unstated, ( "binding", "right" ) ), print );
        var stated = await Render( rightToLeft, ( "binding", "left" ) );
        AssertSamePrint( await Render( unstated ), stated );
        Assert.Equal( [ 0, 1 ], stated.Sheets.Sides[ 0 ].Pages );
        Assert.DoesNotContain( "/R2L", Encoding.Latin1.GetString( stated.PagesPdf.AsSpan() ), StringComparison.Ordinal );
        Assert.True( PrintLeftBook( rightToLeft, before ), "Printing changed the book" );
        return;

        static Task<Book> LinesBook( string spine ) => PrintBodyBook( "p { margin: 0; text-indent: 0; text-align: left }", "", string.Concat( Enumerable.Range( 1, 60 ).Select( number => $"<p>Red {number}</p>" ) ), spineAttributes: spine );

        static Task<PrintArtifacts> Render( Book source, params ( string Key, object Value )[] settings ) => PrintEngine.RenderAsync( BookSnapshot.Capture( source, ct: TestContext.Current.CancellationToken ),
            PrintProfileStating( [ ( "paper", "A6" ), ( "sheetPaper", "A4" ), ( "imposition", "2-up" ), ( "sourceCss", true ), .. settings ] ),
            TestContext.Current.CancellationToken );

        static double LeftOf( PdfPageText page ) => page.GetBounds( page.Text.IndexOf( "Red", StringComparison.Ordinal ), 1 )[ 0 ].X;

        static void AssertSamePrint( PrintArtifacts expected, PrintArtifacts actual )
        {
            Assert.True( expected.PagesPdf.SequenceEqual( actual.PagesPdf ), "The pages differ" );
            Assert.True( expected.SheetsPdf.SequenceEqual( actual.SheetsPdf ), "The sheets differ" );
        }
    }

    // Issue #618 ("base direction from `dir` … and the book's language"): the pages a print writes itself are in the language of the
    // output (#593, #689), so in a language written from right to left their lines begin at the right: an entry of the contents
    // stands there with its page at the left, a lower level is indented from the right, the terms of the index and the notes begin
    // there too, and "page / pages" in the footer is read from the right. The documents of the book keep the direction they state.
    [ Fact( DisplayName = "The contents, the index, the collected notes and the running text of a book in a right-to-left language begin at the right, and its documents keep the direction they state" ) ]
    public async Task GeneratedPagesReadInTheirLanguage()
    {
        var hebrew = await PrintGeneratedPages( "he", "" );
        var serbian = await PrintGeneratedPages( "sr-Latn", "" );
        const int contents = 1, chapter = 2, notes = 3, index = 4;
        const double levelIndent = 1.5 * GeneratedFontPoints;

        Assert.Equal( [ GeneratedRight, GeneratedRight - levelIndent, GeneratedLeft ],
            [ At( hebrew, "Uvod", contents ).Right, At( hebrew, "Prvi deo", contents ).Right, At( hebrew, "3", contents ).Left ],
            NearlyEqual );
        Assert.Equal( [ GeneratedLeft, GeneratedLeft + levelIndent, GeneratedRight ],
            [ At( serbian, "Uvod", contents ).Left, At( serbian, "Prvi deo", contents ).Left, At( serbian, "3", contents ).Right ],
            NearlyEqual );

        // #675. Source Sans 3 advances the t in "Kant," by 345 instead of 338 design units (1000 units per em).
        // The RTL line includes that spacing, while the PDF selection ends at the unadjusted glyph edge.
        const double beforeComma = ( 345 - 338 ) * GeneratedFontPoints / 1000.0;
        Assert.Equal( GeneratedRight, At( hebrew, "1", notes ).Right, NearlyEqual );
        Assert.Equal( GeneratedRight - beforeComma, At( hebrew, "Kant", index ).Right, NearlyEqual );
        Assert.True( At( hebrew, "Napomena", notes ).Right < At( hebrew, "1", notes ).Left && At( hebrew, "3", index ).Right < At( hebrew, "Kant", index ).Left,
            "A note or the pages of a term do not follow on the left" );
        Assert.Equal( [ GeneratedLeft, GeneratedLeft ], [ At( serbian, "1", notes ).Left, At( serbian, "Kant", index ).Left ], NearlyEqual );

        Assert.True( At( hebrew, "4", notes ).Left > At( hebrew, "5", notes ).Right && At( serbian, "4", notes ).Right < At( serbian, "5", notes ).Left,
            "The page and the number of pages are not in the order of the language" );
        Assert.Equal( [ GeneratedLeft, GeneratedLeft ], [ At( hebrew, "Tekst", chapter ).Left, At( serbian, "Tekst", chapter ).Left ], NearlyEqual );
        Assert.Matches( "<bookproof-document [^>]*class=\"bookproof-title-page\"[^>]* dir=\"rtl\"", hebrew.Stages!.PreparedMarkup );
        Assert.DoesNotContain( " dir=", serbian.Stages!.PreparedMarkup, StringComparison.Ordinal );
    }

    // Issue #618 ("base direction from `dir` (element, inherited, `html`/`body`)"): the notes collected behind the book leave the
    // chapter whose body states their direction, and so they take it with them, while the heading over them is the print's own.
    [ Fact( DisplayName = "A note collected behind the book keeps the direction its chapter gave it" ) ]
    public async Task CollectedNotesKeepTheirDirection()
    {
        var output = await PrintGeneratedPages( "sr-Latn", " dir='rtl'" );
        const int chapter = 2, notes = 3;
        Assert.Equal( [ GeneratedRight, GeneratedRight ], [ At( output, "1", chapter ).Right, At( output, "1", notes ).Right ], NearlyEqual );
        Assert.Equal( GeneratedLeft, At( output, "Napomene", notes ).Left, NearlyEqual );
    }

    private const int GeneratedFontPoints = 10;

    /// <summary>The left and the right edge of the text on the pages of <see cref="PrintGeneratedPages"/>, in points.</summary>
    private const double GeneratedLeft = 10 * 72 / 25.4, GeneratedRight = ( 105 - 10 ) * 72 / 25.4;

    /// <summary>
    /// A chapter with two headings, a term and a note, printed behind a title page and the contents and before the notes of the
    /// book and an index, which are its five pages.
    /// </summary>
    private static async Task<PrintOutput> PrintGeneratedPages( string language, string bodyAttributes )
    {
        const string body = "<h1>Uvod</h1><h2>Prvi deo</h2><p>Tekst <span id='i1' epub:type='index-term'>Kant</span><a id='r1' href='#n1' epub:type='noteref'>1</a></p><aside id='n1' epub:type='footnote'><p>Napomena</p></aside>";
        var book = await PrintBodyBook( "", "", body, language, " xmlns:epub='http://www.idpf.org/2007/ops'", bodyAttributes );
        // #675, #618. Measure the generated edges with the same glyph advances on every host.
        var face = new PrintBundledFont( PrintBundledFamily, [ .. PrintTestFont( "SourceSans3-Regular.ttf" ) ] );
        var output = await PrintOnA6( book,
            PrintProfileStating( ( "margin", "metric-10" ),
                ( "gutter", 0m ),
                ( "font", PrintBundledFamily ),
                ( "size", ( decimal ) GeneratedFontPoints ),
                ( "coverMode", "generated-title-page" ),
                ( "tocPlacement", "beginning" ),
                ( "tocMode", "generate-from-headings" ),
                ( "footnotePlacement", "end-of-book" ),
                ( "printIndex", true ),
                ( "footer", "custom" ),
                ( "debugStages", true ) ),
            face );
        Assert.True( UsesTestFont( output ), Faces( output ) );
        Assert.Equal( 5, output.Layout.PageCount );
        return output;
    }

    private static ( double Left, double Right ) At( PrintOutput output, string text, int page )
    {
        var line = RunningLine( output, text, page );
        return ( line.Left, line.Right );
    }
}
