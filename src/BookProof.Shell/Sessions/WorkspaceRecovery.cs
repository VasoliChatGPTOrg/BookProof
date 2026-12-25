using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Dialogs;

namespace Vipl.BookProof.Shell;

/// <summary>Applies the drafts after the host opens the committed project, keeping the recovered work unsaved.</summary>
public sealed record RecoveryRestore( RecoveryVersion Version, IReadOnlyList<RecoveredDraft> Drafts )
{
    public void ApplyTo( EditingSession session )
    {
        foreach ( var draft in Drafts.Where( draft => session.CanEditSource( draft.Side, draft.Path ) ) )
        {
            session.UpdateDraft( session.Open( draft.Side, draft.Path ), draft.Source );
        }

        session.Touch();
    }
}

/// <summary>Coordinates recovery for one workspace. A pending pause records the session active when the pause ends.</summary>
public sealed class WorkspaceRecovery( string root,
    Func<EditingSession> current,
    Func<string?> projectPath,
    Func<int> delayMilliseconds,
    Action<Exception> writeFailed ) : IDisposable
{
    // Session: kept, a pending write records the work that is current when its pause ends.
    private readonly LatestOperation _recoveryWork = new();
    private readonly RecoverySession _recovery = RecoverySession.Start( root );
    private Task _recoveryWrite = Task.CompletedTask;
    private ( EditingSession Session, long Version, long Revisions )? _recorded;
    private bool _closed;

    private EditingSession Session => current();

    public string Directory => _recovery.Directory;

    public void Dispose()
    {
        if ( _closed )
            return;
        _closed = true;
        _recoveryWork.Dispose();
        _recovery.Dispose();
    }

    /// <summary>Writes a recovery version once edits pause, so a crash loses at most the latest pause's work.</summary>
    public void Schedule()
    {
        if ( _closed )
            return;
        _ = WriteRecoveryAfterPauseAsync( _recoveryWork.Begin() );
    }

    private async Task WriteRecoveryAfterPauseAsync( LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        try
        {
            await Task.Delay( delayMilliseconds(), operation.Token );
        }
        catch ( OperationCanceledException )
        {
            return;
        }

        await WriteAsync();
    }

    /// <summary>
    /// Writes a recovery version now when the work changed since the last one. It never applies drafts, writes the
    /// user's project, or changes its saved state; one version is written at a time. A version that is being written
    /// lacks the edits since its start, so it is followed by another one.
    /// </summary>
    public Task WriteAsync() => _recoveryWrite = WriteChangedRecoveryVersionAsync( _recoveryWrite );

    private async Task WriteChangedRecoveryVersionAsync( Task running )
    {
        await running;
        var signature = RecoverySignature();
        if ( _closed || signature == _recorded || Session is { Dirty: false, HasDrafts: false } )
            return;
        if ( Session.Project.Before is null && Session.Project.After is null )
            return;
        try
        {
            await _recovery.SaveAsync( Session, projectPath() );
            _recorded = signature;
        }
        catch ( Exception error )
        {
            if ( !_closed )
            {
                writeFailed( error );
            }
        }
    }

    private ( EditingSession, long, long ) RecoverySignature()
    {
        var session = Session;
        return ( session, session.ChangeVersion, session.Buffers.Sum( buffer => ( long ) buffer.Revision ) );
    }

    /// <summary>After the user saved, the saved project supersedes the recovery versions recorded before it.</summary>
    public async Task ClearAfterSaveAsync()
    {
        if ( _closed )
            return;
        _recoveryWork.Cancel();
        await _recoveryWrite;
        if ( _closed )
            return;
        _recovery.Clear();
        _recorded = RecoverySignature();
    }

    /// <summary>
    /// Offers the recovery versions that workspaces left when they ended without closing. Restore opens the selected
    /// version as unsaved work, Discard removes all of them, and Later keeps them for the next start.
    /// </summary>
    public async Task OfferAsync( Func<IReadOnlyList<RecoveryVersion>, Task<RecoveryDecision>> choose,
        Func<RecoveryRestore, Task<bool>> open, Action<string> report )
    {
        if ( _closed )
            return;
        RecoverySession.RemoveUnfinished( root );
        var versions = RecoverySession.FindAbandoned( root );
        if ( versions.Count == 0 )
            return;
        var decision = await choose( versions );
        if ( _closed )
            return;
        switch ( decision )
        {
            case { Action: RecoveryAction.Discard }:
                RecoverySession.Discard( versions );
                report( ShellText.RecoveryVersionsDiscarded );
                break;
            case { Action: RecoveryAction.Restore, Version: { } version } when versions.Contains( version ):
                var drafts = await RecoverySession.LoadDraftsAsync( version );
                if ( _closed || !await open( new RecoveryRestore( version, drafts ) ) )
                    return;
                RecoverySession.Discard( versions );
                report( ControlsText.Format( ShellText.RecoveredVersionNotSaved, version.Created.ToLocalTime() ) );
                break;
        }
    }
}
