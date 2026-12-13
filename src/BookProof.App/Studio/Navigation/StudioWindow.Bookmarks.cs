namespace Vipl.BookProof.App;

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
        _bookmarksPanel.Show( State.Bookmarks, BookmarkDetail, select );
        ShowReadingProgress();
    }

    /// <summary>The current text of a bookmark's resource without opening it: a draft when there is one, otherwise the book's own.</summary>
    private string? BookmarkSource( BookBookmark bookmark ) => CurrentResourceText( bookmark.Side, bookmark.Path );

    /// <summary>The current text of a resource without opening it: a draft when there is one, otherwise the book's own; null when gone.</summary>
    private string? CurrentResourceText( BookSide side, string path )
    {
        if ( Session.FindBuffer( side, path ) is { } buffer )
            return buffer.Draft;
        var book = Session.BookFor( side );
        if ( book?.FindDocument( path ) is { } document )
            return document.OriginalHtml;
        return book?.FindResource( path ) is { IsText: true } ? Session.Open( side, path ).Draft : null;
    }

    /// <summary>Each document of the reading order with its current length: the draft's while one is open.</summary>
    private ( string Path, int Length )[] ReadingOrder( BookSide side ) =>
    [
        .. ( Session.BookFor( side )?.Documents ?? [] ).Select( document => ( document.Path, Session.FindBuffer( side, document.Path )?.Draft.Length ?? document.OriginalHtml.Length ) )
    ];

    /// <summary>
    /// A bookmark's row: its name and resource, then how far through the book it is or why it cannot be placed, and the
    /// book it was placed in when that is not the open one.
    /// </summary>
    private string BookmarkDetail( BookBookmark bookmark )
    {
        var place = BookBookmarks.Resolve( bookmark, BookmarkSource( bookmark ) );
        var detail = place.State switch
        {
            BookmarkState.Missing => UiText.BookmarkMissing,
            BookmarkState.Ambiguous => UiText.BookmarkAmbiguous,
            _ when ReadingProgress.Fraction( ReadingOrder( bookmark.Side ), bookmark.Path, place.Offset ) is { } fraction =>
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
        var progress = ReadingPlace() is { } place ? ReadingProgress.Fraction( ReadingOrder( place.Buffer.Side ), place.Buffer.Path, place.Offset ) : null;
        _bookmarksPanel.ShowProgress( progress is { } fraction
            ? UiText.Format( UiText.ReadingProgressStatus, ReadingProgress.Percent( fraction ), ActiveBuffer!.Path )
            : UiText.ReadingProgressUnknown );
    }

    /// <summary>The active resource and the source offset being read in it, or null while there is no caret or position to read.</summary>
    private ( SourceBuffer Buffer, int Offset )? ReadingPlace()
    {
        // A source editor that is still being built has no caret to measure from.
        if ( BookmarkSourceUnavailable() is not null || ContentUsesCode && !Views[ ActiveBuffer!.Side ].Editors.ContainsKey( ActiveBuffer.Path ) )
            return null;
        var input = PeekContentSelection();
        return ( input.Source.Buffer, input.Range.Active );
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
        var bookmark = BookBookmarks.Create( buffer.Side, buffer.Path, input.Source.Text, input.Range.Anchor, input.Range.Active, book: Session.BookFor( buffer.Side )?.Name );
        ChangeBookmarks( () => State.Bookmarks.Add( bookmark ), bookmark.Id );
        GlobalStatus.Text = UiText.Format( UiText.BookmarkAdded, bookmark.Label );
    }

    private void RemoveSelectedBookmark()
    {
        var bookmark = SelectedBookmark!;
        ChangeBookmarks( () => State.Bookmarks.RemoveAll( item => item.Id == bookmark.Id ) );
        GlobalStatus.Text = UiText.Format( UiText.BookmarkRemoved, bookmark.Label );
    }

    /// <summary>Names the selected bookmark; its place, text and identity stay as they are.</summary>
    private async Task RenameSelectedBookmarkAsync()
    {
        var bookmark = SelectedBookmark!;
        if ( await Dialogs.BookmarkNameAsync( this, bookmark ) is not { } name || _closed || !State.Bookmarks.Contains( bookmark ) )
            return;
        if ( !BookBookmarks.Relabel( State.Bookmarks, bookmark.Id, name ) )
            return;
        ChangeBookmarks( () =>
        {
        }, bookmark.Id );
        GlobalStatus.Text = UiText.Format( UiText.BookmarkRenamed, State.Bookmarks.First( item => item.Id == bookmark.Id ).Label );
    }

    /// <summary>
    /// Opens the bookmarked resource and selects the bookmarked range where its text is now. A lost text is reported, and
    /// among several matching places the nearest is selected without rewriting the bookmark.
    /// </summary>
    private async Task GoToSelectedBookmarkAsync()
    {
        var bookmark = SelectedBookmark!;
        var range = Session.BookFor( bookmark.Side )?.FindResource( bookmark.Path ) is { IsText: true }
            ? BookBookmarks.Resolve( bookmark, Session.Open( bookmark.Side, bookmark.Path ).Draft )
            : new( BookmarkState.Missing, 0, 0 );
        switch ( range.State )
        {
            case BookmarkState.Missing:
                GlobalStatus.Text = UiText.Format( UiText.BookmarkTargetMissing, bookmark.Label, bookmark.Path );
                return;
            case BookmarkState.Moved:
                ChangeBookmarks( () => State.Bookmarks[ State.Bookmarks.FindIndex( item => item.Id == bookmark.Id ) ] = bookmark with
                {
                    Offset = range.Offset
                }, bookmark.Id );
                break;
            case BookmarkState.Exact:
            case BookmarkState.Ambiguous:
            default:
                break;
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
        if ( range.State == BookmarkState.Ambiguous )
        {
            GlobalStatus.Text = UiText.Format( UiText.BookmarkAmbiguousTarget, bookmark.Label, bookmark.Path );
        }
    }

    private void ChangeBookmarks( Action change, string? select = null )
    {
        change();
        Session.Touch();
        ShowBookmarks( select );
        UpdateContentCommands();
    }
}
