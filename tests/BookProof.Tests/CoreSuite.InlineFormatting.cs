namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task InlineFormatting()
    {
        await Test( "Mixed inline selections gain one visual format and toggle off without changing links or anchors",
            () =>
            {
                foreach ( var ( format, tag ) in InlineFormatCases )
                {
                    var source = XhtmlSource( $"<p id='p'>Before <{tag} id='mark'>A&amp;😀<span lang='sr'>B</span></{tag}> <a id='link' href='#n'>C</a> after</p><p id='n' data-keep='exact'>Untouched</p>" );
                    var start = source.IndexOf( "A&amp;", StringComparison.Ordinal );
                    var end = source.IndexOf( ">C</a>", StringComparison.Ordinal ) + 2;
                    var applied = SourceInlineFormatting.Toggle( source, end, start, format );
                    Check( applied.Anchor > applied.Active, "Formatting reversed the source selection" );
                    var xml = XDocument.Parse( applied.Text, LoadOptions.PreserveWhitespace );
                    var paragraph = xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "p" );
                    var text = paragraph.DescendantNodes().OfType<XText>().Where( node => node.Value.Trim().Length > 0 ).ToArray();
                    Check( text.Where( node => node.Value is "A&😀" or "B" or "C" ).All( node => node.Ancestors().Any( element => InlineFormats.ForTag( element.Name.LocalName ) == format ) ) );
                    Check( paragraph.Value == "Before A&😀B C after" );
                    Check( xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "link" ).Attribute( "href" )?.Value == "#n" );
                    Check( applied.Text.Contains( "<p id='n' data-keep='exact'>Untouched</p>", StringComparison.Ordinal ) );

                    var removed = SourceInlineFormatting.Toggle( applied.Text, applied.Anchor, applied.Active, format );
                    xml = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
                    paragraph = xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "p" );
                    Check( !paragraph.Descendants().Any( element => InlineFormats.ForTag( element.Name.LocalName ) == format ) );
                    Check( xml.Descendants().Count( element => ( string? ) element.Attribute( "id" ) == "mark" ) == 1 );
                    Check( paragraph.Value == "Before A&😀B C after" );
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Partial removal preserves formatting outside the selection and unrelated nested marks",
            () =>
            {
                foreach ( var ( format, tag ) in InlineFormatCases )
                {
                    var source = XhtmlSource( $"<p><{tag} id='anchor' title='retained'>abc<small lang='sr'>de</small>f</{tag}></p>" );
                    var start = source.IndexOf( "abc", StringComparison.Ordinal ) + 1;
                    var end = source.IndexOf( "de</small>", StringComparison.Ordinal ) + 1;
                    var result = SourceInlineFormatting.Toggle( source, start, end, format );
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
                        Check( node.Value.All( character => expected[ character ] == formatted ), "Removing a mark changed text outside its range" );
                    }
                    var anchor = xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "anchor" );
                    Check( anchor.Attribute( "title" )?.Value == "retained" );
                    Check( anchor.Descendants().Single( element => element.Name.LocalName == "small" ).Attribute( "lang" )?.Value == "sr" );
                    Check( result.Anchor < result.Active );
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #14 (EDIT-02): inline formatting behaves consistently for mixed selections; this protects formatting
        // across paragraph text, namespace prefixes and the draft history entry.
        await Test( "Inline formatting crosses paragraph text preserves namespace prefixes and stays in draft history",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                const string source = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head><h:title>Test</h:title></h:head><h:body><h:p id='a'>First</h:p><!-- exact --><h:p id='b'>Second</h:p></h:body></h:html>";
                await book.ReplaceDocumentSourceAsync( "book.xhtml", source ).ConfigureAwait( false );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var result = SourceInlineFormatting.Toggle( source, source.IndexOf( "First", StringComparison.Ordinal ), source.IndexOf( "Second", StringComparison.Ordinal ) + 6, InlineFormat.Bold );
                session.UpdateDraft( buffer, result.Text );
                Check( buffer.Error is null && buffer.Modified && book.GetDocumentSource( buffer.Path ) == source );
                var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                Check( xml.Descendants( XName.Get( "b", "http://www.w3.org/1999/xhtml" ) ).Count() == 2 );
                Check( result.Text.Contains( "<!-- exact -->", StringComparison.Ordinal ) );
                Check( session.UndoDraft( buffer ) && buffer.Draft == source );
                Check( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "formatted.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
                Check( !Inspector.Inspect( reloaded, session.Project.Profile ).Any( row => row.Name == "Unapproved element" ),
                    "An XHTML namespace prefix changed the allowed element name" );
                var foreign = result.Text.Replace( "<h:b>", "<h:b xmlns:h='urn:foreign'>", StringComparison.Ordinal );
                await reloaded.ReplaceDocumentSourceAsync( buffer.Path, foreign ).ConfigureAwait( false );
                Check( Inspector.Inspect( reloaded, session.Project.Profile ).Any( row => row is { Name: "Unapproved element", Value: "<h:b>" } ),
                    "A foreign namespace borrowed the XHTML profile permission" );
            } ).ConfigureAwait( false );

        await Test( "Inline commands reject markup entity Unicode and unsupported-content boundaries without editing source",
            () =>
            {
                var source = XhtmlSource( "<p title='attribute'>A&amp;😀B<script>inert</script><svg xmlns='http://www.w3.org/2000/svg'><text>vector</text></svg></p>" );
                foreach ( var ( start, length ) in new[]
                         {
                             ( source.IndexOf( "attribute", StringComparison.Ordinal ), 2 ),
                             ( source.IndexOf( "&amp;", StringComparison.Ordinal ) + 1, 2 ),
                             ( source.IndexOf( "😀", StringComparison.Ordinal ) + 1, 1 ),
                             ( source.IndexOf( "inert", StringComparison.Ordinal ), 5 ),
                             ( source.IndexOf( "vector", StringComparison.Ordinal ), 6 )
                         } )
                {
                    var rejected = false;
                    try
                    {
                        SourceInlineFormatting.Toggle( source, start, start + length, InlineFormat.Bold );
                    }
                    catch ( InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected, "An unsafe formatting range was accepted" );
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );
    }

    private static readonly ( InlineFormat Format, string Tag )[] InlineFormatCases =
    [
        ( InlineFormat.Bold, "b" ), ( InlineFormat.Italic, "i" ), ( InlineFormat.Underline, "u" ), ( InlineFormat.Strikethrough, "s" )
    ];
}
