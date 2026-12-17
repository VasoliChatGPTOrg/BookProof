using Vipl.BookProof.BlockEditing;
using Vipl.BookProof.Core.Markup;
using Xunit;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.ClipboardTableChecks cases and assertions with their owner.
public sealed partial class RichContentSuite
{
    [ Fact( DisplayName = "Clipboard tables read HTML or tab-separated cells, refuse spans, empty and oversized tables and insert with an optional header row" ) ]
    public void ClipboardFormats()
    {
        var html = ClipboardTables.Read( new( null, "<meta charset='utf-8'><table><tr><th>Name</th><th>Year</th></tr><tr><td>Kant <b>I.</b></td><td>1781</td></tr><tr><td>Hume</td></tr></table>" ), ct: TestContext.Current.CancellationToken );
        Assert.True( html is { Columns: 2, Rows.Length: 3 } && html.Cell( 1, 0 ) == "Kant I." && html.Cell( 2, 1 ) == "", "The HTML table was not read" );
        var text = ClipboardTables.Read( new( "a\tb\tc\r\nd\te\tf\r\n", null ), ct: TestContext.Current.CancellationToken );
        Assert.True( text is { Columns: 3, Rows.Length: 2 } && text.Cell( 1, 2 ) == "f", "Tab-separated text was not read" );
        foreach ( var content in new ClipboardContent[]
        {
            new( null, "<table><tr><td colspan='2'>x</td></tr></table>" ),
            new( "", null ),
            new( string.Join( '\t', Enumerable.Repeat( "x", TableGeometry.MaximumColumnSpan + 1 ) ), null )
        }

        )
        {
            var refused = false;
            try
            {
                ClipboardTables.Read( content, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException )
            {
                refused = true;
            }

            Assert.True( refused, "An invalid clipboard table was accepted" );
        }

        var source = TableSource( "" );
        var caret = source.IndexOf( "Before", StringComparison.Ordinal );
        var inserted = SourceTables.InsertRows( source, caret, caret, html, true, new(), ct: TestContext.Current.CancellationToken );
        Assert.True( inserted.Text.Contains( "<th scope=\"col\">Name</th>" )
            && inserted.Text.Contains( "<td>Kant I.</td><td>1781</td>" )
            && inserted.Text.Contains( "<td>Hume</td><td></td>" )
            && inserted.Text.Contains( "data-keep='q'>Unchanged</p>" ),
            "The clipboard table was not inserted with its cells: " + inserted.Text );
    }
}
