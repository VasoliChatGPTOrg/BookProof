using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

public sealed partial class BookSuite
{
    // #618, #675. Arabic digits, vowels and separators do not choose the base direction of dir=auto.
    [ Theory ]
    [ InlineData( "١٢٣، ٤", false ) ]
    [ InlineData( "۱۲۳ abc", false ) ]
    [ InlineData( "\u07C0abc", true ) ]
    [ InlineData( "١٢٣ abc שלום", false ) ]
    [ InlineData( "\u064Eabc", false ) ]
    [ InlineData( "١٢٣ שלום abc", true ) ]
    [ InlineData( "\u200Eשלום", false ) ]
    [ InlineData( "\u200Fabc", true ) ]
    [ InlineData( "\u061Cabc", true ) ]
    public void FirstStrongDirection( string text, bool rightToLeft ) =>
        Assert.Equal( rightToLeft, TextDirection.FirstStrongIsRightToLeft( text ) );

    // Issue #618 (base direction from dir on the element, inherited, html/body, and the language): dir on the element or its
    // nearest ancestor decides, auto takes the first strong character, and without dir a right-to-left language decides. Moved
    // here with the type from DocumentSurfacesSuite, since the print reads the directions of a book too.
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

    // Issue #618 (page-progression-direction="rtl" orders reading columns and sheets from the right): the spine's stated
    // progression is read from the package; a book without it, or a loose document, progresses from the left. The revision a print
    // is made from carries the same fact, also once the print has prepared or cut it.
    [ Fact( DisplayName = "A book's pages progress from the right only when its spine says rtl, and its snapshots keep that" ) ]
    public async Task ReadsSpineDirection()
    {
        var token = TestContext.Current.CancellationToken;
        var rightToLeft = await With( "rtl" );
        var leftToRight = await With( "ltr" );
        var unstated = await With( null );
        Assert.True( TextDirection.PagesProgressRightToLeft( rightToLeft )
            && !TextDirection.PagesProgressRightToLeft( leftToRight )
            && !TextDirection.PagesProgressRightToLeft( unstated )
            && !TextDirection.PagesProgressRightToLeft( null ),
            "The spine's page progression was not read" );
        var captured = BookSnapshot.Capture( rightToLeft, token );
        Assert.True( captured.PagesProgressRightToLeft
            && captured.ReadingRange( 0, 1 ).PagesProgressRightToLeft
            && captured.WithDocuments( new Dictionary<string, string>
            {
                [ "book.xhtml" ] = XhtmlSource( "<p>x</p>" )
            } ).PagesProgressRightToLeft,
            "The snapshot of the revision lost its page progression" );
        Assert.False( BookSnapshot.Capture( leftToRight, token ).PagesProgressRightToLeft || BookSnapshot.Capture( unstated, token ).PagesProgressRightToLeft,
            "A snapshot reported a page progression the spine does not state" );
        return;

        // The sample book whose spine states the progression, or states none.
        async Task<Book> With( string? progression )
        {
            var book = await LoadSourceSample( "revision.epub", token );
            var package = Book.ReadXml( book.Resources[ book.PackagePath! ] );
            package.Root!.Element( package.Root.Name.Namespace + "spine" )!.SetAttributeValue( "page-progression-direction", progression );
            book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString() ) ];
            return book;
        }
    }
}
