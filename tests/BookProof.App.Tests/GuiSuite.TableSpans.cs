internal sealed partial class GuiSuite
{
    private void TableSpanChecks()
    {
        Test( "Merge cells joins the selected cell rectangle in the source editor, split cell restores single cells and Undo restores the table",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body><table><tbody>"
                + "<tr><td>Ann</td><td>Bea</td></tr><tr><td>Cid</td><td>Dot</td></tr></tbody></table></body></html>";
            var studio = OpenRevisionSource( source );
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Ann", 1 );
            var original = code.Text;
            code.Select( code.Text.IndexOf( "Ann", StringComparison.Ordinal ), code.Text.IndexOf( "Bea", StringComparison.Ordinal ) + 1 - code.Text.IndexOf( "Ann", StringComparison.Ordinal ) );
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "table-merge-cells" );
            Check( code.Text.Contains( "colspan=\"2\">Ann Bea</td>" ) && code.Text.Contains( "<td>Cid</td><td>Dot</td>" ), "The selected cells were not merged: " + code.Text );

            code.CaretOffset = code.Text.IndexOf( "Ann Bea", StringComparison.Ordinal ) + 1;
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "table-split-cell" );
            Check( code.Text.Contains( ">Ann Bea</td><td></td></tr>" ), "The merged cell was not split: " + code.Text );
            Execute( studio, "undo" );
            Execute( studio, "undo" );
            Check( code.Text == original, "Undo did not restore the original table" );
            studio.CloseTestSession();
        } );
    }
}
