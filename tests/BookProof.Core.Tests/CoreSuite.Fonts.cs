using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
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

    [ Fact( DisplayName = "A font class wraps each selected text run inside its marks, and replaces only the earlier font class of a span the selection covers exactly" ) ]
    public void WrapFontClass()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>Alpha <em>beta</em> gamma <span class='bp-font-old keep'>Word</span></p></body></html>";
        var start = OffsetOf( source, "pha" );
        var end = OffsetOf( source, "beta" ) + 2;
        var wrapped = SourceInlineFormatting.ApplyClass( source, start, end, "bp-font-new", ReplacesFontToken, ct: TestContext.Current.CancellationToken );
        Assert.True( wrapped.Text.Contains( "Al<span class=\"bp-font-new\">pha </span><em><span class=\"bp-font-new\">be</span>ta</em>", StringComparison.Ordinal )
            && wrapped.Text[ wrapped.Anchor .. wrapped.Active ] == "pha </span><em><span class=\"bp-font-new\">be", "The selected runs were not wrapped inside their marks: " + wrapped.Text );
        var word = OffsetOf( source, "Word" );
        var replaced = SourceInlineFormatting.ApplyClass( source, word + 4, word, "bp-font-new", ReplacesFontToken, ct: TestContext.Current.CancellationToken );
        Assert.True( replaced.Text.Contains( "<span class='keep bp-font-new'>Word</span>", StringComparison.Ordinal )
            && replaced.Text[ replaced.Active .. replaced.Anchor ] == "Word", "The covered span did not take the new font class in place of the old one: " + replaced.Text );
        return;
        bool ReplacesFontToken( string token ) => token.StartsWith( "bp-font-", StringComparison.Ordinal );
    }
}
