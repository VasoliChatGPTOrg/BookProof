using Xunit;

namespace Vipl.BookProof.SourceModel.Tests;

public sealed partial class SourceSuite
{
    [ Fact( DisplayName = "A font class wraps each selected text run inside its marks, and replaces only the earlier font class of a span the selection covers exactly" ) ]
    public void WrapFontClass()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>Alpha <em>beta</em> gamma <span class='bp-font-old keep'>Word</span></p></body></html>";
        var start = OffsetOf( source, "pha" );
        var end = OffsetOf( source, "beta" ) + 2;
        var wrapped = ApplyFontClass( start, end );
        Assert.True( wrapped.Text.Contains( "Al<span class=\"bp-font-new\">pha </span><em><span class=\"bp-font-new\">be</span>ta</em>", StringComparison.Ordinal )
            && wrapped.Text[ wrapped.Anchor .. wrapped.Active ] == "pha </span><em><span class=\"bp-font-new\">be", "The selected runs were not wrapped inside their marks: " + wrapped.Text );
        var word = OffsetOf( source, "Word" );
        var replaced = ApplyFontClass( word + 4, word );
        Assert.True( replaced.Text.Contains( "<span class='keep bp-font-new'>Word</span>", StringComparison.Ordinal )
            && replaced.Text[ replaced.Active .. replaced.Anchor ] == "Word", "The covered span did not take the new font class in place of the old one: " + replaced.Text );
        return;
        // #611: direct formatting gives a selection its classes this way, so the check does too.
        static SourceStructureResult ApplyFontClass( int anchor, int active ) => SourceInlineFormatting.ApplyClasses( source,
            anchor,
            active,
            [ "bp-font-new" ],
            classes => [ .. classes.Where( token => !token.StartsWith( "bp-font-", StringComparison.Ordinal ) ), "bp-font-new" ],
            TestContext.Current.CancellationToken );
    }
}
