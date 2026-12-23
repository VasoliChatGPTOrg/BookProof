using System.Globalization;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The pagination of a small book as a golden page model (#417): which line stands on which page, and which characters of
// which element of the source it holds.
public sealed partial class CoreSuite
{
    private const string GoldenFamily = "Golden Serif";

    private const string GoldenStyle = "body { font-family: 'Golden Serif' } h1 { font-size: 14pt; line-height: 20pt; margin: 0 0 10pt } "
        + "p, li, td { font-size: 10pt; line-height: 28pt; margin: 0; text-align: left } ul { margin: 0; padding: 0 0 0 20pt } table { border-collapse: collapse } td { padding: 0; width: 60pt } "
        + "h1.desno { break-before: right } p.nova { break-before: page }";

    // Issue #417 ("Unit/golden tests for pagination, page parity, ... source offsets"; "recto chapter starts, blank pages";
    // "Expose immutable page layout with source anchors"): the page model of a fixed book in a fixed font is written out in
    // full. A line states its page, its element and the offset of its first character in the text of that element, so a
    // moved break, a lost line, a wrong anchor or a wrong offset each change the golden text. The two chapters use the
    // same ID, and the second one starts on a right-hand page, which leaves the page before it blank.
    [ Fact( DisplayName = "The page model of a fixed book names for every line its page, its source element and the offset of its first character in it" ) ]
    public async Task GoldenPagination()
    {
        var book = await GoldenBook();
        var before = ResourceBytes( book );
        var layout = ( await PrintGolden( book ) ).Layout;
        const string golden = """
            1 prva/html/body[1]/h1[1]@0 Prvo poglavlje
            1 prva/html/body[1]/p[1]@0 Neprestanim razgovorima o međunarodnim
            1 prva/html/body[1]/p[1]@39 odnosima, ekonomskoj neravnopravnosti i
            1 prva/html/body[1]/p[1]@79 najrazličitijim nepredvidljivostima
            1 prva/html/body[1]/p[1]@115 svakodnevice. Neprestanim razgovorima o
            1 prva/html/body[1]/p[1]@155 međunarodnim odnosima, ekonomskoj
            1 prva/html/body[1]/p[1]@189 neravnopravnosti i najrazličitijim
            1 prva/html/body[1]/p[1]@224 nepredvidljivostima svakodnevice.
            1 prva/html/body[1]/ul[1]/li[1]@0 prva stavka
            1 prva/html/body[1]/ul[1]/li[2]@0 druga stavka
            1 prva/html/body[1]/p[2]@0 Pasus 1.
            2 prva/html/body[1]/p[3]@0 Pasus 2.
            2 prva/html/body[1]/p[4]@0 Pasus 3.
            2 prva/html/body[1]/p[5]@0 Pasus 4.
            2 prva/html/body[1]/p[6]@0 Pasus 5.
            2 prva/html/body[1]/p[7]@0 Pasus 6.
            2 prva/html/body[1]/p[8]@0 Pasus 7.
            2 prva/html/body[1]/p[9]@0 Pasus 8.
            2 prva/html/body[1]/p[10]@0 Pasus 9.
            2 prva/html/body[1]/p[11]@0 Pasus 10.
            2 prva/html/body[1]/p[12]@0 Pasus 11.
            2 prva/html/body[1]/p[13]@0 Pasus 12.
            3 prva/html/body[1]/p[14]@0 Pasus 13.
            3 prva/html/body[1]/p[15]@0 Pasus 14.
            4 blank
            5 druga/html/body[1]/h1[1]@0 Друго поглавље
            5 druga/html/body[1]/p[1]@0 Непрестаним разговорима о
            5 druga/html/body[1]/p[1]@26 међународним односима, економској
            5 druga/html/body[1]/p[1]@60 неравноправности и најразличитијим
            5 druga/html/body[1]/p[1]@95 непредвидљивостима свакодневице.
            5 druga/html/body[1]/table[1]/tbody[1]/tr[1]/td[1]@0 levo
            5 druga/html/body[1]/table[1]/tbody[1]/tr[1]/td[2]@0 desno
            """;
        Assert.Equal( golden, GoldenModel( book, layout ), ignoreLineEndingDifferences: true );
        Assert.True( layout.Findings.IsEmpty && SameResources( book, before ), "The golden book has a finding or was changed" );
    }

    // Issue #417 ("page parity", "facing pages/mirrored margins", "blank pages"): the side of a page follows its physical
    // position, so the blank page before a right-hand chapter counts. The text of a right-hand page begins at the inner
    // margin on its left, that of a left-hand page at the outer one, before and behind the blank page alike.
    [ Fact( DisplayName = "A blank page counts for the side of the pages behind it, so a chapter that starts on the right has the margins of a right-hand page" ) ]
    public async Task ParityBehindBlank()
    {
        var book = await PrintContentsBook( null,
            "<p>Prva.</p><p class='nova'>Druga.</p><p class='nova'>Treća.</p>",
            "<h1 class='desno'>Drugo poglavlje</h1><p class='nova'>Kraj.</p>" );
        var layout = ( await PrintGolden( book, ( "margin", "custom:15000,10000,15000,20000,mirrored" ), ( "gutter", 0m ) ) ).Layout;
        var lefts = layout.Pages
            .Where( page => !page.TextRuns.IsEmpty )
            .Select( page => ( Right: page.Index % 2 == 0, Left: page.TextRuns.Min( run => run.Bounds.Left ) ) )
            .ToArray();
        string[] pages = [ .. layout.Pages.Select( page => string.Concat( page.TextRuns.Select( run => run.Text ) ) ) ];
        Assert.Equal( [ "Prva.", "Druga.", "Treća.", "", "Drugo poglavlje", "Kraj." ], pages );
        Assert.True( lefts.All( page => Math.Abs( page.Left - ( page.Right ? 20 : 10 ) * 72 / 25.4 ) < PrintMeasureTolerance ),
            "The margins do not follow the side of the page: " + string.Join( ", ", lefts ) );
    }

    private static Task<PrintOutput> PrintGolden( Book book, params ( string Key, object Value )[] settings ) =>
        PrintOnA6( book, PrintProfileStating( [ ( "extraCss", GoldenStyle ), .. settings ] ), new PrintBundledFont( GoldenFamily, [ .. PrintTestFont( "LiberationSerif-Regular.woff" ) ] ) );

    private static Task<Book> GoldenBook() => PrintContentsBook( null,
        $"<h1 id='isti'>Prvo poglavlje</h1><p>{PrintLatinParagraph} {PrintLatinParagraph}</p><ul><li>prva stavka</li><li>druga stavka</li></ul>"
            + string.Concat( Enumerable.Range( 1, 14 ).Select( number => $"<p>Pasus {number}.</p>" ) ),
        $"<h1 id='isti' class='desno'>Друго поглавље</h1><p>{PrintCyrillicParagraph}</p><table><tbody><tr><td>levo</td><td>desno</td></tr></tbody></table>" );

    /// <summary>The page model with one line for each run: page, element and offset in the text of the element. A page without text is a line of its own.</summary>
    private static string GoldenModel( Book book, PrintLayout layout )
    {
        Dictionary<StructureAnchor, int> read = [];
        var lines = new List<string>();
        foreach ( var page in layout.Pages )
        {
            if ( page.TextRuns.IsEmpty )
            {
                lines.Add( string.Create( CultureInfo.InvariantCulture, $"{page.Index + 1} blank" ) );
            }

            foreach ( var run in page.TextRuns )
            {
                var source = run.Source ?? throw new InvalidOperationException( "A line has no source: " + run.Text );
                var text = SourceText( book, source );
                var offset = text.IndexOf( run.Text.Trim(), read.GetValueOrDefault( source ), StringComparison.Ordinal );
                Assert.True( offset >= 0, $"The line “{run.Text}” does not continue the text of {source}" );
                read[ source ] = offset + run.Text.Trim().Length;
                lines.Add( string.Create( CultureInfo.InvariantCulture,
                    $"{page.Index + 1} {Path.GetFileNameWithoutExtension( source.Path )}{source.ElementPath}@{offset} {run.Text.Trim()}" ) );
            }
        }

        return string.Join( "\n", lines );
    }

    /// <summary>The text of the element an anchor names, found in the XML of the book by the path of the anchor alone.</summary>
    private static string SourceText( Book book, StructureAnchor anchor )
    {
        var element = Book.ReadXml( book.Resources[ anchor.Path ] ).Root!;
        foreach ( var step in anchor.ElementPath.Split( '/' ).Skip( 2 ) )
        {
            var name = step[ .. step.IndexOf( '[' ) ];
            var position = int.Parse( step.AsSpan( name.Length + 1, step.Length - name.Length - 2 ), CultureInfo.InvariantCulture );
            element = element.Elements().Where( child => child.Name.LocalName == name ).ElementAtOrDefault( position - 1 ) ?? throw new InvalidOperationException( anchor.ToString() );
        }

        return element.Value;
    }
}
