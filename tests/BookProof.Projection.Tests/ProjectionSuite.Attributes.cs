using Xunit;

namespace Vipl.BookProof.Projection.Tests;

public sealed partial class ProjectionSuite
{
    [ Fact( DisplayName = "A projected position names its document, its paragraph number there, the paragraph's source line and the page before it" ) ]
    public async Task ProjectedPosition()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var projection = DefaultProjection( book );
        var position = projection.Text.IndexOf( "Numbers matter", StringComparison.Ordinal );
        var block = projection.BlockAt( position )!;
        var location = projection.LocationAt( position );
        Assert.True( location is { Document: "book.xhtml", Line: 6, Page: "3", Paragraph: > 1 }
            && location.Paragraph == block.Index - projection.Blocks.First( candidate => candidate.Document == "book.xhtml" ).Index + 1,
            $"The location was {location}" );
    }

    [ Fact( DisplayName = "Projected inline text uses its paragraph's current serialized line after a DOM edit" ) ]
    public async Task ProjectedInlineStyles()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Locations</title></head><body>\n<p id='target'>Before\n<em>Nested</em> after</p>\n</body></html>";
        var book = await Book.LoadBytesAsync( "locations.xhtml", Encoding.UTF8.GetBytes( source ), ct: TestContext.Current.CancellationToken );
        var document = book.Documents.Single();
        document.Edit( dom =>
        {
            dom.Body!.InsertBefore( dom.CreateTextNode( "\n\n" ), dom.Body.FirstChild );
            dom.GetElementById( "target" )!.SetAttribute( "title", "Edited" );
        } );
        var serialized = document.Serialize();
        var paragraph = serialized.IndexOf( "<p ", StringComparison.Ordinal );
        var expectedLine = serialized[ .. paragraph ].Count( character => character == '\n' ) + 1;
        var projection = DefaultProjection( book );
        var position = projection.Text.IndexOf( "Nested", StringComparison.Ordinal );
        Assert.True( projection.LocationAt( position )?.Line == expectedLine, "Inline text did not use the current paragraph source line" );
        Assert.True( Encoding.UTF8.GetString( book.OriginalContent.AsSpan() ) == source, "Location indexing changed the original bytes" );
    }
}
