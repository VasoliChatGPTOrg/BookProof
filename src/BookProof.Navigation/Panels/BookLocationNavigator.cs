using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.Navigation;

/// <summary>Resolves document and outline targets for the resource tree, contents history and search.</summary>
public sealed class BookLocationNavigator(
    Func<EditingSession?> current,
    Action refreshOutline,
    Action capture,
    Action<BookSide, string> activate,
    Func<SourceBuffer, int, DocumentLocation> sourceLocation,
    Func<Task> refresh,
    Action<DocumentLocation, SourceBuffer> reveal )
{
    private long _request;

    public async Task OpenAsync( object? selected, Func<bool>? mayRestore = null )
    {
        var location = selected switch
        {
            DocumentLocation direct => direct,
            ExplorerHeading heading => heading.Location,
            _ => null
        };
        if ( location is null || current() is not { } session )
            return;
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
            return;
        activate( location.Side, location.Path );
        if ( !Current() )
            return;
        if ( location.SourceOffset is { } offset )
        {
            var target = sourceLocation( buffer, offset );
            view.Position = target;
            view.Selection = new( target, target );
            view.SelectionStart = view.SelectionEnd = offset;
        }
        await refresh();
        if ( ( location.SourceOffset is not null || location.ElementId is not null ) && Current() &&
             state.ActiveSide == location.Side && state.ActivePath == location.Path && mayRestore?.Invoke() != false )
        {
            reveal( location, buffer );
        }
        return;

        bool Current() => request == _request && ReferenceEquals( current(), session ) && buffer.Revision == revision &&
            ReferenceEquals( session.FindBuffer( location.Side, location.Path ), buffer );
    }
}
