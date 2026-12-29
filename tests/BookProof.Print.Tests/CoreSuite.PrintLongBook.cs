using System.Text.RegularExpressions;
using PeachDrawing.PDF;
using Xunit;

namespace Vipl.BookProof.Tests;
// The print of a whole long book (#418), whose pages, links and bookmarks are read back from the PDF.
public sealed partial class CoreSuite
{
    private const int LongBookParts = 5, LongBookChapters = 6, LongBookParagraphs = 36, LongBookNoteEvery = 9;

    // Issue #418 ("large book tests"; "output same page count/positions as preview"; "searchable PDF with ... links, bookmarks"): in a print of some
    // four hundred pages every paragraph is on the paper once and in its order, every note stands on the page of its call, and the page numbers, the
    // printed contents, the bookmarks and the links between chapters all lead to the page that holds what they name. The other checks print a few
    // pages; what only fails when a book goes on for long, such as numbers that settle too early or a page lost far behind, shows here. How long the
    // print takes is not checked, since that depends on the computer.
    // The second line height is one at which a paragraph with a note ends near the foot of a page: laid out again with the numbers of the contents, the
    // book came out with other pages than those numbers were taken from. The macOS job of run 2867 found that with the fonts there.
    [ Theory( DisplayName = "A print of several hundred pages holds every paragraph once, and its contents, bookmarks, links and notes lead to the right pages" ) ]
    [ InlineData( null ) ]
    [ InlineData( 1.37 ) ]
    public async Task PrintsLongBook( double? leading )
    {
        var book = await PrintContentsBook( LongBookNavigation(), [ .. Enumerable.Range( 1, LongBookParts ).Select( LongBookPart ) ] );
        var before = ResourceBytes( book );
        ( string, object )[] lines = leading is { } stated ? [ ( "leading", stated ) ] : [];
        var ( layout, bytes ) = await PrintOnA6( book, PrintProfileStating( [ ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ), ( "footer", "none" ), ( "header", "none" ), .. lines ] ) );
        var pdf = PdfPageSource.Open( [ .. bytes ] );
        Assert.InRange( pdf.PageCount, 300, 700 );
        Assert.Equal( layout.Pages.Length, pdf.PageCount );
        Assert.Empty( layout.Findings );

        string[] pages = [ .. Enumerable.Range( 0, pdf.PageCount ).Select( page => pdf.GetText( page ).Text ) ];
        var chapters = Enumerable.Range( 1, LongBookParts ).SelectMany( part => Enumerable.Range( 1, LongBookChapters ).Select( chapter => $"{part}.{chapter}" ) ).ToArray();
        Assert.Equal( chapters.SelectMany( chapter => Enumerable.Range( 1, LongBookParagraphs ).Select( paragraph => $"{chapter}.{paragraph}" ) ), Named( pages, "Pasus {0}" ) );
        Assert.All( pages, page => Assert.Equal( Named( [ page ], @"{0}\*" ), Named( [ page ], "Napomena {0}" ) ) );
        Assert.Equal( chapters.Length * ( LongBookParagraphs / LongBookNoteEvery ), Named( pages, "Napomena {0}" ).Length );

        var starts = chapters.ToDictionary( chapter => chapter, chapter => Array.FindLastIndex( pages, page => page.Contains( $"Poglavlje {chapter}\n", StringComparison.Ordinal ) ) );
        Assert.Equal( chapters.Select( chapter => $"1 Poglavlje {chapter} {starts[ chapter ]}" ),
            pdf.GetOutline().Select( entry => $"{entry.Level} {entry.Title} {entry.PageIndex}" ) );
        Assert.Equal( Enumerable.Range( 1, pdf.PageCount ).Select( page => $"{page}" ), pdf.GetPageLabels() );
        var first = starts[ chapters[ 0 ] ];
        var contents = string.Concat( pages.Take( first ).Select( page => page + '\n' ) );
        Assert.All( chapters, chapter => Assert.Matches( $@"Poglavlje {Regex.Escape( chapter )}\.* ?{starts[ chapter ] + 1}\n", contents ) );

        // Every chapter ends with a link to the chapter that lies half a book further, and the printed contents with one to each chapter.
        Assert.Equal( chapters.Select( chapter => starts[ chapter ] ), LinkTargets( 0, first ) );
        Assert.Equal( Enumerable.Range( 0, chapters.Length ).Select( chapter => starts[ chapters[ LongBookOpposite( chapter ) ] ] ),
            LinkTargets( first, pages.Length - first ).Where( starts.ContainsValue ) );
        Assert.True( PrintLeftBook( book, before ), "The print changed the book" );
        return;

        IEnumerable<int> LinkTargets( int page, int count ) => Enumerable.Range( page, count ).SelectMany( pdf.GetLinks ).Select( link => link.Destination!.PageIndex );

        static string[] Named( IEnumerable<string> texts, string pattern ) =>
            [ .. texts.SelectMany( text => Regex.Matches( text, pattern.Replace( "{0}", @"(\d+\.\d+\.\d+)", StringComparison.Ordinal ) ) ).Select( match => match.Groups[ 1 ].Value ) ];
    }

    private static int LongBookOpposite( int chapter ) => ( chapter + LongBookParts * LongBookChapters / 2 ) % ( LongBookParts * LongBookChapters );

    private static string LongBookNavigation() => "<nav epub:type='toc'><ol>" + string.Concat( Enumerable.Range( 0, LongBookParts * LongBookChapters )
        .Select( chapter => $"<li><a href='{LongBookPlace( chapter )}'>Poglavlje {chapter / LongBookChapters + 1}.{chapter % LongBookChapters + 1}</a></li>" ) ) + "</ol></nav>";

    private static string LongBookPlace( int chapter )
    {
        string[] files = [ "prva", "druga", "treca", "cetvrta", "peta" ];
        return $"{files[ chapter / LongBookChapters ]}.xhtml#p{chapter}";
    }

    private static string LongBookPart( int part ) => string.Concat( Enumerable.Range( 1, LongBookChapters ).Select( chapter =>
    {
        var index = ( part - 1 ) * LongBookChapters + chapter - 1;
        return $"<h1 id='p{index}'>Poglavlje {part}.{chapter}</h1>"
            + string.Concat( Enumerable.Range( 1, LongBookParagraphs ).Select( paragraph => LongBookParagraph( $"{part}.{chapter}.{paragraph}", paragraph ) ) )
            + $"<p><a href='{LongBookPlace( LongBookOpposite( index ) )}'>Uporedi</a></p>";
    } ) );

    private static string LongBookParagraph( string name, int paragraph )
    {
        var words = string.Concat( Enumerable.Repeat( "reč o knjizi, ", 6 + paragraph * 7 % 11 ) );
        return paragraph % LongBookNoteEvery == 0
            ? $"<p>Pasus {name} {words}Poziv {name}<a href='#n{name}' epub:type='noteref'>*</a> {words}</p><aside id='n{name}' epub:type='footnote'><p>Napomena {name} u dnu strane.</p></aside>"
            : $"<p>Pasus {name} {words}{words}</p>";
    }
}
