namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string BookmarkStateSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Marks</title></head><body><p>Opening words</p><p>Marked sentence</p><p>Closing words</p></body></html>";

    private StudioWindow OpenBookmarkedPassage()
    {
        var ( studio, _, _ ) = OpenSourceSelection( BookmarkStateSource, "Marked sentence", "Marked sentence".Length );
        Execute( studio, "panel-bookmarks", "bookmark-add" );
        return studio;
    }

    // #646 and #437 (8ee06a55). Another view can replace the selected record before this panel redraws.
    private void BookmarkCommandOwnership() => Test( "Bookmark commands refuse a retired panel row before refresh",
        () =>
    {
        var studio = OpenBookmarkedPassage();
        Find<ListBox>( studio, "StudioBookmarks" ).SelectedIndex = 0;
        var mark = studio.State.Bookmarks.Single();
        Check( ReferenceEquals( studio.SelectedBookmark, mark ) );
        string[] commands = [ "bookmark-go", "bookmark-remove", "bookmark-rename" ];
        Check( commands.All( id => studio.CommandUnavailable( id ) is null ) );
        studio.State.Bookmarks[ 0 ] = mark with
        {
        };
        Check( ReferenceEquals( studio.SelectedBookmark, mark ) );
        Check( commands.All( id => studio.CommandUnavailable( id ) == ReadingText.SelectABookmark ) );
        Check( studio.CommandUnavailable( "bookmark-add" ) is null );
        studio.CloseTestSession();
    } );

    // #648 and #437 (8ee06a55). Reopening the same project preserves the saved ID and text.
    // The rename dialog still belongs to the previous session.
    private void BookmarkRenameAfterReload() => Test( "Bookmark rename cannot cross a reload of the same project",
        () =>
    {
        var studio = OpenBookmarkedPassage();
        var original = studio.Session;
        var bookmark = studio.State.Bookmarks.Single();
        var path = Path.Combine( TempDirectory, "reload-bookmark.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        var answer = new TaskCompletionSource<string?>( TaskCreationOptions.RunContinuationsAsynchronously );
        studio.DialogAnswers.BookmarkName = _ => answer.Task;
        var pending = studio.ExecuteAsync( "bookmark-rename" );
        Check( !pending.IsCompleted );
        Pump( studio.LoadProjectLiveAsync( path ) );
        var restored = studio.State.Bookmarks.Single();
        Check( !ReferenceEquals( original, studio.Session ) && restored == bookmark && !ReferenceEquals( restored, bookmark ) );
        var version = studio.Session.ChangeVersion;
        answer.SetResult( "Obsolete rename" );
        Pump( pending );
        Check( ReferenceEquals( restored, studio.State.Bookmarks.Single() ) );
        Check( studio.Session.ChangeVersion == version );
        Find<ListBox>( studio, "StudioBookmarks" ).SelectedIndex = 0;
        Check( ReferenceEquals( studio.SelectedBookmark, restored ) );
        studio.DialogAnswers.BookmarkName = _ => Task.FromResult<string?>( "New name" );
        Execute( studio, "bookmark-rename" );
        Check( studio.State.Bookmarks.Single() == restored with
        {
            Label = "New name"
        } );
        studio.CloseTestSession();
    } );

    // #437 (8ee06a55). Reading and editing share labels, offsets and the persisted project bookmarks.
    private void BookmarkStatesAndProgress() => Test( "Bookmarks are renamed and filtered, show how far through the book they are, and moved, ambiguous or missing text is named without rewriting them",
        () =>
    {
        var ( studio, code, original ) = OpenSourceSelection( BookmarkStateSource, "Marked sentence", "Marked sentence".Length );
        Execute( studio, "panel-bookmarks", "bookmark-add" );
        var list = Find<ListBox>( studio, "StudioBookmarks" );
        var filter = Find<TextBox>( studio, "StudioBookmarkFilter" );
        var progress = Find<TextBlock>( studio, "StudioReadingProgress" );
        var marked = studio.State.Bookmarks.Single();
        var percent = ReadingProgress.Percent( ( double ) marked.Offset / original.Length );
        Check( marked.Book == studio.Session.Project.After!.Name && Rows().SequenceEqual( [ UiText.Format( ReadingText.BookmarkListDetail, "Marked sentence", "book.xhtml", UiText.Format( ReadingText.ProgressPercent, percent ) ) ] ),
            "The bookmark does not record its book or show its progress: " + string.Join( " | ", Rows() ) );
        Check( progress.Text == UiText.Format( ReadingText.ReadingProgressStatus, ReadingProgress.Percent( ( double ) ( marked.Offset + marked.Length ) / original.Length ), "book.xhtml" ),
            "Reading progress is not measured in the document: " + progress.Text );

        // Renaming keeps the place and the identity; cancelling and an unchanged name change nothing.
        studio.DialogAnswers.BookmarkName = _ => Task.FromResult<string?>( null );
        Execute( studio, "bookmark-rename" );
        Check( studio.State.Bookmarks.Single() == marked, "A cancelled rename changed the bookmark" );
        studio.DialogAnswers.BookmarkName = _ => Task.FromResult<string?>( "Key passage" );
        Execute( studio, "bookmark-rename" );
        var renamed = studio.State.Bookmarks.Single();
        Check( renamed == marked with
        {
            Label = "Key passage"
        } && studio.SelectedBookmark == renamed && studio.GlobalStatus.Text == UiText.Format( ReadingText.BookmarkRenamed, "Key passage" ) && code.Text == original,
            "Renaming changed more than the name: " + studio.GlobalStatus.Text );

        code.Select( code.Text.IndexOf( "Closing", StringComparison.Ordinal ), "Closing".Length );
        Dispatcher.UIThread.RunJobs();
        Execute( studio, "bookmark-add" );
        Check( Rows().Length == 2, "The second bookmark is not listed" );
        filter.Text = "key";
        Check( Rows().Length == 1 && Rows()[ 0 ].StartsWith( "Key passage", StringComparison.Ordinal ), "The filter does not match the bookmark name: " + string.Join( " | ", Rows() ) );
        filter.Text = "closing";
        Check( Rows().Length == 1 && Rows()[ 0 ].StartsWith( "Closing", StringComparison.Ordinal ), "The filter does not match the bookmarked text" );
        filter.Text = "";
        Check( Rows().Length == 2 && studio.State.Bookmarks.Count == 2, "Clearing the filter did not list every bookmark" );

        // A second occurrence before the recorded place makes the moved text ambiguous; the bookmark is not rewritten.
        code.Document.Insert( code.Text.IndexOf( "<p>Opening", StringComparison.Ordinal ), "<p>Marked sentence</p>" );
        code.CaretOffset = 0;
        Dispatcher.UIThread.RunJobs();
        Check( Rows().Any( row => row.EndsWith( ReadingText.BookmarkAmbiguous, StringComparison.Ordinal ) ), "An ambiguous bookmark is not named: " + string.Join( " | ", Rows() ) );
        list.SelectedIndex = 0;
        Execute( studio, "bookmark-go" );
        Dispatcher.UIThread.RunJobs();
        // Going there may rebuild the editor, so the selection is read from the one that is shown.
        code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( studio.State.Bookmarks[ 0 ].Offset == marked.Offset && code.SelectedText == "Marked sentence"
            && studio.GlobalStatus.Text == UiText.Format( ReadingText.BookmarkAmbiguousTarget, "Key passage", "book.xhtml" ),
            "An ambiguous bookmark was rewritten or not announced: " + studio.GlobalStatus.Text );

        // Text that is gone is reported and the bookmark stays for the person to remove.
        code.Document.Text = code.Text.Replace( "Marked sentence", "Other" );
        code.CaretOffset = 1;
        Dispatcher.UIThread.RunJobs();
        Check( Rows()[ 0 ].EndsWith( ReadingText.BookmarkMissing, StringComparison.Ordinal ), "A bookmark whose text is gone is not named: " + Rows()[ 0 ] );
        list.SelectedIndex = 0;
        Execute( studio, "bookmark-go" );
        Check( studio.GlobalStatus.Text == UiText.Format( ReadingText.BookmarkTargetMissing, "Key passage", "book.xhtml" ) && studio.State.Bookmarks.Count == 2, "A missing bookmark was removed or not reported" );

        // Workspaces share the bookmarks and the reopened project keeps them with their names.
        Execute( studio, "workspace-reading" );
        Check( studio.State.Bookmarks is [ { Label: "Key passage" }, _ ], "Changing the workspace changed the bookmarks" );
        ReopenProject( studio, "bookmark-states.bookproof" );
        Check( studio.State.Bookmarks.Count == 2 && studio.State.Bookmarks[ 0 ] == renamed, "The renamed bookmark did not survive reopening the project" );
        studio.CloseTestSession();
        return;
        string[] Rows() => [ .. list.Items.Select( row => row!.ToString()! ) ];
    } );
}
