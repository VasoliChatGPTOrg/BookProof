using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Dialogs;

namespace Vipl.BookProof.Shell;

/// <summary>What the pending draft commands need from the workspace (#581).</summary>
public interface IPendingDraftHost
{
    EditingSession Session { get; }
    bool Closed { get; }

    bool CommandRefused( string id );

    /// <summary>Lists the drafts so that the user can apply them all or open one.</summary>
    Task<PendingDraftChoice?> PendingDraftsAsync( PendingChanges changes, string? activePath );

    Task<T> ShowAsync<T>( DialogView view );

    /// <summary>Opens the draft in Code, at its problem when it has one.</summary>
    Task OpenDraftAsync( SourceBuffer draft );

    Task RefreshAfterDraftEditAsync();

    Task RefreshAfterStructureChangeAsync();

    void Report( string message );
}

/// <summary>Applies all or some of the pending drafts, or opens the one the user chooses.</summary>
public sealed class PendingDraftActions( IPendingDraftHost host )
{
    public async Task ApplyAllAsync()
    {
        await host.Session.ApplyDraftsAsync();
        await host.RefreshAfterStructureChangeAsync();
    }

    /// <summary>Applies the drafts chosen from the list; <paramref name="current"/> rechecks the list once it closes.</summary>
    public async Task ApplySelectedAsync( string activePath, Func<bool> current, CancellationToken ct )
    {
        var session = host.Session;
        PendingDraftsDialog dialog = new( session.CaptureChanges(), activePath, selectSubset: true );
        if ( await host.ShowAsync<PendingDraftChoice?>( dialog ) is not { SelectedPaths: { Count: > 0 } selected } )
            return;
        if ( !current() || host.CommandRefused( DraftCommands.Selected ) )
        {
            host.Report( ShellText.PendingDraftListChanged );
            return;
        }
        await session.ApplySelectedDraftsAsync( selected, ct );
        await host.RefreshAfterDraftEditAsync();
    }

    public async Task ReviewAsync()
    {
        if ( host.CommandRefused( DraftCommands.Pending ) )
            return;
        var session = host.Session;
        var version = session.ChangeVersion;
        if ( await host.PendingDraftsAsync( session.CaptureChanges(), session.Workspace.ActivePath ) is not { } choice )
            return;
        if ( host.Closed || !ReferenceEquals( host.Session, session ) || version != session.ChangeVersion )
        {
            host.Report( ShellText.PendingDraftListChanged );
            return;
        }
        if ( choice.Action == PendingDraftAction.ApplyAll )
        {
            if ( !host.CommandRefused( DraftCommands.Apply ) )
            {
                await ApplyAllAsync();
            }
        }
        else if ( choice.Path is { } path && session.FindBuffer( BookSide.Revision, path ) is { Modified: true } draft )
        {
            await host.OpenDraftAsync( draft );
        }
    }
}
