using Vipl.BookProof.BlockEditing;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    private const string CrossReferenceSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Refs</title></head><body><h2 id='method'>Method</h2><p>See the method part</p></body></html>";

    [ AvaloniaFact( DisplayName = "Merge cells joins the selected cell rectangle in the source editor, split cell restores single cells and Undo restores the table" ) ]
    public void MergeCellsJoinsSelectedCellRectangleInSourceEditor()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Tables</title></head><body><table><tbody>"
            + "<tr><td>Ann</td><td>Bea</td></tr><tr><td>Cid</td><td>Dot</td></tr></tbody></table></body></html>";
        var ( studio, code, original ) = OpenSourceAt( source, "Ann", 1 );
        code.Select( code.Text.IndexOf( "Ann", StringComparison.Ordinal ), code.Text.IndexOf( "Bea", StringComparison.Ordinal ) + 1 - code.Text.IndexOf( "Ann", StringComparison.Ordinal ) );
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "table-merge-cells" );
        Assert.True( code.Text.Contains( "colspan=\"2\">Ann Bea</td>" ) && code.Text.Contains( "<td>Cid</td><td>Dot</td>" ), "The selected cells were not merged: " + code.Text );

        code.CaretOffset = code.Text.IndexOf( "Ann Bea", StringComparison.Ordinal ) + 1;
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "table-split-cell" );
        Assert.True( code.Text.Contains( ">Ann Bea</td><td></td></tr>" ), "The merged cell was not split: " + code.Text );
        UndoRestoresSource( studio, original, 2 );
    }

    [ AvaloniaFact( DisplayName = "Table from clipboard previews the copied size, cancels without edits and inserts the cells after the caret block" ) ]
    public void TableFromClipboardPreviewsCopiedSize()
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
        Assert.True( previewed is { Columns: 2, Rows.Length: 2 } && code.Text == original, "The preview was wrong or cancelling changed the source" );

        studio.DialogAnswers.ClipboardTable = _ => Task.FromResult<bool?>( false );
        Execute( studio, "table-from-clipboard" );
        Assert.True( code.Text.Contains( "<td>Name</td><td>Year</td>" ) && code.Text.Contains( "<td>Kant</td><td>1781</td>" ), "The copied cells were not inserted: " + code.Text );
        UndoRestoresSource( studio, original );
    }

    [ AvaloniaFact( DisplayName = "Cross-reference links the selected text to a chosen heading, keeps the text and undoes" ) ]
    public void CrossReferenceLinksSelectedTextToChosenHeading()
    {
        var ( studio, code, original ) = OpenSourceSelection( CrossReferenceSource, "the method", "the method".Length );
        IReadOnlyList<CrossReferenceTarget>? offered = null;
        studio.DialogAnswers.CrossReference = targets =>
        {
            offered = targets;
            return Task.FromResult<string?>( targets[ 0 ].Href );
        };
        Execute( studio, "insert-cross-reference" );
        Assert.True( offered is [ { Href: "#method", Label: "Method", Kind: CrossReferenceKind.Heading } ] && code.Text.Contains( "See <a href=\"#method\">the method</a> part" ),
            "The cross-reference was not inserted: " + code.Text );
        UndoRestoresSource( studio, original );
    }

    [ AvaloniaFact( DisplayName = "Index entry marks the selected term, adds it to the index in the same document, cancels without edits and undoes" ) ]
    public void IndexEntryMarksSelectedTerm()
    {
        var ( studio, _, original ) = OpenSourceSelection( CrossReferenceSource, "method part", "method".Length );
        SourceIndexTarget? offered = null;
        studio.DialogAnswers.IndexEntry = target =>
        {
            offered = target;
            return Task.FromResult<string?>( null );
        };
        Execute( studio, "insert-index-entry" );
        Assert.True( offered is { Term: "method", IndexPath: "book.xhtml", ExistingEntry: false } && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == original,
            "The index target was wrong or cancelling changed the source" );
        studio.DialogAnswers.IndexEntry = _ => Task.FromResult<string?>( "Method" );
        Execute( studio, "insert-index-entry" );
        var indexed = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
        Assert.True( indexed.Contains( "epub:type=\"index-term\">method</span> part" ) && indexed.Contains( "href=\"#bookproof-index-1\">1</a>" ), "The index entry was not added: " + indexed );
        UndoRestoresSource( studio, original );
    }
}
