namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string TableMarkup = """
        <table id='table' class='author'>
          <caption id='caption'>Old <em id='caption-word'>title</em></caption>
          <colgroup id='columns'><col id='col-a'/><col id='col-b' span='2'/></colgroup>
          <thead id='head'><tr id='head-row'><th id='h1' scope='col'>H1</th><th id='h23' colspan='2'>H23</th></tr></thead>
          <tbody id='body'>
            <tr id='first-row'><th id='row-header' scope='row' rowspan='2'>Row</th><td id='a' headers='h23 row-header'>Alpha <em id='mark'>č&amp;😀</em></td><td id='b'>Beta</td></tr>
            <tr id='second-row'><td id='c' headers='h23 row-header a'>Gamma</td><td id='d'>Delta</td></tr>
          </tbody>
        </table>
        """;

    private async Task TableEditing()
    {
        await Test( "New semantic tables retain surrounding source and expose an editable first cell with scoped headers and a caption",
            () =>
            {
                var source = XhtmlSource( "<p id='before'>Before <em>text</em></p><!-- exact --><p id='after'>After</p>" );
                var caret = source.IndexOf( "Before", StringComparison.Ordinal ) + 2;
                var result = SourceTables.Apply( source, caret, caret, new( TableOperation.Insert, 2, 3, "Diagram & figures" ), new() );
                var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                var table = xml.Descendants().Single( element => element.Name.LocalName == "table" );
                Check( table.Descendants().Count( element => element.Name.LocalName == "tr" ) == 2 );
                Check( table.Descendants().Count( element => element.Name.LocalName == "th" && element.Attribute( "scope" )?.Value == "col" ) == 3 );
                Check( table.Elements().First().Value == "Diagram & figures" );
                Check( result.Text.Contains( "<p id='before'>Before <em>text</em></p>", StringComparison.Ordinal ) );
                Check( result.Text.Contains( "<!-- exact --><p id='after'>After</p>", StringComparison.Ordinal ) );
                var target = SourceTables.Describe( result.Text, result.Anchor, result.Active );
                Check( target is { Existing: true, Rows: 2, Columns: 3, Row: 0, Column: 0 } );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Row insertion extends spanning cells inside their group and preserves zero spans and all inline identities",
            () =>
            {
                foreach ( var zero in new[] { false, true } )
                {
                    var source = TableSource( zero ? TableMarkup.Replace( "rowspan='2'", "rowspan='00'", StringComparison.Ordinal ) : TableMarkup );
                    var result = TableAt( source, "Alpha", TableOperation.RowBelow );
                    var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                    Check( ListElement( xml, "body" ).Elements().Count() == 3 && ListElement( xml, "head" ).Elements().Count() == 1 );
                    Check( ListElement( xml, "row-header" ).Attribute( "rowspan" )?.Value == ( zero ? "00" : "3" ) );
                    Check( ListElement( xml, "mark" ).Value == "č&😀" && ListElement( xml, "row-header" ).Attribute( "scope" )?.Value == "row" );
                    Check( SourceTables.Describe( result.Text, result.Anchor, result.Active ) is { Rows: 4, Columns: 3, Row: 2, Column: 1 } );
                    Check( result.Text.EndsWith( TableTail, StringComparison.Ordinal ) );
                }
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Column insertion and deletion preserve merged headers colgroup metadata and original cell identities",
            () =>
            {
                var source = TableSource( TableMarkup );
                var added = TableAt( source, "Alpha", TableOperation.ColumnBefore );
                var xml = XDocument.Parse( added.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "columns" ).Elements().Count() == 3 );
                Check( ListElement( xml, "h23" ).Attribute( "colspan" )?.Value == "2" );
                Check( SourceTables.Describe( added.Text, added.Anchor, added.Active ) is { Columns: 4, Row: 1, Column: 1 } );
                var removed = SourceTables.Apply( added.Text, added.Anchor, added.Active, new( TableOperation.DeleteColumn ), new() );
                xml = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "columns" ).Elements().Select( element => ( string? ) element.Attribute( "id" ) ).SequenceEqual( new[] { "col-a", "col-b" } ) );
                Check( ListElement( xml, "col-b" ).Attribute( "span" )?.Value == "2" );
                Check( ListElement( xml, "a" ).Value == "Alpha č&😀" && ListElement( xml, "mark" ).Name.LocalName == "em" );
                Check( SourceTables.Describe( removed.Text, removed.Anchor, removed.Active ).Columns == 3 );
                Check( removed.Text.EndsWith( TableTail, StringComparison.Ordinal ) );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Deleting rows moves shared rowspan content and removes only retired explicit header references",
            () =>
            {
                var result = TableAt( TableSource( TableMarkup ), "Alpha", TableOperation.DeleteRow );
                var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                Check( !xml.Descendants().Any( element => ( string? ) element.Attribute( "id" ) is "a" or "b" or "mark" ) );
                Check( ListElement( xml, "row-header" ).Parent == ListElement( xml, "second-row" ) );
                Check( ListElement( xml, "row-header" ).Attribute( "rowspan" ) is null && ListElement( xml, "row-header" ).Value == "Row" );
                Check( ListElement( xml, "c" ).Attribute( "headers" )?.Value == "h23 row-header" );
                Check( SourceTables.Describe( result.Text, result.Anchor, result.Active ) is { Rows: 2, Columns: 3 } );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Header toggles and formatted captions preserve scope author attributes IDs inline markup and directional selections",
            () =>
            {
                var source = TableSource( TableMarkup );
                var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
                var result = SourceTables.Apply( source, start + 5, start, new( TableOperation.HeaderRow ), new() );
                var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "a" ).Name.LocalName == "th" && ListElement( xml, "a" ).Attribute( "scope" )?.Value == "col" );
                Check( ListElement( xml, "a" ).Attribute( "headers" )?.Value == "h23 row-header" && ListElement( xml, "mark" ).Name.LocalName == "em" );
                Check( result.Anchor > result.Active );
                result = SourceTables.Apply( result.Text, result.Anchor, result.Active, new( TableOperation.Caption, Caption: "New title" ), new() );
                xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "caption" ).Value == "New title" && ListElement( xml, "caption-word" ).Name.LocalName == "em" );
                Check( ListElement( xml, "caption-word" ).Value == "title" );
                result = TableAt( result.Text, "Gamma", TableOperation.HeaderColumn );
                xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
                Check( ListElement( xml, "c" ).Name.LocalName == "th" && ListElement( xml, "c" ).Attribute( "scope" )?.Value == "row" );
                Check( xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).Distinct().Count() == xml.Descendants().Attributes( "id" ).Count() );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        await Test( "Unsupported tables last-cell deletion and profile refusal retain source while valid edits share draft history and EPUB export",
            async () =>
            {
                foreach ( var markup in new[]
                         {
                             "<table><tr><td>A</td></tr></table>", "<table><tr><td>A</td><td>B</td></tr><tr><td>C</td></tr></table>"
                         } )
                {
                    var source = XhtmlSource( markup );
                    var caret = source.IndexOf( ">A<", StringComparison.Ordinal ) + 1;
                    SourceRejected( () => SourceTables.Apply( source, caret, caret, new( TableOperation.DeleteRow ), new() ) );
                    SourceRejected( () => SourceTables.Apply( source, caret, caret, new( TableOperation.DeleteColumn ), new() ) );
                }
                var valid = TableSource( TableMarkup );
                var alpha = valid.IndexOf( "Alpha", StringComparison.Ordinal );
                SourceRejected( () => SourceTables.Apply( valid, alpha, alpha, new( TableOperation.RowBelow ), new()
                {
                    AllowedElements = ValidationProfile.Set( [] )
                } ) );
                var session = await SourceSession().ConfigureAwait( false );
                var book = session.Project.After!;
                await book.ReplaceDocumentSourceAsync( "book.xhtml", valid ).ConfigureAwait( false );
                var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
                var buffer = session.Open( BookSide.Revision, "book.xhtml" );
                var result = TableAt( valid, "Alpha", TableOperation.ColumnAfter );
                session.UpdateDraft( buffer, result.Text );
                Check( buffer.Error is null && book.GetDocumentSource( buffer.Path ) == valid );
                Check( session.UndoDraft( buffer ) && buffer.Draft == valid );
                Check( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
                await session.ApplyDraftsAsync().ConfigureAwait( false );
                var reloaded = await Book.LoadBytesAsync( "tables.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
                Check( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
            } ).ConfigureAwait( false );
    }

    private Task TableRemoval() =>
        // Issue #337: Delete table removes the selected table after confirmation and reference validation; this
        // protects adjacent tables and references contained in the removed subtree.
        Test( "Deleting a table preserves adjacent tables and accepts references contained in the removed subtree",
            async () =>
        {
            var session = await SourceSession().ConfigureAwait( false );
            const string kept = "<table><tr><td>Neighbor</td></tr></table>";
            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body>"
                + "<p>Before</p>" + TableMarkup + kept + "<p>After</p></body></html>";
            session.UpdateDraft( buffer, source );
            var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
            var result = await session.DeleteTableAsync( buffer, start, start ).ConfigureAwait( false );
            Check( result.Text.Contains( "<p>Before</p>" + kept + "<p>After</p>", StringComparison.Ordinal ) );
            Check( !result.Text.Contains( "caption-word", StringComparison.Ordinal ) && result.Anchor == result.Active );
        } );

    private const string TableTail = "<p id='outside' data-keep='q'>Unchanged</p></body></html>";

    private static string TableSource( string table ) => XhtmlSource( "<p>Before</p>" + table + "<p id='outside' data-keep='q'>Unchanged</p>" );

    private static SourceStructureResult TableAt( string source, string text, TableOperation operation )
    {
        var caret = source.IndexOf( text, StringComparison.Ordinal ) + 1;
        return SourceTables.Apply( source, caret, caret, new( operation ), new() );
    }
}
