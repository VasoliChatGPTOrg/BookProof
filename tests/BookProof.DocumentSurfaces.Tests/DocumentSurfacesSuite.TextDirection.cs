using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Avalonia;
using Xunit;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

public sealed partial class DocumentSurfacesSuite
{
    // Issue #618 (base direction from dir on the element, inherited, html/body, and the language): dir on the element or its
    // nearest ancestor decides, auto takes the first strong character, and without dir a right-to-left language decides.
    [ Fact( DisplayName = "An element's base direction follows its own or inherited dir, dir auto's first strong character, and otherwise its language" ) ]
    public void ResolvesInheritedDirection()
    {
        var document = new HtmlParser().ParseDocument( "<html lang='he'><body dir='rtl'><p id='a'>א</p><div dir='ltr'><p id='b'>b</p></div>" + "<p id='c' dir='auto'>123 abc שלום</p><p id='d' dir='auto'>123 שלום abc</p></body></html>" );
        var unmarked = new HtmlParser().ParseDocument( "<html><body><p id='e' lang='ar-EG'>x</p><p id='f' lang='en'>x</p><p id='g'>x</p></body></html>" );
        Assert.True( Rtl( document, "a" )
            && !Rtl( document, "b" )
            && !Rtl( document, "c" )
            && Rtl( document, "d" ), "dir on the element or an ancestor, or dir auto's first strong character, did not decide" );
        Assert.True( Rtl( unmarked, "e" )
            && !Rtl( unmarked, "f" )
            && !Rtl( unmarked, "g" )
            && TextDirection.IsRightToLeftLanguage( "fa_IR" )
            && !TextDirection.IsRightToLeftLanguage( "sr-Latn" ), "The language did not decide without dir" );
        return;
        bool Rtl( IDocument from, string id ) => TextDirection.IsRightToLeft( from.GetElementById( id )! );
    }

    // Issue #618 (page-progression-direction="rtl" orders reading columns from the right; reading order unchanged): the first
    // column of a band is the rightmost one, the next block that overflows it goes to the column on its left, and a book whose
    // pages progress from the left keeps the first column on the left. Moved here from GuiSuite.RightToLeft (#667).
    [ Fact( DisplayName = "Reading columns of a book whose pages progress from the right start at the right and continue leftwards" ) ]
    public void OrdersColumnsByProgression()
    {
        var right = ReadingColumns.Start( 2, 0, 220, 20, 0, 100, 0, true );
        var left = ReadingColumns.Start( 2, 0, 220, 20, 0, 100, 0, false );
        Rect[] rtl = [ right.Place( 60 ), right.Place( 60 ) ];
        Rect[] ltr = [ left.Place( 60 ), left.Place( 60 ) ];
        Assert.True( rtl[ 0 ].X == 120 && rtl[ 1 ] is { X: 0, Y: 0 } && ltr[ 0 ].X == 0 && ltr[ 1 ] is { X: 120, Y: 0 },
            "The columns were not ordered by page progression: " + string.Join( ", ", rtl.Concat( ltr ) ) );
    }

    // Issue #618 (page-progression-direction="rtl" orders reading columns and sheets from the right): the spine's stated
    // progression is read from the package; a book without it, or a loose document, progresses from the left.
    [ Fact( DisplayName = "A book's pages progress from the right only when its spine says rtl" ) ]
    public async Task ReadsSpineDirection()
    {
        const string package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='c' href='a.xhtml' media-type='application/xhtml+xml'/></manifest><spine{0}><itemref idref='c'/></spine></package>";
        const string document = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>a</title></head><body><p>x</p></body></html>";
        Assert.True( TextDirection.PagesProgressRightToLeft( await With( " page-progression-direction='rtl'" ) )
            && !TextDirection.PagesProgressRightToLeft( await With( " page-progression-direction='ltr'" ) )
            && !TextDirection.PagesProgressRightToLeft( await With( "" ) )
            && !TextDirection.PagesProgressRightToLeft( null ),
            "The spine's page progression was not read" );
        return;
        async Task<Book> With( string spine ) => await EpubBook( "pages.epub", "package.opf", [ KeyValuePair.Create( "package.opf", string.Format( CultureInfo.InvariantCulture, package, spine ) ), KeyValuePair.Create( "a.xhtml", document ) ] );
    }
}
