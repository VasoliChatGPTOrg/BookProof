using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Synchronization;

/// <summary>Changes synchronization preferences together with their legacy equivalents, without moving any pane.</summary>
public sealed class SynchronizationSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;

    private WorkspaceState? Preferences => _session?.Workspace;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // The visible and active panes come from the view on each request.
    }

    public void Dispose() => _session = null;

    public void SelectGroup( SyncPanes group )
    {
        if ( Preferences is not { } state )
            return;
        state.SyncGroup = group;
        state.FollowPdf = group.HasFlag( SyncPanes.Pdf );
    }

    public void SelectMode( SynchronizationMode mode )
    {
        if ( Preferences is not { } state )
            return;
        state.SyncMode = mode;
        state.SyncScrolling = mode == SynchronizationMode.Locked;
    }

    public void ToggleSmoothing()
    {
        if ( Preferences is { } state )
        {
            state.SmoothSync = !state.SmoothSync;
        }
    }

    public string? Unavailable( SyncPanes active, SyncPanes visible, Func<string, string> text )
    {
        if ( _session is not { } session )
            return text( "ShowAndLoadAtLeastTwoSelectedSourcesTo" );

        var available = session.Workspace.EffectiveSyncGroup & visible;
        if ( !available.HasFlag( active ) )
            return text( "TheActivePaneIsOutsideTheVisibleSynchronizationGroup" );
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            if ( available.HasFlag( SyncPlanner.PaneFor( side ) ) && session.BookFor( side ) is { } book &&
                session.Workspace.PeekResourceFor( side, book ) is null )
                return text( "OpenADocumentInEachSelectedBookSourceBefore" );
        }

        return ( available & ~ active ) == 0 ? text( "ShowAndLoadAtLeastTwoSelectedSourcesTo" ) : null;
    }
}
