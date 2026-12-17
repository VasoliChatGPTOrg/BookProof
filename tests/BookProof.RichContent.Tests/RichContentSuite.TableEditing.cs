using System.Xml.Linq;
using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.TableEditing cases and assertions with their owner.
public sealed partial class RichContentSuite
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

    [ Fact( DisplayName = "New semantic tables retain surrounding source and expose an editable first cell with scoped headers and a caption" ) ]
    public void NewTable()
    {
        var source = XhtmlSource( "<p id='before'>Before <em>text</em></p><!-- exact --><p id='after'>After</p>" );
        var caret = source.IndexOf( "Before", StringComparison.Ordinal ) + 2;
        var result = SourceTables.Apply( source, caret, caret, new( TableOperation.Insert, 2, 3, "Diagram & figures" ), new(), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        var table = xml.Descendants().Single( element => element.Name.LocalName == "table" );
        Assert.True( table.Descendants().Count( element => element.Name.LocalName == "tr" ) == 2 );
        Assert.True( table.Descendants().Count( element => element.Name.LocalName == "th" && element.Attribute( "scope" )?.Value == "col" ) == 3 );
        Assert.True( table.Elements().First().Value == "Diagram & figures" );
        Assert.Contains( "<p id='before'>Before <em>text</em></p>", result.Text, StringComparison.Ordinal );
        Assert.Contains( "<!-- exact --><p id='after'>After</p>", result.Text, StringComparison.Ordinal );
        var target = SourceTables.Describe( result.Text, result.Anchor, result.Active, ct: TestContext.Current.CancellationToken );
        Assert.True( target is { Existing: true, Rows: 2, Columns: 3, Row: 0, Column: 0 } );
    }

    [ Fact( DisplayName = "Row insertion extends spanning cells inside their group and preserves zero spans and all inline identities" ) ]
    public void RowInsertion()
    {
        foreach ( var zero in new[] { false, true }

        )
        {
            var source = TableSource( zero ? TableMarkup.Replace( "rowspan='2'", "rowspan='00'", StringComparison.Ordinal ) : TableMarkup );
            var result = TableAt( source, "Alpha", TableOperation.RowBelow );
            var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
            Assert.True( ListElement( xml, "body" ).Elements().Count() == 3 && ListElement( xml, "head" ).Elements().Count() == 1 );
            Assert.True( ListElement( xml, "row-header" ).Attribute( "rowspan" )?.Value == ( zero ? "00" : "3" ) );
            Assert.True( ListElement( xml, "mark" ).Value == "č&😀" && ListElement( xml, "row-header" ).Attribute( "scope" )?.Value == "row" );
            Assert.True( SourceTables.Describe( result.Text, result.Anchor, result.Active, ct: TestContext.Current.CancellationToken ) is { Rows: 4, Columns: 3, Row: 2, Column: 1 } );
            Assert.EndsWith( TableTail, result.Text, StringComparison.Ordinal );
        }
    }

    [ Fact( DisplayName = "Column insertion and deletion preserve merged headers colgroup metadata and original cell identities" ) ]
    public void ColumnEdits()
    {
        var source = TableSource( TableMarkup );
        var added = TableAt( source, "Alpha", TableOperation.ColumnBefore );
        var xml = XDocument.Parse( added.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "columns" ).Elements().Count() == 3 );
        Assert.True( ListElement( xml, "h23" ).Attribute( "colspan" )?.Value == "2" );
        Assert.True( SourceTables.Describe( added.Text, added.Anchor, added.Active, ct: TestContext.Current.CancellationToken ) is { Columns: 4, Row: 1, Column: 1 } );
        var removed = SourceTables.Apply( added.Text, added.Anchor, added.Active, new( TableOperation.DeleteColumn ), new(), ct: TestContext.Current.CancellationToken );
        xml = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "columns" ).Elements().Select( element => ( string? ) element.Attribute( "id" ) ).SequenceEqual( new[] { "col-a", "col-b" } ) );
        Assert.True( ListElement( xml, "col-b" ).Attribute( "span" )?.Value == "2" );
        Assert.True( ListElement( xml, "a" ).Value == "Alpha č&😀" && ListElement( xml, "mark" ).Name.LocalName == "em" );
        Assert.True( SourceTables.Describe( removed.Text, removed.Anchor, removed.Active, ct: TestContext.Current.CancellationToken ).Columns == 3 );
        Assert.EndsWith( TableTail, removed.Text, StringComparison.Ordinal );
    }

    [ Fact( DisplayName = "Deleting rows moves shared rowspan content and removes only retired explicit header references" ) ]
    public void RowDeletion()
    {
        var result = TableAt( TableSource( TableMarkup ), "Alpha", TableOperation.DeleteRow );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.True( !xml.Descendants().Any( element => ( string? ) element.Attribute( "id" ) is "a" or "b" or "mark" ) );
        Assert.True( ListElement( xml, "row-header" ).Parent == ListElement( xml, "second-row" ) );
        Assert.True( ListElement( xml, "row-header" ).Attribute( "rowspan" ) is null && ListElement( xml, "row-header" ).Value == "Row" );
        Assert.True( ListElement( xml, "c" ).Attribute( "headers" )?.Value == "h23 row-header" );
        Assert.True( SourceTables.Describe( result.Text, result.Anchor, result.Active, ct: TestContext.Current.CancellationToken ) is { Rows: 2, Columns: 3 } );
    }

    [ Fact( DisplayName = "Header toggles and formatted captions preserve scope author attributes IDs inline markup and directional selections" ) ]
    public void HeaderToggles()
    {
        var source = TableSource( TableMarkup );
        var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
        var result = SourceTables.Apply( source, start + 5, start, new( TableOperation.HeaderRow ), new(), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "a" ).Name.LocalName == "th" && ListElement( xml, "a" ).Attribute( "scope" )?.Value == "col" );
        Assert.True( ListElement( xml, "a" ).Attribute( "headers" )?.Value == "h23 row-header" && ListElement( xml, "mark" ).Name.LocalName == "em" );
        Assert.True( result.Anchor > result.Active );
        result = SourceTables.Apply( result.Text, result.Anchor, result.Active, new( TableOperation.Caption, Caption: "New title" ), new(), ct: TestContext.Current.CancellationToken );
        xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "caption" ).Value == "New title" && ListElement( xml, "caption-word" ).Name.LocalName == "em" );
        Assert.True( ListElement( xml, "caption-word" ).Value == "title" );
        result = TableAt( result.Text, "Gamma", TableOperation.HeaderColumn );
        xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "c" ).Name.LocalName == "th" && ListElement( xml, "c" ).Attribute( "scope" )?.Value == "row" );
        Assert.True( xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).Distinct().Count() == xml.Descendants().Attributes( "id" ).Count() );
    }

    [ Fact( DisplayName = "Unsupported tables last-cell deletion and profile refusal retain source while valid edits share draft history and EPUB export" ) ]
    public async Task UnsupportedTables()
    {
        foreach ( var markup in new[]
        {
            "<table><tr><td>A</td></tr></table>",
            "<table><tr><td>A</td><td>B</td></tr><tr><td>C</td></tr></table>"
        }

        )
        {
            var source = XhtmlSource( markup );
            var caret = source.IndexOf( ">A<", StringComparison.Ordinal ) + 1;
            SourceRejected( () => SourceTables.Apply( source, caret, caret, new( TableOperation.DeleteRow ), new(), ct: TestContext.Current.CancellationToken ) );
            SourceRejected( () => SourceTables.Apply( source, caret, caret, new( TableOperation.DeleteColumn ), new(), ct: TestContext.Current.CancellationToken ) );
        }

        var valid = TableSource( TableMarkup );
        var alpha = valid.IndexOf( "Alpha", StringComparison.Ordinal );
        SourceRejected( () => SourceTables.Apply( valid, alpha, alpha, new( TableOperation.RowBelow ), new()
        {
            AllowedElements = ValidationProfile.Set( [] )
        }, ct: TestContext.Current.CancellationToken ) );
        var session = await SourceSession();
        var book = session.Project.After!;
        await book.ReplaceDocumentSourceAsync( "book.xhtml", valid, ct: TestContext.Current.CancellationToken );
        var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var result = TableAt( valid, "Alpha", TableOperation.ColumnAfter );
        session.UpdateDraft( buffer, result.Text );
        Assert.True( buffer.Error is null && book.GetDocumentSource( buffer.Path ) == valid );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == valid );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "tables.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
        Assert.True( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
    }

    // Issue #337: Delete table removes the selected table after confirmation and reference validation; this
    // protects adjacent tables and references contained in the removed subtree.
    [ Fact( DisplayName = "Deleting a table preserves adjacent tables and accepts references contained in the removed subtree" ) ]
    public async Task TableRemoval()
    {
        var session = await SourceSession();
        const string kept = "<table><tr><td>Neighbor</td></tr></table>";
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body>" + "<p>Before</p>" + TableMarkup + kept + "<p>After</p></body></html>";
        session.UpdateDraft( buffer, source );
        var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
        var result = await session.DeleteTableAsync( buffer, start, start, ct: TestContext.Current.CancellationToken );
        Assert.Contains( "<p>Before</p>" + kept + "<p>After</p>", result.Text, StringComparison.Ordinal );
        Assert.True( !result.Text.Contains( "caption-word", StringComparison.Ordinal ) && result.Anchor == result.Active );
    }

    private const string TableTail = "<p id='outside' data-keep='q'>Unchanged</p></body></html>";

    private static string TableSource( string table ) => XhtmlSource( "<p>Before</p>" + table + "<p id='outside' data-keep='q'>Unchanged</p>" );

    private static SourceStructureResult TableAt( string source, string text, TableOperation operation )
    {
        var caret = source.IndexOf( text, StringComparison.Ordinal ) + 1;
        return SourceTables.Apply( source, caret, caret, new( operation ), new(), ct: TestContext.Current.CancellationToken );
    }
}
