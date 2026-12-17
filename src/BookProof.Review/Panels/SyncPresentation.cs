using Vipl.BookProof.Synchronization;

namespace Vipl.BookProof.Review;

/// <summary>Only manual synchronization replaces the last command's status. Automatic alignment updates the menu detail.</summary>
public sealed class SyncPresentation( Func<SynchronizationSession?> current, Action cancel, Action refresh,
    Action refreshCompanion, Action stopScrolling, Action<string> report )
{
    public string? Detail { get; private set; }

    public void Clear() => Detail = null;

    public void ShowResult( string message, bool manual )
    {
        Detail = message;
        if ( manual )
        {
            report( message );
        }
        refresh();
    }

    public void SelectMode( SynchronizationMode mode )
    {
        cancel();
        current()?.SelectMode( mode );
        Detail = mode == SynchronizationMode.Locked ? ReviewText.SyncAutomaticNavigation : ReviewText.SyncIndependentPositions;
        refresh();
        report( ControlsText.Format( ReviewText.Sync2, SyncControls.SyncModeCaption( mode ), Detail ) );
    }

    public void SelectGroup( SyncPanes group, Func<SyncPanes, string> caption )
    {
        cancel();
        current()?.SelectGroup( group );
        refresh();
        refreshCompanion();
        report( ControlsText.Format( ReviewText.SyncGroupExcludedPanesRemainIndependent, caption( group ) ) );
    }

    public void ToggleSmoothing( WorkspaceState state )
    {
        current()?.ToggleSmoothing();
        if ( !state.SmoothSync )
        {
            stopScrolling();
        }
        refresh();
        report( state.SmoothSync ? ReviewText.SmoothSyncOn : ReviewText.SmoothSyncOff );
    }
}
