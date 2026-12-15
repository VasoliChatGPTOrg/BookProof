namespace Vipl.BookProof.Reading;

/// <summary>Asks for a bookmark's name; an empty name returns to the one derived from the bookmarked text.</summary>
public sealed class BookmarkNameDialog : DialogView
{
    public BookmarkNameDialog( BookBookmark bookmark )
    {
        Title = ReadingText.RenameBookmark;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var name = Forms.TextField( "BookmarkName", bookmark.Label, ReadingText.BookmarkName );
        var rename = Forms.PrimaryButton( ControlsText.RibbonRename, () => name.Text?.Trim() ?? "" );
        Forms.Register( "BookmarkRename", rename );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( ControlsText.Format( ReadingText.RenameBookmarkHelp, bookmark.Path ) ) ],
            rename,
            FormFields( Text( ReadingText.BookmarkName ), name ) );
        Opened += ( _, _ ) =>
        {
            name.Focus();
            name.SelectAll();
        };
    }
}
