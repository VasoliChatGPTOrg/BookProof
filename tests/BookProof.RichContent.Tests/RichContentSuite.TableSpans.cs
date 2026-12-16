using Vipl.BookProof.Core;

namespace Vipl.BookProof.RichContent.Tests;

// #650 and #667. Preserve the original CoreSuite.TableSpanChecks cases and assertions with their owner.
internal sealed partial class RichContentSuite
{
    private const string SpanTable = "<table id='t'><tbody><tr><td id='a'>A<em>1</em></td><td id='b'>B</td><td>C</td></tr>"
        + "<tr><td id='d'>D</td><td id='e'>E</td><td>F</td></tr><tr><th scope='row'>G</th><td>H</td><td>I</td></tr></tbody></table>";

    /// <summary>Applies a table operation over the source range from the first to the last marker.</summary>
    private static SourceStructureResult TableRange( string source, string from, string to, TableOperation operation )
        => SourceTables.Apply( source, source.IndexOf( from, StringComparison.Ordinal ), source.IndexOf( to, StringComparison.Ordinal ), new( operation ), new() );

    private async Task TableSpanChecks()
    {
        await Test( "Merge cells joins a rectangle into one spanning cell with all children, and split restores single cells on both axes",
            () =>
            {
                var source = TableSource( SpanTable );
                var merged = TableRange( source, "A<em>", "E</td>", TableOperation.MergeCells );
                Check( merged.Text.Contains( "<td id=\"a\" rowspan=\"2\" colspan=\"2\">A<em>1</em> B D E</td>" ),
                    "The merged cell lost children or spans: " + merged.Text );
                Check( !merged.Text.Contains( "id=\"b\"" ) && !merged.Text.Contains( "id=\"e\"" ) && merged.Text.Contains( "<td>C</td>" ) && merged.Text.Contains( "<td>F</td>" )
                       && merged.Text.Contains( "data-keep='q'>Unchanged</p>" ),
                    "Merging changed cells outside the rectangle" );

                var split = SourceTables.Apply( merged.Text, merged.Anchor, merged.Active, new( TableOperation.SplitCell ), new() );
                Check( split.Text.Contains( "<td id=\"a\">A<em>1</em> B D E</td><td></td><td>C</td>" ) && split.Text.Contains( "<tr><td></td><td></td><td>F</td></tr>" ),
                    "Splitting did not restore the logical grid: " + split.Text );
                return Task.CompletedTask;
            } );

        await Test( "Merge cells refuses non-rectangular selections, mixed header cells and single cells without changing the table",
            () =>
            {
                var source = TableSource( SpanTable );
                var irregular = TableRange( source, "A<em>", "E</td>", TableOperation.MergeCells ).Text;
                foreach ( var ( text, from, to ) in new[]
                         {
                             ( irregular, "C</td>", "H</td>" ), ( source, "D</td>", "G</th>" ), ( source, "B</td>", "B</td>" )
                         } )
                {
                    var refused = false;
                    try
                    {
                        TableRange( text, from, to, TableOperation.MergeCells );
                    }
                    catch ( InvalidDataException )
                    {
                        refused = true;
                    }

                    Check( refused, $"Merging {from}..{to} was accepted" );
                }

                Check( TableRange( irregular, "C</td>", "F</td>", TableOperation.MergeCells ).Text.Contains( "rowspan=\"2\">C F</td>" ), "A rectangle beside a spanning cell was not merged" );
                return Task.CompletedTask;
            } );
    }
}
