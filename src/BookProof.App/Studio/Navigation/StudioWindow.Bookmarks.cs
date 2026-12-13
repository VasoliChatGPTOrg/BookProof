using Vipl.BookProof.Reading;

namespace Vipl.BookProof.App;

/// <summary>
/// Project bookmarks: each names a resource range by a stable ID and finds its text again after edits. The bookmarks tool is a
/// dock of its own, so showing or hiding it leaves Contents and the reading position as they are.
/// </summary>
public sealed partial class StudioWindow
{
    private BookmarksPanel? _bookmarksPanel;

    private BookmarkSession? ActiveBookmarks => _sessionScope?.Find<BookmarkSession>();

    internal BookBookmark? SelectedBookmark => _bookmarksPanel?.Selected;

    private void RegisterBookmarkCommands()
    {
        RegisterAnnotationCommands();
        _commandRouter.RegisterContentGroup( RegisterReadingRibbonCommands );
        RegisterCleanReading();
        _commandRouter.Register( "bookmark-add", AddBookmark, BookmarkSourceUnavailable );
        _commandRouter.Register( "bookmark-remove", RemoveSelectedBookmark, SelectedBookmarkUnavailable );
        _commandRouter.Register( "bookmark-go", GoToSelectedBookmarkAsync, SelectedBookmarkUnavailable );
        _commandRouter.Register( "bookmark-rename", RenameSelectedBookmarkAsync, SelectedBookmarkUnavailable );
    }

    private Control BookmarksPanelContent()
    {
        _bookmarksPanel = new( _names,
            () => Events.Start( () => ExecuteCommandAsync( "bookmark-go" ) ),
            UpdateContentCommands,
            Cmd( "bookmark-go", UiText.RibbonGoToBookmark, "next" ),
            Cmd( "bookmark-add", UiText.RibbonAddBookmark, "plus" ),
            Cmd( "bookmark-rename", UiText.RenameBookmark, "edit" ),
            Cmd( "bookmark-remove", UiText.RibbonRemoveBookmark, "trash" ) );
        ShowBookmarks();
        return _bookmarksPanel.Content;
    }

    private void ShowBookmarks( string? select = null )
    {
        if ( _bookmarksPanel is null )
            return;
        _bookmarksPanel.Show( ActiveBookmarks is null ? [] : State.Bookmarks, BookmarkDetail, select );
        ShowReadingProgress();
    }

    private string? CurrentResourceText( BookSide side, string path ) => BookmarkSession.ResourceText( Session, side, path );

    /// <summary>
    /// A bookmark's row: its name and resource, then how far through the book it is or why it cannot be placed, and the
    /// book it was placed in when that is not the open one.
    /// </summary>
    private string BookmarkDetail( BookBookmark bookmark )
    {
        if ( ActiveBookmarks is not { } bookmarks )
            return bookmark.Label;
        var place = bookmarks.Describe( bookmark );
        var detail = place.State switch
        {
            BookmarkState.Missing => UiText.BookmarkMissing,
            BookmarkState.Ambiguous => UiText.BookmarkAmbiguous,
            _ when bookmarks.Progress( bookmark.Side, bookmark.Path, place.Offset ) is { } fraction =>
                UiText.Format( UiText.ProgressPercent, ReadingProgress.Percent( fraction ) ),
            BookmarkState.Moved => UiText.BookmarkMoved,
            _ => null
        };
        var path = bookmark.Book is { } book && Session.BookFor( bookmark.Side )?.Name is { } open && open != book
            ? UiText.Format( UiText.BookmarkFromBook, bookmark.Path, book )
            : bookmark.Path;
        return detail is null ? UiText.Format( UiText.BookmarkListEntry, bookmark.Label, path ) : UiText.Format( UiText.BookmarkListDetail, bookmark.Label, path, detail );
    }

    /// <summary>Shows how far the active reading position is through its book, measured in the book's own documents.</summary>
    private void ShowReadingProgress()
    {
        if ( _bookmarksPanel is null )
            return;
        var progress = ReadingPlace() is { } place ? ActiveBookmarks?.Progress( place.Buffer.Side, place.Buffer.Path, place.Offset ) : null;
        _bookmarksPanel.ShowProgress( progress is { } fraction
            ? UiText.Format( UiText.ReadingProgressStatus, ReadingProgress.Percent( fraction ), ActiveBuffer!.Path )
            : UiText.ReadingProgressUnknown );
    }

    /// <summary>The active resource and the source offset being read in it, or null while there is no caret or position to read.</summary>
    private ( SourceBuffer Buffer, int Offset )? ReadingPlace()
    {
        // A source editor that is still being built has no caret to measure from.
        if ( ReadingSourceUnavailable() is not null || ContentUsesCode && !Views[ ActiveBuffer!.Side ].Editors.ContainsKey( ActiveBuffer.Path ) )
            return null;
        var input = PeekContentSelection();
        return ( input.Source.Buffer, input.Range.Active );
    }

    private string? BookmarkSourceUnavailable() => ActiveBookmarks is null ? UiText.WorkspaceNotIncluded : ReadingSourceUnavailable();

    private string? ReadingSourceUnavailable()
    {
        if ( ActiveBuffer is not { } buffer )
            return UiText.OpenATextResourceToAddABookmark;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        return ContentUsesCode || view.Selection is not null || view.Position is not null ? null : UiText.OpenATextResourceToAddABookmark;
    }

    private string? SelectedBookmarkUnavailable() => ActiveBookmarks is null ? UiText.WorkspaceNotIncluded
        : SelectedBookmark is null ? UiText.SelectABookmark : null;

    /// <summary>Bookmarks the selection, or the caret, of the active resource without changing its source or selection.</summary>
    private void AddBookmark()
    {
        var input = PeekContentSelection();
        if ( ActiveBookmarks?.Add( input.Source.Buffer, input.Source.Text, input.Range.Anchor, input.Range.Active ) is not { } bookmark )
            return;
        RefreshBookmarks( bookmark.Id );
        GlobalStatus.Text = UiText.Format( UiText.BookmarkAdded, bookmark.Label );
    }

    private void RemoveSelectedBookmark()
    {
        if ( SelectedBookmark is not { } bookmark || ActiveBookmarks?.Remove( bookmark ) != true )
            return;
        RefreshBookmarks();
        GlobalStatus.Text = UiText.Format( UiText.BookmarkRemoved, bookmark.Label );
    }

    private async Task RenameSelectedBookmarkAsync()
    {
        if ( ActiveBookmarks is not { } bookmarks || SelectedBookmark is not { } selected )
            return;
        if ( await bookmarks.RenameAsync( selected, bookmark => Dialogs.BookmarkNameAsync( this, bookmark ) ) is not { } renamed )
            return;
        RefreshBookmarks( renamed.Id );
        GlobalStatus.Text = UiText.Format( UiText.BookmarkRenamed, renamed.Label );
    }

    private async Task GoToSelectedBookmarkAsync()
    {
        if ( SelectedBookmark is not { } bookmark || ActiveBookmarks?.Locate( bookmark ) is not { } target )
            return;
        var range = target.Place;
        if ( range.State == BookmarkState.Missing )
        {
            GlobalStatus.Text = UiText.Format( UiText.BookmarkTargetMissing, bookmark.Label, bookmark.Path );
            return;
        }
        if ( range.State == BookmarkState.Moved )
        {
            RefreshBookmarks( bookmark.Id );
        }

        var location = new DocumentLocation( bookmark.Side, bookmark.Path )
        {
            SourceOffset = range.Offset
        };
        if ( target.IsCurrent() && await RevealSourceRangeAsync( location, range.Length, target.IsCurrent ) && range.State == BookmarkState.Ambiguous )
        {
            GlobalStatus.Text = UiText.Format( UiText.BookmarkAmbiguousTarget, bookmark.Label, bookmark.Path );
        }
    }

    private void RefreshBookmarks( string? select = null )
    {
        ShowBookmarks( select );
        UpdateContentCommands();
    }
}
