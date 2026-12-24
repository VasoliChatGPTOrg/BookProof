using System.Xml.Linq;
using Xunit;

namespace Vipl.BookProof.Markup.Tests;

public sealed class MarkupSuite
{
    // #608 and #675. A marker exported to XHTML must survive XML serialization and either semantic vocabulary alone.
    [ Fact ]
    public void PageMarkerRoundTrip()
    {
        var span = new XElement( XName.Get( HtmlTags.Span, XmlNamespaces.Xhtml ),
            PageSemantics.Attributes(), new XAttribute( MarkupAttributes.AriaLabel, "93" ) );
        var marker = XElement.Parse( span.ToString() );
        Assert.Equal( "93", ( string? ) marker.Attribute( "aria-label" ) );
        var type = ( string? ) marker.Attribute( XName.Get( "type", "http://www.idpf.org/2007/ops" ) );
        var role = ( string? ) marker.Attribute( "role" );
        Assert.Equal( "pagebreak", type );
        Assert.Equal( "doc-pagebreak", role );
        Assert.True( PageSemantics.IsMarker( PageSemantics.Type, null ) );
        Assert.True( PageSemantics.IsMarker( null, PageSemantics.Role ) );
        Assert.False( PageSemantics.IsMarker( role, type ) );
    }

    // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): shared
    // markup policies keep distinct structural, Design projection and completion boundaries.
    [ Fact( DisplayName = "Shared markup policies retain distinct structural Design projection and completion boundaries" ) ]
    public void SharedMarkupPolicy()
    {
        Assert.True( HtmlGrammar.Paragraphs.SequenceEqual( new[]
        {
            "p", "h1", "h2", "h3", "h4", "h5", "h6"
        } ) );
        Assert.True( HtmlGrammar.Phrasing.Contains( HtmlTags.Anchor ) && !HtmlGrammar.EditableInline.Contains( HtmlTags.Anchor ) );
        Assert.True( HtmlGrammar.PhrasingParents.Contains( HtmlTags.Main ) && !HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Main ) );
        Assert.True( HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Div ) && !HtmlGrammar.DesignBlocks.Contains( HtmlTags.Div ) );
        Assert.True( HtmlGrammar.DesignBlocks.Contains( HtmlTags.TableCell ) && !HtmlGrammar.StyleBlocks.Contains( HtmlTags.TableCell ) );
        Assert.True( HtmlGrammar.ProjectionExcludedContainers.Contains( HtmlTags.Noscript )
            && !HtmlGrammar.DesignExcludedContainers.Contains( HtmlTags.Noscript ) );
        Assert.True( HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.TableCell )
            && !HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.Paragraph ) );
        Assert.True( HtmlGrammar.ResourceReferenceAttributes.SequenceEqual( new[] { "src", "href", "poster", "data" } ) );
        Assert.True( !HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Anchor ) && HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Emphasis ) );
        Assert.True( !HtmlGrammar.Phrasing.Contains( "SPAN" )
            && string.Equals( XmlNamespaces.Xhtml, "http://www.w3.org/1999/xhtml", StringComparison.Ordinal ) );
    }
}
