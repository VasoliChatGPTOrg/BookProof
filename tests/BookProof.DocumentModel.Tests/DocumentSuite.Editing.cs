using Xunit;

namespace Vipl.BookProof.DocumentModel.Tests;

public sealed partial class DocumentSuite
{
    // #686 and #675. Both hosts append the uncertainty marker without changing the stored label or source offset.
    [ Fact ]
    public void UncertaintyOnlyChangesDisplayText()
    {
        SourceMark mark = new( 17, "7", true );
        Assert.Equal( "7?", mark.Text );
        Assert.Equal( mark.Label + SourceMark.UncertainSuffix, mark.Text );
        var confirmed = mark with
        {
            Uncertain = false
        };
        Assert.Equal( "7", confirmed.Text );
        Assert.Equal( 17, confirmed.Offset );
    }

    // #643. Inline markup and page identities are a document-only guarantee.
    [ Fact( DisplayName = "Design edits preserve inline tags, links and page marker identities" ) ]
    public void PreserveDesignMarkup()
    {
        using var design = new DesignDocument( "<html xmlns='http://www.w3.org/1999/xhtml'><body><p id='p1'>Ovo je <em>loš</em> tekst <a id='r1' href='#n1'>1</a><span id='pg7' role='doc-pagebreak'></span>.</p></body></html>" );
        design.ReplaceBlockText( design.Blocks[ 0 ], "Ovo je dobar tekst 1." );
        var xml = XDocument.Parse( design.Source );
        Assert.Contains( "<em>dobar</em>", design.Source );
        Assert.Contains( xml.Descendants(), e => ( string? ) e.Attribute( "id" ) == "pg7" );
        Assert.Contains( xml.Descendants(), e => ( string? ) e.Attribute( "href" ) == "#n1" );
        Assert.Equal( "Ovo je dobar tekst 1.", design.Blocks[ 0 ].TextContent );
    }

    [ Fact( DisplayName = "Text edits at an inline boundary keep the surrounding XHTML source" ) ]
    public void EditsTextAtInlineBoundary()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>start <em id='inline'>old</em> end</p></body></html>";
        ( string Text, string Emphasis )[] cases = [
            ( "start old end", "old" ),
            ( "start old! end", "old!" ),
            ( "start  end", "" ),
            ( "start revised end", "revised" )
        ];
        foreach ( var ( text, emphasis ) in cases )
        {
            using var design = new DesignDocument( source );
            var paragraph = design.Blocks[ 0 ];
            design.ReplaceBlockText( paragraph, text );
            Assert.Equal( text, paragraph.TextContent );
            Assert.Equal( source.Replace( ">old</em>", $">{emphasis}</em>", StringComparison.Ordinal ), design.Source );
        }
    }
}
