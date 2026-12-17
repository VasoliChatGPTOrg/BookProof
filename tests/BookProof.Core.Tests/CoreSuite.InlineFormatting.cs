using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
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

    // Issue #14 (EDIT-02): inline formatting behaves consistently for mixed selections; this protects formatting
    // across paragraph text, namespace prefixes and the draft history entry.
    [ Fact( DisplayName = "Inline formatting crosses paragraph text preserves namespace prefixes and stays in draft history" ) ]
    public async Task InlineFormatHistory()
    {
        var book = await Sample( "revision.epub" );
        const string source = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head><h:title>Test</h:title></h:head><h:body><h:p id='a'>First</h:p><!-- exact --><h:p id='b'>Second</h:p></h:body></h:html>";
        await book.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var result = SourceInlineFormatting.Toggle( source, source.IndexOf( "First", StringComparison.Ordinal ), source.IndexOf( "Second", StringComparison.Ordinal ) + 6, InlineFormat.Bold, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        Assert.True( buffer.Error is null && buffer.Modified && book.GetDocumentSource( buffer.Path ) == source );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.Equal( 2, xml.Descendants( XName.Get( "b", "http://www.w3.org/1999/xhtml" ) ).Count() );
        Assert.Contains( "<!-- exact -->", result.Text, StringComparison.Ordinal );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == source );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "formatted.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
        Assert.True( Inspector.Inspect( reloaded, session.Project.Profile, cancellationToken: TestContext.Current.CancellationToken ).All( row => row.Name != "Unapproved element" ), "An XHTML namespace prefix changed the allowed element name" );
        var foreign = result.Text.Replace( "<h:b>", "<h:b xmlns:h='urn:foreign'>", StringComparison.Ordinal );
        await reloaded.ReplaceDocumentSourceAsync( buffer.Path, foreign, ct: TestContext.Current.CancellationToken );
        Assert.True( Inspector.Inspect( reloaded, session.Project.Profile, cancellationToken: TestContext.Current.CancellationToken ).Any( row => row is { Name: "Unapproved element", Value: "<h:b>" } ), "A foreign namespace borrowed the XHTML profile permission" );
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
            var rejected = false;
            try
            {
                SourceInlineFormatting.Toggle( source, start, start + length, InlineFormat.Bold, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException )
            {
                rejected = true;
            }

            Assert.True( rejected, "An unsafe formatting range was accepted" );
        }
    }

    private static readonly ( InlineFormat Format, string Tag )[] InlineFormatCases = [ ( InlineFormat.Bold, "b" ), ( InlineFormat.Italic, "i" ), ( InlineFormat.Underline, "u" ), ( InlineFormat.Strikethrough, "s" ) ];
}
