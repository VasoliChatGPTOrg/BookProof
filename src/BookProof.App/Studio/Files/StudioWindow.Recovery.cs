namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _recoveryWork = new();
    private RecoverySession? _recovery;
    private Task _recoveryWrite = Task.CompletedTask;
    private ( EditingSession Session, long Version, long Revisions )? _recorded;

    /// <summary>The pause before the next recovery version, or that version's write; tests wait for it.</summary>
    internal Task RecoveryTask { get; private set; } = Task.CompletedTask;

    /// <summary>The folder holding this workspace's recovery versions, or null in a preview.</summary>
    internal string? RecoveryDirectory => _recovery?.Directory;

    /// <summary>Records recovery versions for this workspace until it closes normally, which removes them.</summary>
    private void StartRecovery()
    {
        _recovery = RecoverySession.Start( _runtime.Recovery.Root );
        Closed += ( _, _ ) =>
        {
            _recoveryWork.Dispose();
            _recovery.Dispose();
        };
    }

    /// <summary>Writes a recovery version once edits pause, so a crash loses at most the latest pause's work.</summary>
    private void ScheduleRecovery()
    {
        if ( _recovery is null || _closed )
            return;
        RecoveryTask = WriteRecoveryAfterPauseAsync( _recoveryWork.Begin() );
    }

    private async Task WriteRecoveryAfterPauseAsync( LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        try
        {
            await Task.Delay( Options.Timing.RecoveryMilliseconds, operation.Token );
        }
        catch ( OperationCanceledException )
        {
            return;
        }

        await WriteRecoveryVersionAsync();
    }

    /// <summary>
    /// Writes a recovery version now when the work changed since the last one. It never applies drafts, writes the
    /// user's project, or changes its saved state; one version is written at a time.
    /// </summary>
    internal Task WriteRecoveryVersionAsync()
    {
        if ( !_recoveryWrite.IsCompleted )
            return _recoveryWrite;
        return _recoveryWrite = WriteChangedRecoveryVersionAsync();
    }

    private async Task WriteChangedRecoveryVersionAsync()
    {
        var signature = RecoverySignature();
        if ( _recovery is null || _closed || signature == _recorded || !Session.Dirty && !Session.HasDrafts )
            return;
        if ( Session.Project.Before is null && Session.Project.After is null )
            return;
        try
        {
            await _recovery.SaveAsync( Session, _liveProjectPath );
            _recorded = signature;
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException or InvalidDataException or ObjectDisposedException )
        {
            if ( !_closed )
            {
                GlobalStatus.Text = UiText.Format( UiText.RecoveryCopyCouldNotBeWritten, error.Message );
            }
        }
    }

    private ( EditingSession, long, long ) RecoverySignature() => ( Session, Session.ChangeVersion, Session.Buffers.Sum( buffer => ( long ) buffer.Revision ) );

    /// <summary>After the user saved, the saved project supersedes the recovery versions recorded before it.</summary>
    private async Task ClearRecoveryAfterSaveAsync()
    {
        if ( _recovery is null )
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
    internal async Task OfferRecoveryAsync()
    {
        if ( _recovery is null || _closed )
            return;
        IReadOnlyList<RecoveryVersion> versions;
        try
        {
            versions = RecoverySession.FindAbandoned( _runtime.Recovery.Root );
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException )
        {
            GlobalStatus.Text = UiText.Format( UiText.RecoveryCouldNotBeRestored, error.Message );
            return;
        }

        if ( versions.Count == 0 )
            return;
        var decision = await Dialogs.RecoveryAsync( this, versions );
        switch ( decision )
        {
            case { Action: RecoveryAction.Discard }:
                RecoverySession.Discard( versions );
                GlobalStatus.Text = UiText.RecoveryVersionsDiscarded;
                break;
            case { Action: RecoveryAction.Restore, Version: { } version }:
                await RestoreRecoveryAsync( version, versions );
                break;
        }
    }

    private async Task RestoreRecoveryAsync( RecoveryVersion version, IReadOnlyList<RecoveryVersion> offered )
    {
        try
        {
            var drafts = await RecoverySession.LoadDraftsAsync( version );
            var restored = false;
            await ReplaceInputAsync( async request => restored = await LoadProjectAsync( RecoverySession.ProjectArchive( version ), false, request, new( version, drafts ) ) );
            if ( !restored )
                return;
            RecoverySession.Discard( offered );
            GlobalStatus.Text = UiText.Format( UiText.RecoveredVersionNotSaved, version.Created.ToLocalTime() );
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException )
        {
            GlobalStatus.Text = UiText.Format( UiText.RecoveryCouldNotBeRestored, error.Message );
        }
    }

    /// <summary>A recovery version being opened: its drafts are restored and the project stays unsaved at its own path.</summary>
    private sealed record RecoveryRestore( RecoveryVersion Version, IReadOnlyList<RecoveredDraft> Drafts );

    /// <summary>Puts each recorded draft, valid or not, back into the opened project and keeps the work unsaved.</summary>
    private void RestoreRecoveredDrafts( RecoveryRestore recovery )
    {
        _liveProjectPath = recovery.Version.ProjectPath;
        foreach ( var draft in recovery.Drafts.Where( draft => Session.CanEditSource( draft.Side, draft.Path ) ) )
        {
            Session.UpdateDraft( Session.Open( draft.Side, draft.Path ), draft.Source );
        }

        Session.Touch();
    }
}
