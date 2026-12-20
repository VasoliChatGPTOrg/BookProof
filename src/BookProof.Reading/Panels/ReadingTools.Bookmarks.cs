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

    /// <summary>Shows how far the active reading position is through its book, measured in the book's own documents.</summary>
    private void ShowReadingProgress()
    {
        if ( _bookmarksPanel is null )
            return;
        var progress = ReadingPlace() is { } place ? ActiveBookmarks?.Progress( place.Buffer.Side, place.Buffer.Path, place.Offset ) : null;
        _bookmarksPanel.ShowProgress( progress is { } fraction
            ? ControlsText.Format( ReadingText.ReadingProgressStatus, ReadingProgress.Percent( fraction ), ActiveBuffer!.Path )
            : ReadingText.ReadingProgressUnknown );
    }

    /// <summary>The active resource and the source offset being read in it, or null while there is no caret or position to read.</summary>
    public ( SourceBuffer Buffer, int Offset )? ReadingPlace()
    {
        // A source editor that is still being built has no caret to measure from.
        if ( !HasReadingPosition() || host.UsesCode && !host.HasEditor( ActiveBuffer! ) )
            return null;
        var input = host.Peek();
        return ( input.Buffer, input.Active );
    }

    private bool HasReadingPosition()
    {
        if ( ActiveBuffer is not { } buffer )
            return false;
        var view = State.ViewFor( buffer.Side, buffer.Path );
        return host.UsesCode || view.Selection is not null || view.Position is not null;
    }

    /// <summary>Bookmarks the selection, or the caret, of the active resource without changing its source or selection.</summary>
    private void AddBookmark()
    {
        var input = host.Peek();
        if ( ActiveBookmarks?.Add( input.Buffer, input.Text, input.Anchor, input.Active ) is not { } bookmark )
            return;
        RefreshBookmarks( bookmark.Id );
        host.ShowStatus( ControlsText.Format( ReadingText.BookmarkAdded, bookmark.Label ) );
    }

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
