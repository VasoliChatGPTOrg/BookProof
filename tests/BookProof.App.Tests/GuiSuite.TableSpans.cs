internal sealed partial class GuiSuite
{
    /// <summary>A revision with one source document open in the code editor, the caret inside the marker and the source as opened.</summary>
    private ( StudioWindow Studio, AvaloniaEdit.TextEditor Code, string Original ) OpenSourceAt( string source, string marker, int into )
    {
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, into );
        return ( studio, code, code.Text );
    }

    private const string CrossReferenceSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Refs</title></head><body><h2 id='method'>Method</h2><p>See the method part</p></body></html>";

    private void TableSpanChecks()
    {
        Test( "Merge cells joins the selected cell rectangle in the source editor, split cell restores single cells and Undo restores the table",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body><table><tbody>"
                + "<tr><td>Ann</td><td>Bea</td></tr><tr><td>Cid</td><td>Dot</td></tr></tbody></table></body></html>";
            var ( studio, code, original ) = OpenSourceAt( source, "Ann", 1 );
            code.Select( code.Text.IndexOf( "Ann", StringComparison.Ordinal ), code.Text.IndexOf( "Bea", StringComparison.Ordinal ) + 1 - code.Text.IndexOf( "Ann", StringComparison.Ordinal ) );
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "table-merge-cells" );
            Check( code.Text.Contains( "colspan=\"2\">Ann Bea</td>" ) && code.Text.Contains( "<td>Cid</td><td>Dot</td>" ), "The selected cells were not merged: " + code.Text );

            code.CaretOffset = code.Text.IndexOf( "Ann Bea", StringComparison.Ordinal ) + 1;
            Dispatcher.UIThread.RunJobs();
            Execute( studio, "table-split-cell" );
            Check( code.Text.Contains( ">Ann Bea</td><td></td></tr>" ), "The merged cell was not split: " + code.Text );
            UndoRestoresSource( studio, original, 2 );
        } );

        Test( "Table from clipboard previews the copied size, cancels without edits and inserts the cells after the caret block",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body><p>Lead paragraph</p></body></html>";
            var ( studio, code, original ) = OpenSourceAt( source, "Lead", 2 );
            ( ( ScriptedClipboard ) studio.ClipboardService ).Content = new( "Name\tYear\nKant\t1781", null );
            ClipboardTable? previewed = null;
            studio.DialogAnswers.ClipboardTable = table =>
            {
                previewed = table;
                return Task.FromResult<bool?>( null );
            };
            Execute( studio, "table-from-clipboard" );
            Check( previewed is { Columns: 2, Rows.Length: 2 } && code.Text == original, "The preview was wrong or cancelling changed the source" );

            studio.DialogAnswers.ClipboardTable = _ => Task.FromResult<bool?>( false );
            Execute( studio, "table-from-clipboard" );
            Check( code.Text.Contains( "<td>Name</td><td>Year</td>" ) && code.Text.Contains( "<td>Kant</td><td>1781</td>" ), "The copied cells were not inserted: " + code.Text );
            UndoRestoresSource( studio, original );
        } );

        Test( "Cross-reference links the selected text to a chosen heading, keeps the text and undoes",
            () =>
        {
            var ( studio, code, original ) = OpenSourceAt( CrossReferenceSource, "the method", 0 );
            code.Select( code.Text.IndexOf( "the method", StringComparison.Ordinal ), "the method".Length );
            Dispatcher.UIThread.RunJobs();
            IReadOnlyList<CrossReferenceTarget>? offered = null;
            studio.DialogAnswers.CrossReference = targets =>
            {
                offered = targets;
                return Task.FromResult<string?>( targets[ 0 ].Href );
            };
            Execute( studio, "insert-cross-reference" );
            Check( offered is [ { Href: "#method", Label: "Method", Kind: CrossReferenceKind.Heading } ] && code.Text.Contains( "See <a href=\"#method\">the method</a> part" ),
                "The cross-reference was not inserted: " + code.Text );
            UndoRestoresSource( studio, original );
        } );
    }
}
