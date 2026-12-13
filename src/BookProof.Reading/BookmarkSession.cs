using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Reading;

/// <summary>The resolved range stays usable only while this view owns its exact bookmark and book.</summary>
public sealed record BookmarkTarget( BookmarkPlace Place, Func<bool> IsCurrent );

/// <summary>Each view manages its bookmark operations against the shared project, including read-only originals.</summary>
public sealed class BookmarkSession : ISessionParticipant<EditingSession>
{
    private readonly Dictionary<BookSide, ( string Path, int Length )[]> _orders = [];
    private EditingSession? _session;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged() => _orders.Clear();

    public void Dispose()
    {
        _session = null;
        _orders.Clear();
    }

    /// <summary>Reuse the current spine lengths across all rows and caret updates until the next edit.</summary>
    public double? Progress( BookSide side, string path, int offset )
    {
        if ( _session is not { } session || session.BookFor( side ) is not { } book )
            return null;
        return ReadingProgress.Fraction( Order( session, book, side ), path, offset );
    }

    private ( string Path, int Length )[] Order( EditingSession session, Book book, BookSide side )
    {
        if ( _orders.TryGetValue( side, out var order ) )
            return order;
        order = [ .. book.Documents.Select( document => ( document.Path, Length( document.Path, document.OriginalHtml ) ) ) ];
        _orders.Add( side, order );
        return order;

        int Length( string path, string source ) => session.FindBuffer( side, path )?.Draft.Length ?? source.Length;
    }

    /// <summary>Use the open draft or read the document without opening a source editor.</summary>
    public static string? ResourceText( EditingSession session, BookSide side, string path )
    {
        if ( session.FindBuffer( side, path ) is { } buffer )
            return buffer.Draft;
        var book = session.BookFor( side );
        if ( book?.FindDocument( path ) is { } document )
            return document.OriginalHtml;
        return book?.FindResource( path ) is { IsText: true } ? session.Open( side, path ).Draft : null;
    }

    public BookmarkPlace Describe( BookBookmark bookmark ) =>
        BookBookmarks.Resolve( bookmark, _session is { } session ? ResourceText( session, bookmark.Side, bookmark.Path ) : null );

    public BookBookmark? Add( SourceBuffer buffer, string text, int anchor, int active )
    {
        if ( _session is not { } session || !ReferenceEquals( buffer, session.FindBuffer( buffer.Side, buffer.Path ) ) )
            return null;
        var bookmark = BookBookmarks.Create( buffer.Side, buffer.Path, text, anchor, active, book: session.BookFor( buffer.Side )?.Name );
        session.Workspace.Bookmarks.Add( bookmark );
        session.Touch();
        return Owns( bookmark ) ? bookmark : null;
    }

    public bool Remove( BookBookmark bookmark )
    {
        if ( _session is not { } session || !Owns( bookmark ) )
            return false;
        session.Workspace.Bookmarks.Remove( bookmark );
        session.Touch();
        return _session is not null;
    }

    /// <summary>A dialog can outlive its view, its book or an edit in another view of this project.</summary>
    public async Task<BookBookmark?> RenameAsync( BookBookmark bookmark, Func<BookBookmark, Task<string?>> prompt )
    {
        if ( _session is not { } session || !Owns( bookmark ) )
            return null;
        var book = session.BookFor( bookmark.Side );
        var label = await prompt( bookmark );
        if ( label is null || !ReferenceEquals( book, session.BookFor( bookmark.Side ) ) )
            return null;
        var index = IndexOf( bookmark );
        if ( index < 0 )
            return null;

        // Normalize on a working copy so an unchanged label preserves row identity in every window.
        List<BookBookmark> candidate = [ bookmark ];
        if ( !BookBookmarks.Relabel( candidate, bookmark.Id, label ) )
            return null;
        var renamed = candidate[ 0 ];
        session.Workspace.Bookmarks[ index ] = renamed;
        session.Touch();
        return Owns( renamed ) ? renamed : null;
    }

    /// <summary>Only a unique relocation updates the project. An ambiguous match can still be previewed.</summary>
    public BookmarkTarget? Locate( BookBookmark bookmark )
    {
        var index = IndexOf( bookmark );
        if ( _session is not { } session || index < 0 )
            return null;
        var book = session.BookFor( bookmark.Side );
        var source = book?.FindResource( bookmark.Path ) is { IsText: true } ? session.Open( bookmark.Side, bookmark.Path ).Draft : null;
        var place = BookBookmarks.Resolve( bookmark, source );
        if ( place.State != BookmarkState.Moved )
            return new( place, Current );
        bookmark = bookmark with
        {
            Offset = place.Offset
        };
        session.Workspace.Bookmarks[ index ] = bookmark;
        session.Touch();
        return Current() ? new( place, Current ) : null;

        bool Current() => Owns( bookmark ) && ReferenceEquals( book, session.BookFor( bookmark.Side ) );
    }

    internal bool Owns( BookBookmark bookmark ) => IndexOf( bookmark ) >= 0;

    private int IndexOf( BookBookmark bookmark ) =>
        _session?.Workspace.Bookmarks.FindIndex( item => ReferenceEquals( item, bookmark ) ) ?? - 1;
}
