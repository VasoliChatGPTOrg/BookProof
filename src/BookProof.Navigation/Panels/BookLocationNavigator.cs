using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.Navigation;

/// <summary>What the navigator does with a place once its document is open: it shows a place of interest, goes where the reader wants to read or brings back a viewport.</summary>
public sealed record PlaceActions( Action<DocumentLocation, SourceBuffer> Reveal, Action<DocumentLocation, SourceBuffer> Go, Action<ReadingPosition> Return );

/// <summary>Resolves document, outline and reading targets for the resource tree, contents, history and search.</summary>
public sealed class BookLocationNavigator(
    Func<EditingSession?> current,
    Action refreshOutline,
    Action capture,
    Action<BookSide, string> activate,
    Func<SourceBuffer, int, DocumentLocation> sourceLocation,
    Func<Task> refresh,
    PlaceActions place )
{
    private long _request;

    /// <summary>Opens a place, and tells whether the view shows it then. A newer request, another book and an edit of the document end an earlier one.</summary>
    /// <param name="selected">A document, a place in it, a heading of the outline or the viewport that a reader left.</param>
    /// <param name="mayRestore">Whether the request still holds when the document is open.</param>
    /// <param name="goes">Whether the reader goes there to read (#414), so that the place, or the beginning of a chapter, stands at the top of the view.</param>
    public async Task<bool> OpenAsync( object? selected, Func<bool>? mayRestore = null, bool goes = false )
    {
        var viewport = selected as ReadingPosition;
        var location = selected switch
        {
            DocumentLocation direct => direct,
            ExplorerHeading heading => heading.Location,
            _ => viewport?.Location
        };
        if ( location is null || current() is not { } session )
            return false;
        var request = ++ _request;
        var state = session.Workspace;
        var buffer = session.Open( location.Side, location.Path );
        var view = state.ViewFor( location.Side, location.Path );
        if ( selected is ExplorerHeading landmark )
        {
            if ( buffer.Error is not null && view.Editor is EditorView.Code or EditorView.Split )
            {
                throw new BookOperationRefusedException( NavigationText.FixOrDiscardTheInvalidSourceDraftBeforeNavigating );
            }

            if ( buffer.Revision != landmark.Revision )
            {
                var matches = SourceOutline.Read( buffer.ValidPreview ).Where( m => location.ElementId is not null ? m.Id == location.ElementId : m.Label == landmark.Label ).ToArray();
                if ( matches.Length != 1 )
                {
                    refreshOutline();
                    throw new BookOperationRefusedException( NavigationText.ThisHeadingChangedOrIsAmbiguousInTheCurrent );
                }
                location = location with
                {
                    ElementId = matches[ 0 ].Id,
                    SourceOffset = matches[ 0 ].Offset
                };
            }
        }
        var revision = buffer.Revision;
        capture();
        if ( !Current() )
            return false;
        activate( location.Side, location.Path );
        // The pane goes there, so the reader works in it again (#623).
        state.WorkIn( null );
        if ( !Current() )
            return false;
        if ( viewport is null && location.SourceOffset is { } offset )
        {
            var target = sourceLocation( buffer, offset );
            view.Position = target;
            view.Selection = new( target, target );
            view.SelectionStart = view.SelectionEnd = offset;
        }
        await refresh();
        if ( !Current() || state.ActiveSide != location.Side || state.ActivePath != location.Path || mayRestore?.Invoke() == false )
            return false;
        if ( viewport is not null )
        {
            place.Return( viewport );
        }
        else if ( goes )
        {
            place.Go( location, buffer );
        }
        else if ( location.SourceOffset is not null || location.ElementId is not null )
        {
            place.Reveal( location, buffer );
        }
        else if ( session.BookFor( location.Side ) is { } book && state.ScopeFor( location.Side, book ) == BookViewScope.EntireEpub && book.FindDocument( location.Path ) is not null )
        {
            // The whole book does not scroll to a chapter that only became the active one.
            place.Return( view.Reading ?? new( location with
            {
                BlockIndex = 0
            } ) );
        }

        return true;

        bool Current() => request == _request && ReferenceEquals( current(), session ) && buffer.Revision == revision &&
            ReferenceEquals( session.FindBuffer( location.Side, location.Path ), buffer );
    }
}
