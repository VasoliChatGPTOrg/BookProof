using BookProof.App.Shell.Panels;

namespace BookProof.App;

/// <summary>
/// Project bookmarks: each names a resource range by a stable ID and finds its text again after edits. The bookmarks tool is a
/// dock of its own, so showing or hiding it leaves Contents and the reading position as they are.
/// </summary>
public sealed partial class StudioWindow
{
    private BookmarksPanel? _bookmarksPanel;

    internal BookBookmark? SelectedBookmark => _bookmarksPanel?.Selected;

    private void RegisterBookmarkCommands()
    {
        _commandRouter.Register( "bookmark-add", AddBookmark, BookmarkSourceUnavailable );
        _commandRouter.Register( "bookmark-remove", RemoveSelectedBookmark, SelectedBookmarkUnavailable );
        _commandRouter.Register( "bookmark-go", GoToSelectedBookmarkAsync, SelectedBookmarkUnavailable );
    }

    private Control BookmarksPanelContent()
    {
        _bookmarksPanel = new( _names,
            () => _ = ExecuteCommandAsync( "bookmark-go" ),
            UpdateContentCommands,
            Cmd( "bookmark-go", UiText.RibbonGoToBookmark, "next" ),
            Cmd( "bookmark-add", UiText.RibbonAddBookmark, "plus" ),
            Cmd( "bookmark-remove", UiText.RibbonRemoveBookmark, "delete" ) );
        _bookmarksPanel.Show( State.Bookmarks );
        return _bookmarksPanel.Content;
    }

    private string? BookmarkSourceUnavailable()
    {
        if ( ActiveBuffer is not { } buffer )
            return UiText.OpenATextResourceToAddABookmark;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        return ContentUsesCode || view.Selection is not null || view.Position is not null ? null : UiText.OpenATextResourceToAddABookmark;
    }

    private string? SelectedBookmarkUnavailable() => SelectedBookmark is null ? UiText.SelectABookmark : null;

    /// <summary>Bookmarks the selection, or the caret, of the active resource without changing its source or selection.</summary>
    private void AddBookmark()
    {
        var input = PeekContentSelection();
        var buffer = input.Source.Buffer;
        var bookmark = BookBookmarks.Create( buffer.Side, buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active );
        ChangeBookmarks( () => State.Bookmarks.Add( bookmark ), bookmark.Id );
        GlobalStatus.Text = UiText.Format( UiText.BookmarkAdded, bookmark.Label );
    }

    private void RemoveSelectedBookmark()
    {
        var bookmark = SelectedBookmark!;
        ChangeBookmarks( () => State.Bookmarks.RemoveAll( item => item.Id == bookmark.Id ) );
        GlobalStatus.Text = UiText.Format( UiText.BookmarkRemoved, bookmark.Label );
    }

    /// <summary>Opens the bookmarked resource and selects the bookmarked range where its text is now; a lost text is reported.</summary>
    private async Task GoToSelectedBookmarkAsync()
    {
        var bookmark = SelectedBookmark!;
        if ( Session.BookFor( bookmark.Side )?.FindResource( bookmark.Path ) is not { IsText: true } ||
            BookBookmarks.Locate( bookmark, Session.Open( bookmark.Side, bookmark.Path ).Draft ) is not { } range )
        {
            GlobalStatus.Text = UiText.Format( UiText.BookmarkTargetMissing, bookmark.Label, bookmark.Path );
            return;
        }

        if ( range.Offset != bookmark.Offset )
        {
            ChangeBookmarks( () => State.Bookmarks[ State.Bookmarks.FindIndex( item => item.Id == bookmark.Id ) ] = bookmark with
            {
                Offset = range.Offset
            }, bookmark.Id );
        }

        await OpenExplorerLocationAsync( new DocumentLocation( bookmark.Side, bookmark.Path )
        {
            SourceOffset = range.Offset
        } );
        if ( !ContentUsesCode )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }

        if ( Views[ bookmark.Side ].Editors.TryGetValue( bookmark.Path, out var editor ) )
        {
            new SourceSelection( range.Offset, range.Offset + range.Length ).Restore( editor, true );
        }
    }

    private void ChangeBookmarks( Action change, string? select = null )
    {
        change();
        Session.Touch();
        _bookmarksPanel?.Show( State.Bookmarks, select );
        UpdateContentCommands();
    }
}
