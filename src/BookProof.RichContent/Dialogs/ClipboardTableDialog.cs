namespace Vipl.BookProof.RichContent;

/// <summary>Previews the copied table's size and first row and asks whether that row becomes column headers; Cancel inserts nothing.</summary>
public sealed class ClipboardTableDialog : DialogView
{
    private const int PreviewCells = 6;

    public ClipboardTableDialog( ClipboardTable table )
    {
        Title = RichContentText.RibbonTableFromClipboard;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var header = Forms.Register( "ClipboardTableHeader", new CheckBox
        {
            Content = RichContentText.ClipboardTableHeaderRow,
            IsChecked = true
        } );
        var insert = Forms.Register( "ClipboardTableInsert", Forms.PrimaryButton( RichContentText.InsertClipboardTable, () => header.IsChecked == true ) );
        var first = string.Join( " | ", table.Rows[ 0 ].Take( PreviewCells ) );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ),
            Forms.Register( "ClipboardTableSize", WrappedText( ControlsText.Format( RichContentText.ClipboardTableSize, table.Rows.Length, table.Columns ) ) ),
            WrappedText( ControlsText.Format( RichContentText.ClipboardTableFirstRow, first ) ) ],
            insert,
            header );
    }
}
