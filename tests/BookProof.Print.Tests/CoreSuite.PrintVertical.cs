using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// The print of a book whose lines run down the page, as Japanese novels are set.
public sealed partial class CoreSuite
{
    private const string VerticalText = " html { -epub-writing-mode: vertical-rl } p { text-indent: 0 }";
    private const int VerticalParagraphs = 60;

    // Issue #449 ("exact source text ... coverage, no truncation") and #588 ("columns/columnGap engine mapping"; "no truncation/loop
    // and preview/PDF identity") for a book in vertical writing (EPUB 3.3, appendix E: -epub-writing-mode): the text used to end with the
    // first page. It goes on over all pages, each filled from the right, in the columns the profile states one above the other, and
    // the PDF holds the letters of each laid-out page.
    [ Theory( DisplayName = "A book in vertical writing is printed to its last word, from the right of each page to the left, also in columns" ) ]
    [ InlineData( 1 ) ]
    [ InlineData( 2 ) ]
    public async Task VerticalBook( int columns )
    {
        var body = "<h1>Naslov</h1>" + string.Concat( Enumerable.Range( 1, VerticalParagraphs ).Select( number => $"<p>Pasus{number} ima nekoliko običnih reči do kraja{number}.</p>" ) );
        var book = await MeasuredBook( VerticalText, body );
        var before = ResourceBytes( book );
        var horizontal = ( await PrintColumnBook( await MeasuredBook( "", body ) ) ).Layout;
        var vertical = await PrintColumnBook( book, ( "columns", columns ), ( "columnGap", 4 ) );

        Assert.Equal( PrintLetters( horizontal ), PrintLetters( vertical.Layout ) );
        Assert.True( vertical.Layout.PageCount > 2, $"The book does not go on over the pages: {vertical.Layout.PageCount}" );
        Assert.Empty( vertical.Layout.Findings );
        Assert.Equal( vertical.Layout.Pages.Select( page => PrintLettersOf( string.Concat( page.TextRuns.Select( run => run.Text ) ) ) ),
            PdfPageTexts( vertical ).Select( PrintLettersOf ) );
        Assert.All( vertical.Layout.Pages,
            page =>
        {
            Assert.All( page.TextRuns,
                run => Assert.True( run.Bounds.Left >= 0 && run.Bounds.Left + run.Bounds.Width <= page.WidthPoints && run.Bounds.Top >= 0
                && run.Bounds.Top + run.Bounds.Height <= page.HeightPoints,
                    $"\"{run.Text}\" is not on page {page.Index + 1}: {run.Bounds}" ) );
            // What is left for the last page may not need, or may share out over, all its columns.
            Assert.InRange( LineTops( page ).Length, page.Index == vertical.Layout.PageCount - 1 ? 1 : columns, columns );
        } );

        var first = vertical.Layout.Pages[ 0 ].TextRuns
            .Where( run => run.Text.StartsWith( "Pasus", StringComparison.Ordinal ) )
            .Select( run => run.Bounds.Left )
            .ToArray();
        Assert.True( first[ 0 ] > first[ 1 ] && first[ 1 ] > first[ 2 ], "The lines do not follow one another to the left: " + string.Join( ", ", first.Take( 3 ) ) );
        Assert.True( PrintLeftBook( book, before ), "Printing changed the book" );
        return;

        static double[] LineTops( PrintPage page ) => [ .. page.TextRuns
            .Where( run => run.Text.StartsWith( "Pasus", StringComparison.Ordinal ) )
            .Select( run => Math.Round( run.Bounds.Top ) )
            .Distinct() ];
    }

    // Issue #458 ("Printable TOC ... with actual final page labels") and #459 ("header/footer presets/templates") for a book in
    // vertical writing: a page is not blank because its lines run down it, and an entry of the contents leads to the page its heading is on.
    [ Fact( DisplayName = "The pages of a book in vertical writing carry the header, and its contents name the page of each heading" ) ]
    public async Task VerticalMatter()
    {
        const int chapters = 4;
        var body = string.Concat( Enumerable.Range( 1, chapters ).Select( chapter => $"<h1>Glava{chapter}</h1>"
            + string.Concat( Enumerable.Range( 1, VerticalParagraphs / 2 ).Select( number => $"<p>Pasus{number} ima nekoliko običnih reči do kraja.</p>" ) ) ) );
        var output = await PrintColumnBook( await MeasuredBook( VerticalText, body ), ( "tocMode", "generate-from-headings" ), ( "tocPlacement", "beginning" ), ( "header", "custom" ),
            ( "headerText", "Zaglavlje" ), ( "footer", "none" ) );
        string[] pages = [ .. PdfPageTexts( output ) ];

        Assert.All( pages.Skip( 1 ), text => Assert.Contains( "Zaglavlje", text, StringComparison.Ordinal ) );
        Assert.Equal( chapters, output.Layout.Contents.Length );
        Assert.All( output.Layout.Contents,
            line =>
        {
            Assert.NotNull( line.PageIndex );
            Assert.Contains( output.Layout.Pages[ line.PageIndex.Value ].TextRuns, run => run.Text == line.Label );
            Assert.Contains( line.Label + ( line.PageIndex + 1 ), string.Concat( pages[ 0 ].Where( character => !char.IsWhiteSpace( character ) ) ), StringComparison.Ordinal );
        } );
        Assert.True( output.Layout.Contents[ ^ 1 ].PageIndex > output.Layout.Contents[ 0 ].PageIndex, "Every chapter is on one page" );
    }

    // Issue #594 (notes at the foot of the page of their call): in vertical writing the notes stand at the left side of that page, behind
    // its text, and none is lost or left on another page.
    [ Fact( DisplayName = "The notes of a book in vertical writing stand left of the text, on the page of their call" ) ]
    public async Task VerticalNotes()
    {
        var body = string.Concat( Enumerable.Range( 1, VerticalParagraphs ).Select( number => number % 7 != 0
            ? $"<p>Pasus{number} ima nekoliko običnih reči.</p>"
            : $"<p>Pasus{number} ima Poziv{number}<a href='#n{number}' epub:type='noteref'>*</a></p><aside id='n{number}' epub:type='footnote'><p>Napomena{number} u dnu.</p></aside>" ) );
        const string chapter = " xmlns:epub='http://www.idpf.org/2007/ops'";
        var layout = ( await PrintColumnBook( await MeasuredBook( VerticalText, body, rootAttributes: chapter ), ( "footnotePlacement", "bottom-of-page" ) ) ).Layout;

        Assert.All( Enumerable.Range( 1, VerticalParagraphs / 7 ).Select( index => index * 7 ),
            number =>
        {
            var page = Assert.Single( layout.Pages, candidate => candidate.TextRuns.Any( run => run.Text.Contains( $"Poziv{number}", StringComparison.Ordinal ) ) );
            var note = Assert.Single( layout.Pages.SelectMany( candidate => candidate.TextRuns.Select( run => ( page: candidate, run ) ) ),
                entry => entry.run.Text.Contains( $"Napomena{number}", StringComparison.Ordinal ) );
            Assert.Same( page, note.page );
            var text = page.TextRuns.Where( run => run.Text.StartsWith( "Pasus", StringComparison.Ordinal ) ).Min( run => run.Bounds.Left );
            Assert.True( note.run.Bounds.Left + note.run.Bounds.Width <= text + 1, $"The note of {number} is not left of the text: {note.run.Bounds}, {text}" );
        } );
    }
}
