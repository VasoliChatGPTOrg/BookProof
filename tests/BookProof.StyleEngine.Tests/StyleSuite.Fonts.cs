using Xunit;

namespace Vipl.BookProof.StyleEngine.Tests;

public sealed partial class StyleSuite
{
    [ Fact( DisplayName = "Applying a font family to selected text adds its class rule to the BookProof stylesheet, links it, keeps it out of the paragraph styles and undoes as one step" ) ]
    public async Task ApplyFont()
    {
        var book = await ContentsBook( ContentsNavigation );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var chapter = book.GetDocumentSource( "a.xhtml" );
        var detail = chapter.IndexOf( "Detail", StringComparison.Ordinal );
        var value = CharacterStyles.FamilyValue( "Proof Face" );
        var style = CharacterStyles.For( CssProperties.FontFamily, value );
        var result = await session.ApplyCharacterStyleAsync( new( "a.xhtml", chapter, detail, detail + 6 ), CssProperties.FontFamily, value, ct: TestContext.Current.CancellationToken );
        var after = session.Project.After!;
        var written = after.GetDocumentSource( "a.xhtml" );
        var stylesheet = DirectSheet( after );
        var css = Book.Decode( after.Resources[ stylesheet ] );
        var span = XDocument.Parse( written ).Descendants().Single( element => element.Name.LocalName == "span" && element.Value == "Detail" );
        var classes = span.Attribute( "class" )!.Value.Split( ' ' );
        Assert.True( written == result.Text
            && classes.All( token => token.StartsWith( "bp-d-", StringComparison.Ordinal ) )
            && written[ result.Anchor .. result.Active ] == "Detail", "The selected text did not take the font class: " + written );
        Assert.True( value == "\"Proof Face\""
            && style.ClassName.StartsWith( "bp-font-proof-face-", StringComparison.Ordinal )
            && style.Css.Contains( "font-family: \"Proof Face\";", StringComparison.Ordinal )
            && written.Contains( "href=\"" + SourceNavigation.Relative( "a.xhtml", stylesheet ) + "\"", StringComparison.Ordinal )
            && css.Contains( "font-family: \"Proof Face\";", StringComparison.Ordinal ),
            "The font rule was not saved and linked: " + css );
        Assert.True( BookStyles.Catalog( after ).All( named => !classes.Contains( named.ClassName ) ), "A direct class appeared among the paragraph styles" );
        Assert.True( CharacterStyles.For( CssProperties.FontSize, "14px" ).ClassName == "bp-size-14px", "A size class did not spell its value" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.After!.GetDocumentSource( "a.xhtml" ) == chapter, "Undo did not restore the document" );
    }
}
