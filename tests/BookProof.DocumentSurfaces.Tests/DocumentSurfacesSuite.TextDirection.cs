using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

internal sealed partial class DocumentSurfacesSuite
{
    // Issue #618 (base direction from dir on the element, inherited, html/body, and the language): dir on the element or its
    // nearest ancestor decides, auto takes the first strong character, and without dir a right-to-left language decides.
    private async Task TextDirectionChecks()
    {
        await Test( "An element's base direction follows its own or inherited dir, dir auto's first strong character, and otherwise its language",
            () =>
            {
                var document = new HtmlParser().ParseDocument( "<html lang='he'><body dir='rtl'><p id='a'>א</p><div dir='ltr'><p id='b'>b</p></div>"
                    + "<p id='c' dir='auto'>123 abc שלום</p><p id='d' dir='auto'>123 שלום abc</p></body></html>" );
                var unmarked = new HtmlParser().ParseDocument( "<html><body><p id='e' lang='ar-EG'>x</p><p id='f' lang='en'>x</p><p id='g'>x</p></body></html>" );
                Check( Rtl( document, "a" ) && !Rtl( document, "b" ) && !Rtl( document, "c" ) && Rtl( document, "d" ),
                    "dir on the element or an ancestor, or dir auto's first strong character, did not decide" );
                Check( Rtl( unmarked, "e" ) && !Rtl( unmarked, "f" ) && !Rtl( unmarked, "g" ) && TextDirection.IsRightToLeftLanguage( "fa_IR" ) && !TextDirection.IsRightToLeftLanguage( "sr-Latn" ),
                    "The language did not decide without dir" );
                return Task.CompletedTask;

                bool Rtl( IDocument from, string id ) => TextDirection.IsRightToLeft( from.GetElementById( id )! );
            } );

        // Issue #618 (page-progression-direction="rtl" orders reading columns and sheets from the right): the spine's stated
        // progression is read from the package; a book without it, or a loose document, progresses from the left.
        await Test( "A book's pages progress from the right only when its spine says rtl",
            async () =>
            {
                const string package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='c' href='a.xhtml' media-type='application/xhtml+xml'/></manifest><spine{0}><itemref idref='c'/></spine></package>";
                const string document = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>a</title></head><body><p>x</p></body></html>";
                Check( TextDirection.PagesProgressRightToLeft( await With( " page-progression-direction='rtl'" ) )
                       && !TextDirection.PagesProgressRightToLeft( await With( " page-progression-direction='ltr'" ) ) && !TextDirection.PagesProgressRightToLeft( await With( "" ) )
                       && !TextDirection.PagesProgressRightToLeft( null ),
                    "The spine's page progression was not read" );
                return;

                async Task<Book> With( string spine ) => await EpubBook( "pages.epub", "package.opf",
                    [ KeyValuePair.Create( "package.opf", string.Format( CultureInfo.InvariantCulture, package, spine ) ), KeyValuePair.Create( "a.xhtml", document ) ] );
            } );
    }
}
