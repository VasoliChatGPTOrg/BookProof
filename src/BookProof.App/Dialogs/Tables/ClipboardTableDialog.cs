namespace Vipl.BookProof.App.Dialogs.Tables;

/// <summary>Previews the copied table's size and first row and asks whether that row becomes column headers; Cancel inserts nothing.</summary>
internal sealed class ClipboardTableDialog : StudioDialog
{
    private const int PreviewCells = 6;

    internal ClipboardTableDialog( ClipboardTable table )
    {
        Title = UiText.RibbonTableFromClipboard;
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var header = Register( "ClipboardTableHeader", new CheckBox
        {
            Content = UiText.ClipboardTableHeaderRow,
            IsChecked = true
        } );
        var insert = Register( "ClipboardTableInsert", PrimaryButton( UiText.InsertClipboardTable, () => header.IsChecked == true ) );
        var first = string.Join( " | ", table.Rows[ 0 ].Take( PreviewCells ) );
        Content = ScrollingForm( [ DialogTitle( Title ),
            Register( "ClipboardTableSize", StudioControls.WrappedText( UiText.Format( UiText.ClipboardTableSize, table.Rows.Length, table.Columns ) ) ),
            StudioControls.WrappedText( UiText.Format( UiText.ClipboardTableFirstRow, first ) ) ],
            insert,
            header );
    }
}
