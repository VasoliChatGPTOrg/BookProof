using Xunit;

namespace Vipl.BookProof.SourceModel.Tests;

public sealed partial class SourceSuite
{
    [ Fact( DisplayName = "Mixed inline selections gain one visual format and toggle off without changing links or anchors" ) ]
    public void MixedInlineSelection()
    {
        foreach ( var ( format, tag ) in InlineFormatCases )
        {
            var source = XhtmlSource( $"<p id='p'>Before <{tag} id='mark'>A&amp;😀<span lang='sr'>B</span></{tag}> <a id='link' href='#n'>C</a> after</p><p id='n' data-keep='exact'>Untouched</p>" );
            var start = source.IndexOf( "A&amp;", StringComparison.Ordinal );
            var end = source.IndexOf( ">C</a>", StringComparison.Ordinal ) + 2;
            var applied = SourceInlineFormatting.Toggle( source, end, start, format, ct: TestContext.Current.CancellationToken );
            Assert.True( applied.Anchor > applied.Active, "Formatting reversed the source selection" );
            var xml = XDocument.Parse( applied.Text, LoadOptions.PreserveWhitespace );
            var paragraph = xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "p" );
            var text = paragraph.DescendantNodes().OfType<XText>().Where( node => node.Value.Trim().Length > 0 ).ToArray();
            Assert.True( text.Where( node => node.Value is "A&😀" or "B" or "C" ).All( node => node.Ancestors().Any( element => InlineFormats.ForTag( element.Name.LocalName ) == format ) ) );
            Assert.Equal( "Before A&😀B C after", paragraph.Value );
            Assert.Equal( "#n", xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "link" ).Attribute( "href" )?.Value );
            Assert.Contains( "<p id='n' data-keep='exact'>Untouched</p>", applied.Text, StringComparison.Ordinal );
            var removed = SourceInlineFormatting.Toggle( applied.Text, applied.Anchor, applied.Active, format, ct: TestContext.Current.CancellationToken );
            xml = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
            paragraph = xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "p" );
            Assert.True( paragraph.Descendants().All( element => InlineFormats.ForTag( element.Name.LocalName ) != format ) );
            Assert.Equal( 1, xml.Descendants().Count( element => ( string? ) element.Attribute( "id" ) == "mark" ) );
            Assert.Equal( "Before A&😀B C after", paragraph.Value );
        }
    }

    [ Fact( DisplayName = "Partial removal preserves formatting outside the selection and unrelated nested marks" ) ]
    public void PartialRemoval()
    {
        foreach ( var ( format, tag ) in InlineFormatCases )
        {
            var source = XhtmlSource( $"<p><{tag} id='anchor' title='retained'>abc<small lang='sr'>de</small>f</{tag}></p>" );
            var start = source.IndexOf( "abc", StringComparison.Ordinal ) + 1;
            var end = source.IndexOf( "de</small>", StringComparison.Ordinal ) + 1;
            var result = SourceInlineFormatting.Toggle( source, start, end, format, ct: TestContext.Current.CancellationToken );
            var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
            var expected = new Dictionary<char, bool>
            {
                [ 'a' ] = true,
                [ 'b' ] = false,
                [ 'c' ] = false,
                [ 'd' ] = false,
                [ 'e' ] = true,
                [ 'f' ] = true
            };
            foreach ( var node in xml.DescendantNodes().OfType<XText>() )
            {
                var formatted = node.Ancestors().Any( element => InlineFormats.ForTag( element.Name.LocalName ) == format );
                Assert.True( node.Value.All( character => expected[ character ] == formatted ), "Removing a mark changed text outside its range" );
            }

            var anchor = xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "anchor" );
            Assert.Equal( "retained", anchor.Attribute( "title" )?.Value );
            Assert.Equal( "sr", anchor.Descendants().Single( element => element.Name.LocalName == "small" ).Attribute( "lang" )?.Value );
            Assert.True( result.Anchor < result.Active );
        }
    }

    [ Fact( DisplayName = "Inline commands reject markup entity Unicode and unsupported-content boundaries without editing source" ) ]
    public void InlineAvailability()
    {
        var source = XhtmlSource( "<p title='attribute'>A&amp;😀B<script>inert</script><svg xmlns='http://www.w3.org/2000/svg'><text>vector</text></svg></p>" );
        foreach ( var ( start, length ) in new[]
        {
            ( source.IndexOf( "attribute", StringComparison.Ordinal ), 2 ),
            ( source.IndexOf( "&amp;", StringComparison.Ordinal ) + 1, 2 ),
            ( source.IndexOf( "😀", StringComparison.Ordinal ) + 1, 1 ),
            ( source.IndexOf( "inert", StringComparison.Ordinal ), 5 ),
            ( source.IndexOf( "vector", StringComparison.Ordinal ), 6 )
        }

        )
        {
            Assert.ThrowsAny<InvalidDataException>( () => SourceInlineFormatting.Toggle( source, start, start + length, InlineFormat.Bold, ct: TestContext.Current.CancellationToken ) );
        }
    }

    private static readonly ( InlineFormat Format, string Tag )[] InlineFormatCases = [ ( InlineFormat.Bold, "b" ), ( InlineFormat.Italic, "i" ), ( InlineFormat.Underline, "u" ), ( InlineFormat.Strikethrough, "s" ) ];
}
