namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task ListEditing()
    {
        await Test( "List creation wraps selected paragraphs while retaining inline markup anchors comments and outside source",
            () =>
            {
                foreach ( var edit in new[] { ListEdit.Unordered, ListEdit.Ordered } )
                {
                    var source = XhtmlSource( "<p id='a' lang='sr'>Alpha <strong>č&amp;😀</strong></p><!-- exact --><p id='b'><a href='#outside'>Beta</a></p><p id='outside' data-keep='exact'>Untouched</p>" );
                    var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
                    var end = source.IndexOf( "Beta", StringComparison.Ordinal ) + 4;
                    var result = SourceLists.Apply( source, end, start, edit );
                    var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                    var list = xml.Descendants().Single( element => element.Name.LocalName == ( edit == ListEdit.Ordered ? "ol" : "ul" ) );
                    Check( list.Elements().Count() == 2 && list.Elements().All( element => element.Name.LocalName == "li" ) );
                    Check( ListElement( xml, "a" ).Name.LocalName == "p" && ListElement( xml, "a" ).Attribute( "lang" )?.Value == "sr" );
                    Check( ListElement( xml, "b" ).Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value == "#outside" );
                    Check( list.DescendantNodes().OfType<XComment>().Single().Value == " exact " );
                    Check( result.Text.Contains( "<p id='outside' data-keep='exact'>Untouched</p>", StringComparison.Ordinal ) );
                    Check( result.Anchor > result.Active );
                    Check( result.Active == result.Text.IndexOf( "Alpha", StringComparison.Ordinal ), "The range must start at the original selected text" );
                    Check( result.Anchor == result.Text.IndexOf( "Beta", StringComparison.Ordinal ) + 4, "The range must end at the original selected text" );
                    using var model = new DesignDocument( result.Text );
                    Check( model.LocationAtSource( BookSide.Revision, "book.xhtml", result.Active ).ElementId == "a" );
                    Check( model.LocationAtSource( BookSide.Revision, "book.xhtml", result.Anchor ).ElementId == "b" );
                    var removed = SourceLists.Apply( result.Text, result.Anchor, result.Active, edit );
                    var unlisted = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
                    Check( ListElement( unlisted, "a" ).Parent == ListElement( unlisted, "b" ).Parent );
                    Check( removed.Active == removed.Text.IndexOf( "Alpha", StringComparison.Ordinal ) );
                    Check( removed.Anchor == removed.Text.IndexOf( "Beta", StringComparison.Ordinal ) + 4 );
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Partial list type changes preserve untouched counters and keep every author identity unique",
            () =>
            {
                var source = XhtmlSource( "<ol id='list' class='author' start='5' type='A'><li id='a'>Alpha</li><li id='b' value='9'>Beta <em id='em'>marked</em></li><li id='c'>Gamma</li></ol>" );
                var caret = source.IndexOf( "Beta", StringComparison.Ordinal ) + 1;
                var result = SourceLists.Apply( source, caret, caret, ListEdit.Unordered );
                var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                var container = ListElement( xml, "list" );
                Check( container.Name.LocalName == "div" && container.Attribute( "class" )?.Value == "author" );
                var lists = container.Elements().ToArray();
                Check( lists.Select( element => element.Name.LocalName ).SequenceEqual( new[] { "ol", "ul", "ol" } ) );
                Check( lists[ 0 ].Attribute( "start" )?.Value == "5" && lists[ 2 ].Attribute( "start" )?.Value == "10" );
                Check( lists[ 0 ].Attribute( "type" )?.Value == "A" && lists[ 2 ].Attribute( "type" )?.Value == "A" );
                Check( ListElement( xml, "b" ).Attribute( "value" ) is null && ListElement( xml, "em" ).Name.LocalName == "em" );
                Check( xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).Distinct().Count() == 5 );
                result = SourceLists.Apply( result.Text, result.Anchor, result.Active, ListEdit.Unordered );
                xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "b" ).Name.LocalName == "p" && !xml.Descendants().Any( element => element.Name.LocalName == "ul" ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Indent and outdent preserve nested item identities and keep the parent's own text as an editable paragraph",
            () =>
            {
                var source = XhtmlSource( "<ul id='list'><li id='a'>Alpha</li><li id='b'>Beta <em id='mark'>emphasis</em></li><li id='c'>Gamma</li></ul>" );
                var caret = source.IndexOf( "Beta", StringComparison.Ordinal ) + 2;
                var indented = SourceLists.Apply( source, caret, caret, ListEdit.Indent );
                var xml = XDocument.Parse( indented.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "b" ).Parent?.Parent == ListElement( xml, "a" ) );
                Check( ListElement( xml, "a" ).Elements().First().Name.LocalName == "p" );
                Check( ListElement( xml, "mark" ).Value == "emphasis" );
                var outdented = SourceLists.Apply( indented.Text, indented.Anchor, indented.Active, ListEdit.Outdent );
                xml = XDocument.Parse( outdented.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "b" ).Parent == ListElement( xml, "list" ) );
                Check( ListElement( xml, "list" ).Elements().Select( element => ( string? ) element.Attribute( "id" ) ).SequenceEqual( new[] { "a", "b", "c" } ) );
                Check( ListElement( xml, "mark" ).Parent == ListElement( xml, "b" ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Outdenting a nested item retains its following siblings as a nested group and preserves deeper lists",
            () =>
            {
                var source = XhtmlSource( "<ul id='main'><li id='a'>Alpha<ul id='nested'><li id='b'>Beta</li><li id='c'>Gamma<ul id='deep'><li id='d'>Deep</li></ul></li></ul></li><li id='e'>Last</li></ul>" );
                var caret = source.IndexOf( "Beta", StringComparison.Ordinal ) + 2;
                var result = SourceLists.Apply( source, caret, caret, ListEdit.Outdent );
                var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "b" ).Parent == ListElement( xml, "main" ) );
                Check( ListElement( xml, "c" ).Parent?.Parent == ListElement( xml, "b" ) );
                Check( ListElement( xml, "d" ).Parent == ListElement( xml, "deep" ) );
                Check( ListElement( xml, "nested" ).Name.LocalName == "div" );
                Check( ListElement( xml, "a" ).Value == "Alpha" && ListElement( xml, "b" ).Value == "BetaGammaDeep" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "List guards retain trailing content and reject invalid nesting targets",
            () =>
            {
                foreach ( var ( body, text, edit ) in new[]
                         {
                             ( "<ul><li>First</li><li>Next</li></ul>", "First", ListEdit.Indent ),
                             ( "<ul><li>Parent<ul><li>Nested</li></ul><p>Trailing content</p></li></ul>", "Nested", ListEdit.Outdent ),
                             ( "<p>Plain</p>", "Plain", ListEdit.Indent )
                         } )
                {
                    var source = XhtmlSource( body );
                    var caret = source.IndexOf( text, StringComparison.Ordinal ) + 1;
                    var rejected = false;
                    try
                    {
                        SourceLists.Apply( source, caret, caret, edit );
                    }
                    catch ( InvalidDataException )
                    {
                        rejected = true;
                    }
                    Check( rejected );
                }
                Check( ListNumbering.Ordinals( "5", true, [ null, "2", null ] ).SequenceEqual( new long[] { 5, 2, 1 } ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #16 (EDIT-05): list edits share draft Undo history and export valid XHTML without changing unrelated resources.
        // Issue #500 (TD-53): the exported source was parsed and the result dropped; the parsed root is checked now.
        await Test( "List edits share draft Undo history and export valid XHTML without changing unrelated EPUB resources",
            async () =>
            {
                var book = await Sample( "revision.epub" ).ConfigureAwait( false );
                var source = XhtmlSource( "<p id='a'>Alpha</p><p id='b'>Beta</p>" );
                await book.ReplaceDocumentSourceAsync( "book.xhtml", source ).ConfigureAwait( false );
                var original = book.Resources.ToDictionary( item => item.Key, item => item.Value );
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, book );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var result = SourceLists.Apply( source, source.IndexOf( "Alpha", StringComparison.Ordinal ), source.IndexOf( "Beta", StringComparison.Ordinal ) + 4, ListEdit.Ordered );
                session.UpdateDraft( buffer, result.Text );
                var created = result.Text;
                var caret = created.IndexOf( "Beta", StringComparison.Ordinal ) + 2;
                result = SourceLists.Apply( created, caret, caret, ListEdit.Indent );
                session.UpdateDraft( buffer, result.Text );
                Check( buffer.Error is null && book.GetDocumentSource( buffer.Path ) == source );
                Check( session.UndoDraft( buffer ) && buffer.Draft == created );
                Check( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "lists.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                CheckXhtmlDocument( reloaded.GetDocumentSource( buffer.Path ) );
                Check( original.Where( item => item.Key != buffer.Path ).All( item => reloaded.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
            } ).ConfigureAwait( false );
    }

    private static XElement ListElement( XContainer xml, string id ) => xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == id );
}
