using System.Runtime.CompilerServices;

namespace Vipl.BookProof.Reading;

/// <summary>
/// Project bookmarks: each names a resource range by a stable ID and finds its text again after edits. The bookmarks tool is a
/// dock of its own, so showing or hiding it leaves Contents and the reading position as they are.
/// </summary>
public sealed partial class ReadingTools( IReadingToolsHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private SourceBuffer? ActiveBuffer => host.ActiveBuffer;

    private BookmarksPanel? _bookmarksPanel;

    private BookmarkSession? ActiveBookmarks => host.Scope?.Find<BookmarkSession>();

    public BookBookmark? SelectedBookmark => _bookmarksPanel?.Selected;

    internal Control BookmarksPanelContent()
    {
        _bookmarksPanel = new( host.Names,
            () => host.StartCommand( BookmarkCommands.Go ),
            host.UpdateContentCommands,
            host.Command( "bookmark-go", ReadingText.RibbonGoToBookmark, "next" ),
            host.Command( "bookmark-add", ReadingText.RibbonAddBookmark, "plus" ),
            host.Command( "bookmark-rename", ReadingText.RenameBookmark, "edit" ),
            host.Command( "bookmark-remove", ReadingText.RibbonRemoveBookmark, "trash" ) );
        ShowBookmarks();
        return _bookmarksPanel.Content;
    }

    internal void ShowBookmarks( string? select = null )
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
            BookmarkState.Missing => ReadingText.BookmarkMissing,
            BookmarkState.Ambiguous => ReadingText.BookmarkAmbiguous,
            _ when bookmarks.Progress( bookmark.Side, bookmark.Path, place.Offset ) is { } fraction =>
                ControlsText.Format( ReadingText.ProgressPercent, ReadingProgress.Percent( fraction ) ),
            BookmarkState.Moved => ReadingText.BookmarkMoved,
            _ => null
        };
        var path = bookmark.Book is { } book && Session.BookFor( bookmark.Side )?.Name is { } open && open != book
            ? ControlsText.Format( ReadingText.BookmarkFromBook, bookmark.Path, book )
            : bookmark.Path;
        return detail is null ? ControlsText.Format( ReadingText.BookmarkListEntry, bookmark.Label, path ) : ControlsText.Format( ReadingText.BookmarkListDetail, bookmark.Label, path, detail );
    }

    /// <summary>Shows how far the place that is being read is through its book.</summary>
    public void ShowReadingProgress() => _bookmarksPanel?.ShowProgress( Progress() is { } progress
        ? ControlsText.Format( ReadingText.ReadingProgressStatus, progress.Percent, progress.Path )
        : ReadingText.ReadingProgressUnknown );

    /// <summary>
    /// How far the reader is through the book, measured in the book's own documents, and the document of that place (#437). The page cannot go beyond the last lines of the book, so there the
    /// whole of it is read.
    /// </summary>
    public ( int Percent, string Path )? Progress() =>
        host.Place is { } place && ActiveBookmarks?.Progress( place.Buffer.Side, place.Buffer.Path, place.Offset ) is { } fraction
            ? ( ReadingProgress.Percent( host.ShowsEnd ? 1 : fraction ), place.Buffer.Path )
            : null;

    /// <summary>
    /// Bookmarks the text that is selected on the screen, or the caret of an editor there, without changing the source or the selection. Without one the bookmark keeps the place that is being
    /// read, as a mark in a printed book keeps its page (#414).
    /// </summary>
    private void AddBookmark()
    {
        if ( ( Marked() ?? Read() ) is not { } input || ActiveBookmarks?.Add( input.Buffer, input.Text, input.Anchor, input.Active ) is not { } bookmark )
            return;
        RefreshBookmarks( bookmark.Id );
        host.ShowStatus( ControlsText.Format( ReadingText.BookmarkAdded, bookmark.Label ) );
    }

    private ReadingSelection? Marked()
    {
        // A source editor that is still being built has no selection to read.
        if ( ActiveBuffer is not { } buffer || !( host.UsesCode ? host.HasEditor( buffer ) : State.ViewFor( buffer.Side, buffer.Path ).Selection is not null ) )
            return null;
        var marked = host.Peek();
        return host.Shows( marked ) ? marked : null;
    }

    private ReadingSelection? Read() => host.Place is { } place ? new( place.Buffer, place.Buffer.Draft, place.Offset, place.Offset ) : null;

    private void RemoveSelectedBookmark()
    {
        if ( SelectedBookmark is not { } bookmark || ActiveBookmarks?.Remove( bookmark ) != true )
            return;
        RefreshBookmarks();
        host.ShowStatus( ControlsText.Format( ReadingText.BookmarkRemoved, bookmark.Label ) );
    }

    private async Task RenameSelectedBookmarkAsync()
    {
        if ( ActiveBookmarks is not { } bookmarks || SelectedBookmark is not { } selected )
            return;
        if ( await bookmarks.RenameAsync( selected, host.RenameAsync ) is not { } renamed )
            return;
        RefreshBookmarks( renamed.Id );
        host.ShowStatus( ControlsText.Format( ReadingText.BookmarkRenamed, renamed.Label ) );
    }

    private async Task GoToSelectedBookmarkAsync()
    {
        if ( SelectedBookmark is not { } bookmark || ActiveBookmarks?.Locate( bookmark ) is not { } target )
            return;
        var range = target.Place;
        switch ( range.State )
        {
            case BookmarkState.Missing:
                host.ShowStatus( ControlsText.Format( ReadingText.BookmarkTargetMissing, bookmark.Label, bookmark.Path ) );
                return;
            case BookmarkState.Moved:
                RefreshBookmarks( bookmark.Id );
                break;
            case BookmarkState.Exact:
            case BookmarkState.Ambiguous:
                break;
            default:
                throw new SwitchExpressionException( range.State );
        }

        var location = new DocumentLocation( bookmark.Side, bookmark.Path )
        {
            SourceOffset = range.Offset
        };
        if ( target.IsCurrent() && await host.RevealSourceRangeAsync( location, range.Length, target.IsCurrent ) && range.State == BookmarkState.Ambiguous )
        {
            host.ShowStatus( ControlsText.Format( ReadingText.BookmarkAmbiguousTarget, bookmark.Label, bookmark.Path ) );
        }
    }

    private void RefreshBookmarks( string? select = null )
    {
        ShowBookmarks( select );
        host.UpdateContentCommands();
    }
}
