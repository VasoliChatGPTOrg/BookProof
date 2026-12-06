namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task FontFamilyChecks()
    {
        await Test( "Font-family lists keep quoted and unquoted names in order, and a book's @font-face families collect every local url() source its rules name",
            async () =>
            {
                Check( FontFamilies.Parse( "\"Book Serif\", Georgia ,  Times   New Roman,'Noto, Sans',serif" ).SequenceEqual( new[]
                    {
                        "Book Serif", "Georgia", "Times New Roman", "Noto, Sans", "serif"
                    } ),
                    "The font-family list was not parsed in order" );
                Check( FontFamilies.Parse( "  " ).IsEmpty && FontFamilies.Parse( null ).IsEmpty, "An empty font-family value produced families" );
                Check( CssFontFamilies.IsGeneric( "Sans-Serif" ) && !CssFontFamilies.IsGeneric( "Georgia" ), "Generic families were not recognized" );

                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                book.Resources[ "fonts/proof.woff2" ] = [ .. "wOF2"u8.ToArray() ];
                book.Resources[ "fonts/proof.ttf" ] = [ 0, 1, 0, 0 ];
                book.Resources[ "styles/book.css" ] = [ .. System.Text.Encoding.UTF8.GetBytes( "@font-face { font-family: 'Proof Face'; src: url(\"../fonts/proof.woff2\") format('woff2') } @media screen { @font-face { font-family: Remote Face; src: url(https://example.com/r.woff) } }" ) ];
                await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><style>@font-face { font-family: \"Inline Face\"; src: url(missing.ttf) } @font-face { font-family: 'proof face'; font-weight: bold; src: url(missing.ttf), url(fonts/proof.ttf) }</style></head><body><p>A</p></body></html>" ).ConfigureAwait( false );
                var fonts = FontFamilies.Declared( book );
                var declared = fonts.Select( font => ( font.Family, string.Join( "|", font.Resources ) ) ).ToArray();
                Check( declared.SequenceEqual( new[]
                    {
                        ( "Inline Face", "" ), ( "Proof Face", "fonts/proof.woff2|fonts/proof.ttf" ), ( "Remote Face", "" )
                    } ),
                    "The declared book fonts were wrong: " + string.Join( "; ", declared ) );
            } ).ConfigureAwait( false );
    }

    private async Task CharacterStyleChecks()
    {
        await Test( "A font class wraps each selected text run inside its marks, and replaces only the earlier font class of a span the selection covers exactly",
            () =>
            {
                const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>Alpha <em>beta</em> gamma <span class='bp-font-old keep'>Word</span></p></body></html>";
                var start = source.IndexOf( "pha", StringComparison.Ordinal );
                var end = source.IndexOf( "beta", StringComparison.Ordinal ) + 2;
                var wrapped = SourceInlineFormatting.ApplyClass( source, start, end, "bp-font-new", ReplacesFontToken );
                Check( wrapped.Text.Contains( "Al<span class=\"bp-font-new\">pha </span><em><span class=\"bp-font-new\">be</span>ta</em>", StringComparison.Ordinal )
                       && wrapped.Text[ wrapped.Anchor .. wrapped.Active ] == "pha </span><em><span class=\"bp-font-new\">be",
                    "The selected runs were not wrapped inside their marks: " + wrapped.Text );
                var word = source.IndexOf( "Word", StringComparison.Ordinal );
                var replaced = SourceInlineFormatting.ApplyClass( source, word + 4, word, "bp-font-new", ReplacesFontToken );
                Check( replaced.Text.Contains( "<span class='keep bp-font-new'>Word</span>", StringComparison.Ordinal ) && replaced.Text[ replaced.Active .. replaced.Anchor ] == "Word",
                    "The covered span did not take the new font class in place of the old one: " + replaced.Text );
                return Task.CompletedTask;
                bool ReplacesFontToken( string token ) => token.StartsWith( "bp-font-", StringComparison.Ordinal );
            } ).ConfigureAwait( false );

        await Test( "Applying a font family to selected text adds its class rule to the BookProof stylesheet, links it, keeps it out of the paragraph styles and undoes as one step",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var chapter = book.GetDocumentSource( "a.xhtml" );
                var detail = chapter.IndexOf( "Detail", StringComparison.Ordinal );
                var value = CharacterStyles.FamilyValue( "Proof Face" );
                var style = CharacterStyles.For( CssProperties.FontFamily, value );
                var result = await session.ApplyCharacterStyleAsync( new( "a.xhtml", chapter, detail, detail + 6 ), CssProperties.FontFamily, value ).ConfigureAwait( false );
                var after = session.Project.After!;
                var written = after.GetDocumentSource( "a.xhtml" );
                var stylesheet = DirectSheet( after );
                var css = Book.Decode( after.Resources[ stylesheet ] );
                var span = XDocument.Parse( written ).Descendants().Single( element => element.Name.LocalName == "span" && element.Value == "Detail" );
                var classes = span.Attribute( "class" )!.Value.Split( ' ' );
                Check( written == result.Text && classes.All( token => token.StartsWith( "bp-d-", StringComparison.Ordinal ) ) && written[ result.Anchor .. result.Active ] == "Detail",
                    "The selected text did not take the font class: " + written );
                Check( value == "\"Proof Face\"" && style.ClassName.StartsWith( "bp-font-proof-face-", StringComparison.Ordinal ) && style.Css.Contains( "font-family: \"Proof Face\";", StringComparison.Ordinal )
                       && written.Contains( "href=\"" + SourceNavigation.Relative( "a.xhtml", stylesheet ) + "\"", StringComparison.Ordinal ) && css.Contains( "font-family: \"Proof Face\";", StringComparison.Ordinal ),
                    "The font rule was not saved and linked: " + css );
                Check( BookStyles.Catalog( after ).All( named => !classes.Contains( named.ClassName ) ), "A direct class appeared among the paragraph styles" );
                Check( CharacterStyles.For( CssProperties.FontSize, "14px" ).ClassName == "bp-size-14px", "A size class did not spell its value" );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter, "Undo did not restore the document" );
            } ).ConfigureAwait( false );
    }
}
