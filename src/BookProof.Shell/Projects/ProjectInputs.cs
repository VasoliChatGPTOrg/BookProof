using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Preferences;

namespace Vipl.BookProof.Shell;

/// <summary>Platform choices and presentation for a validated input. The host chooses how to prepare a scan.</summary>
public interface IProjectInputHost<TScan> where TScan : class
{
    EditingSession Session { get; }
    bool Closed { get; }

    /// <summary>Reads a project. The file <paramref name="scan"/> holds the scan of a recovered project and is null when the project holds its scan itself.</summary>
    Task<( ReviewProject Project, TScan? Pdf )> ReadProjectAsync( string path, string? scan, CancellationToken ct );

    Task<ConfirmationChoice> UnsavedProjectAsync();

    Task<ConfirmationChoice> ConfirmPdfAsync();

    Task SaveAsync();

    Task PresentProjectAsync( ReviewProject project, string path, TScan? pdf, Action finish );

    Task LoadBookAsync( BookSide side, Book book );

    Task LoadPdfAsync( ImmutableArray<byte> bytes, string name, string? path, TScan prepared );

    void RestoreProjectPath( string? path );

    void UpdateFileCommands();

    void Remember( RecentFileKind kind, string path );

    void Status( string message );

    void ScheduleClose( Func<bool> stillCurrent );
}

/// <summary>Coordinates project, book and scan replacement. Only the latest request can replace its original session.</summary>
public sealed class ProjectInputs<TScan>( IProjectInputHost<TScan> host, FileWriteState writes ) where TScan : class
{
    /// <summary>
    /// A read that finishes before its await still continues in a later dispatcher turn, so the status bar's Cancel, or a newer
    /// request, always retires an input whose worker was fast, before it replaces the workspace (#640).
    /// </summary>
    private const ConfigureAwaitOptions ReadReturnsInLaterTurn = ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding;

    private EditingSession Session => host.Session;

    private EditingSession? _closeAfterWrite;
    private ( EditingSession Session, long Version )? _discardOnClose;
    private ( EditingSession Session, long Version )? _approvedDiscard;
    private readonly SuppressionScope _confirmingClose = new();

    /// <summary>Cancel the native close before waiting. A second request joins the same prompt or file write.</summary>
    public async Task RequestCloseAsync( Action cancel, bool alreadyApproved )
    {
        var session = Session;
        var discard = _discardOnClose;
        _discardOnClose = null;
        _approvedDiscard = null;
        if ( writes.InProgress )
        {
            cancel();
            _closeAfterWrite = session;
            host.Status( ShellText.FinishingTheFileWriteBeforeClosing );
            return;
        }
        if ( alreadyApproved || session is { Dirty: false, HasDrafts: false } )
            return;
        if ( discard == ( session, session.ChangeVersion ) )
        {
            _approvedDiscard = discard;
            return;
        }
        cancel();
        if ( _confirmingClose.Suppressed )
            return;
        using var confirmation = _confirmingClose.Enter();
        var version = session.ChangeVersion;
        var choice = await ReplacementChoiceAsync( null, closing: true );
        if ( choice != ConfirmationChoice.Cancel )
        {
            ScheduleClose( session, choice == ConfirmationChoice.Discard ? version : null );
        }
    }

    public void ResumeClose()
    {
        if ( _closeAfterWrite is not { } session )
            return;
        _closeAfterWrite = null;
        if ( !_confirmingClose.Suppressed )
        {
            ScheduleClose( session );
        }
    }

    private void ScheduleClose( EditingSession session, long? discardedVersion = null )
    {
        // The platform posts another normal close. New edits must be checked again when that event arrives.
        if ( Current() )
        {
            host.ScheduleClose( () =>
            {
                if ( !Current() )
                    return false;
                // #744. A platform veto must leave every draft intact. Authorize just the next close, never erase a live session.
                if ( discardedVersion is { } version )
                {
                    _discardOnClose = ( session, version );
                }
                return true;
            } );
        }
        return;

        bool Current() => !host.Closed && ReferenceEquals( session, Session );
    }

    public bool ReplacementSessionCurrent( EditingSession session )
    {
        if ( !host.Closed && !writes.InProgress && ReferenceEquals( session, Session ) )
            return true;
        host.Status( ShellText.InputOpeningCanceledBecauseTheCurrentSessionChangedOr );
        return false;
    }

    /// <summary>A superseded open cannot discard drafts or start saving after its prompt returns.</summary>
    public async Task<bool> ConfirmReplacementAsync( LatestOperation.Ticket? request = null ) =>
        await ReplacementChoiceAsync( request ) != ConfirmationChoice.Cancel;

    private async Task<ConfirmationChoice> ReplacementChoiceAsync( LatestOperation.Ticket? request, bool closing = false )
    {
        if ( host.Closed || writes.InProgress || request is { IsCurrent: false } )
            return ConfirmationChoice.Cancel;
        var session = Session;
        var version = session.ChangeVersion;
        if ( session is { Dirty: false, HasDrafts: false } )
            return ConfirmationChoice.Replace;
        var result = await host.UnsavedProjectAsync();
        if ( request is { IsCurrent: false } )
            return ConfirmationChoice.Cancel;
        if ( !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
        {
            host.Status( ShellText.ProjectChangedWhileTheConfirmationWasOpenRepeatThe );
            return ConfirmationChoice.Cancel;
        }
        if ( result == ConfirmationChoice.Save )
        {
            await host.SaveAsync();
            return request is not { IsCurrent: false } && ReplacementSessionCurrent( session ) && session is { Dirty: false, HasDrafts: false }
                ? ConfirmationChoice.Save
                : ConfirmationChoice.Cancel;
        }
        if ( result != ConfirmationChoice.Discard )
            return ConfirmationChoice.Cancel;
        if ( closing )
            return ConfirmationChoice.Discard;
        DiscardChanges( session );
        return ConfirmationChoice.Discard;
    }

    /// <summary>Commit a discard only on the native Closed event, after the last opportunity to veto Closing.</summary>
    public void CompleteClose()
    {
        var approval = _approvedDiscard;
        _approvedDiscard = null;
        if ( host.Closed && approval == ( Session, Session.ChangeVersion ) )
        {
            DiscardChanges( Session );
        }
    }

    private static void DiscardChanges( EditingSession session )
    {
        foreach ( var buffer in session.Buffers.Where( b => b.Modified ) )
        {
            buffer.Discard();
        }

        session.MarkSaved();
    }

    /// <summary>Opens a project, or a recovery version as unsaved work, and reports whether it became the current workspace.</summary>
    public async Task<bool> LoadProjectAsync( string path, bool confirmReplacement, LatestOperation.Ticket request, RecoveryRestore? recovery = null )
    {
        if ( writes.InProgress )
        {
            throw new BookOperationRefusedException( ShellText.WaitForTheFileWriteBeforeOpeningAnotherProject );
        }

        var currentSession = Session;
        var ( project, pdf ) = await ReadCandidateAsync().ConfigureAwait( ReadReturnsInLaterTurn );
        if ( !request.IsCurrent || !ReplacementSessionCurrent( currentSession ) )
            return false;
        if ( confirmReplacement )
        {
            var choice = await ReplacementChoiceAsync( request );
            if ( choice == ConfirmationChoice.Cancel || !request.IsCurrent || !ReplacementSessionCurrent( currentSession ) )
                return false;

            // #742. Save As can write the very path just selected, including through a link. Never present the pre-save snapshot.
            if ( choice == ConfirmationChoice.Save )
            {
                var version = currentSession.ChangeVersion;
                ( project, pdf ) = await ReadCandidateAsync().ConfigureAwait( ReadReturnsInLaterTurn );
                if ( !request.IsCurrent || !ReplacementSessionCurrent( currentSession ) || currentSession.ChangeVersion != version )
                    return false;
            }
        }

        await host.PresentProjectAsync( project,
            path,
            pdf,
            () =>
            {
                if ( recovery is null )
                {
                    Session.MarkSaved();
                }
                else
                {
                    host.RestoreProjectPath( recovery.Version.ProjectPath );
                    recovery.ApplyTo( Session );
                }

                host.UpdateFileCommands();
                if ( project.LoadWarnings.Count > 0 )
                {
                    host.Status( string.Join( " ", project.LoadWarnings ) );
                }
            } );
        if ( recovery is null )
        {
            host.Remember( RecentFileKind.Project, path );
        }
        return true;

        Task<( ReviewProject Project, TScan? Pdf )> ReadCandidateAsync() => host.ReadProjectAsync( path, recovery?.Version.ScanPath, request.Token );
    }

    public async Task OpenBookAsync( BookSide side, Func<CancellationToken, Task<Book>> read, string? path, LatestOperation.Ticket request,
        Func<Book, Task<bool>>? preview = null )
    {
        if ( writes.InProgress )
            return;
        var session = Session;
        var candidate = await read( request.Token ).ConfigureAwait( ReadReturnsInLaterTurn );
        if ( !request.IsCurrent )
            return;
        // #736. The working text is always an EPUB, so a text or an HTML file becomes a new one. The file itself is only read.
        var source = side == BookSide.Revision && !candidate.IsEpub ? candidate.Name : null;
        if ( source is not null )
        {
            var text = candidate;
            candidate = await Task.Run( () => WorkingText.AsEpubAsync( text, DateTimeOffset.UtcNow, request.Token ), request.Token ).ConfigureAwait( ReadReturnsInLaterTurn );
            if ( !request.IsCurrent )
                return;
        }

        if ( !ReplacementSessionCurrent( session ) )
            return;
        if ( preview is not null && !await AcceptPreviewAsync( session, request, () => preview( candidate ) ) )
            return;
        if ( !session.CanAttachWithoutReplacement( side ) && !await ConfirmReplacementAsync( request ) )
            return;
        if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) )
            return;
        await host.LoadBookAsync( side, candidate );
        if ( path is not null )
        {
            host.Remember( side == BookSide.Revision ? RecentFileKind.Revision : RecentFileKind.Original, path );
        }
        if ( source is not null )
        {
            host.Status( ControlsText.Format( ShellText.RevisionIsANewEpub, source ) );
        }
    }

    private async Task<bool> AcceptPreviewAsync( EditingSession session, LatestOperation.Ticket request, Func<Task<bool>> show )
    {
        var version = session.ChangeVersion;
        return await show() && request.IsCurrent && ReplacementSessionCurrent( session ) && session.ChangeVersion == version;
    }

    public async Task OpenPdfAsync( Func<CancellationToken, Task<( ImmutableArray<byte> Content, TScan Pdf )>> read,
        string name,
        string? path,
        LatestOperation.Ticket request,
        Func<ImmutableArray<byte>, Task<bool>>? preview = null )
    {
        if ( writes.InProgress )
            return;
        var session = Session;
        var ( bytes, prepared ) = await read( request.Token ).ConfigureAwait( ReadReturnsInLaterTurn );
        if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) )
            return;
        if ( preview is not null && !await AcceptPreviewAsync( session, request, () => preview( bytes ) ) )
            return;
        if ( !session.Project.PdfContent.IsDefault && ( session.Dirty || session.HasDrafts ) )
        {
            var version = session.ChangeVersion;
            var choice = await host.ConfirmPdfAsync();
            if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
            {
                host.Status( ShellText.ProjectChangedWhileConfirmingPDFReplacementOpenAgain );
                return;
            }
            if ( choice == ConfirmationChoice.Save )
            {
                await host.SaveAsync();
                if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) || session.Dirty || session.HasDrafts )
                    return;
            }
            else if ( choice != ConfirmationChoice.Replace )
                return;
        }
        if ( request.IsCurrent && ReplacementSessionCurrent( session ) )
        {
            await host.LoadPdfAsync( bytes, name, path, prepared );
            if ( path is not null )
            {
                host.Remember( RecentFileKind.Pdf, path );
            }
        }
    }
}
