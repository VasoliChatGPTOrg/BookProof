namespace Vipl.BookProof.App.Dialogs;

/// <summary>Asks for a bookmark's name; an empty name returns to the one derived from the bookmarked text.</summary>
internal sealed class BookmarkNameDialog : StudioDialog
{
    internal BookmarkNameDialog( BookBookmark bookmark )
    {
        Title = UiText.RenameBookmark;
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var name = TextField( "BookmarkName", bookmark.Label, UiText.BookmarkName );
        var rename = PrimaryButton( UiText.RibbonRename, () => name.Text?.Trim() ?? "" );
        Register( "BookmarkRename", rename );
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.Format( UiText.RenameBookmarkHelp, bookmark.Path ) ) ],
            rename,
            FormFields( StudioControls.Text( UiText.BookmarkName ), name ) );
        Opened += ( _, _ ) =>
        {
            name.Focus();
            name.SelectAll();
        };
    }
}
