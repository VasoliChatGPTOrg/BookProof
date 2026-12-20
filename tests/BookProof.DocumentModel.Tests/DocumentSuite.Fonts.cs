using Xunit;

namespace Vipl.BookProof.DocumentModel.Tests;

public sealed partial class DocumentSuite
{
    // #650 and #654. Preserve the CSS parsing shared by print and the document renderer.
    [ Fact( DisplayName = "Font-family lists keep quoted and unquoted names in order" ) ]
    public void FontFamilyList()
    {
        Assert.True( FontFamilies.Parse( "\"Book Serif\", Georgia ,  Times   New Roman,'Noto, Sans',serif" ).SequenceEqual( new[]
        {
            "Book Serif", "Georgia", "Times New Roman", "Noto, Sans", "serif"
        } ), "The font-family list was not parsed in order" );
        Assert.True( FontFamilies.Parse( "  " ).IsEmpty && FontFamilies.Parse( null ).IsEmpty, "An empty font-family value produced families" );
        Assert.True( CssFontFamilies.IsGeneric( "Sans-Serif" ) && !CssFontFamilies.IsGeneric( "Georgia" ), "Generic families were not recognized" );
    }
}
