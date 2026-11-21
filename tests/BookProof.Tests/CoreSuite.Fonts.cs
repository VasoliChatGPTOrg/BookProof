internal sealed partial class CoreSuite
{
    private async Task FontFamilyChecks()
    {
        await Test( "Font-family lists keep quoted and unquoted names in order, and a book's @font-face families resolve local url() sources to its resources",
            async () =>
        {
            Check( FontFamilies.Parse( "\"Book Serif\", Georgia ,  Times   New Roman,'Noto, Sans',serif" ).SequenceEqual( new[]
            {
                "Book Serif", "Georgia", "Times New Roman", "Noto, Sans", "serif"
            } ),
                "The font-family list was not parsed in order" );
            Check( FontFamilies.Parse( "  " ).IsEmpty && FontFamilies.Parse( null ).IsEmpty, "An empty font-family value produced families" );
            Check( CssFontFamilies.IsGeneric( "Sans-Serif" ) && !CssFontFamilies.IsGeneric( "Georgia" ), "Generic families were not recognized" );

            var book = await ContentsBook( ContentsNavigation );
            book.Resources[ "fonts/proof.woff2" ] = [ .. "wOF2"u8.ToArray() ];
            book.Resources[ "styles/book.css" ] = [ .. System.Text.Encoding.UTF8.GetBytes( "@font-face { font-family: 'Proof Face'; src: url(\"../fonts/proof.woff2\") format('woff2') } @media screen { @font-face { font-family: Remote Face; src: url(https://example.com/r.woff) } }" ) ];
            await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title><style>@font-face { font-family: \"Inline Face\"; src: url(missing.ttf) } @font-face { font-family: 'proof face'; src: url(other.ttf) }</style></head><body><p>A</p></body></html>" );
            var fonts = FontFamilies.Declared( book );
            Check( fonts.SequenceEqual( new BookFont[]
            {
                new( "Inline Face", null ), new( "Proof Face", "fonts/proof.woff2" ), new( "Remote Face", null )
            } ),
                "The declared book fonts were wrong: " + string.Join( "; ", fonts ) );
        } );
    }
}
