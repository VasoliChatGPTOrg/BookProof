using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Synchronization.Localization;

namespace Vipl.BookProof.Synchronization;

/// <summary>Reads live source positions and applies a semantic plan through the current view's scroll and PDF adapters.</summary>
public interface ISyncHost
{
    EditingSession Session { get; }
    ISyncFollowers Followers { get; }
    SyncPanes ActiveSyncPane { get; }
    SyncPanes Visible { get; }
    int PageCount { get; }

    /// <summary>The place in the text of the shown scan page of the word the reader chose there, if any.</summary>
    int? ShownPdfText { get; }

    int Interval { get; }

    void CancelChangeNavigation();

    void EndReveal( BookSide side );

    void ActivatePdfSource();

    string? Unavailable();

    void Report( string message, bool manual );

    string? Failure( Exception exception );
}

/// <summary>Coalesces locked scrolling and checks session, leader and group ownership after the shared map is built.</summary>
public sealed class SyncCoordinator( ISyncHost host, NavigationMapCache maps ) : IDisposable
{
    // Session: reset by Reset.
    private readonly LatestOperation _syncWork = new();
    private readonly Dictionary<BookSide, bool> _reading = [];
    private Alignment? _aligned;
    private bool _syncWaiting;

    public IReadOnlyDictionary<BookSide, bool> Reading => _reading;

    public void UseCaret( BookSide side ) => _reading[ side ] = false;

    public void Reset()
    {
        Cancel();
        _reading.Clear();
        _aligned = null;
    }

    public void BookMoved( BookSide side, bool reading, bool explicitReveal, bool revealing )
    {
        // Layout and caret visibility may scroll during an explicit jump. Keep that jump in charge.
        if ( host.ActiveSyncPane != SyncPlanner.PaneFor( side ) || reading && revealing )
            return;
        if ( !reading && !explicitReveal )
        {
            host.EndReveal( side );
        }
        host.CancelChangeNavigation();
        _reading[ side ] = reading;
        FollowIfLocked();
    }

    public void PdfMoved()
    {
        host.CancelChangeNavigation();
        host.ActivatePdfSource();
        FollowIfLocked();
    }

    /// <summary>
    /// Aligns locked panes again after the text or its comparison changed without a move (#739). A file that the reader opened in the meantime
    /// stays: only the next move in the active pane takes another pane to another file.
    /// </summary>
    public void Renew()
    {
        if ( _aligned is not null && _aligned == Shown() )
        {
            FollowIfLocked();
        }
    }

    private Alignment Shown() => new( host.ActiveSyncPane, Resource( BookSide.Original ), Resource( BookSide.Revision ) );

    private string? Resource( BookSide side ) => host.Session.BookFor( side ) is { } book ? host.Session.Workspace.PeekResourceFor( side, book ) : null;

    private void FollowIfLocked()
    {
        if ( ShouldFollow )
        {
            Start( false );
        }
    }

    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>A pending interval takes the latest reading when it ends, even during continuous scrolling.</summary>
    public bool ShouldFollow => host.Session.Workspace is { EffectiveSyncMode: SynchronizationMode.Locked, SyncScrolling: true } &&
        host.Unavailable() is null && !_syncWaiting;

    public void Cancel()
    {
        _syncWaiting = false;
        _syncWork.Cancel();
    }

    public void Dispose() => _syncWork.Dispose();

    public Task Start( bool manual )
    {
        if ( manual )
        {
            host.CancelChangeNavigation();
        }
        Cancel();
        return Completion = SynchronizeAsync( manual, _syncWork.Begin() );
    }

    /// <summary>The leading pane and the files of both books when the panes were aligned.</summary>
    private sealed record Alignment( SyncPanes Leader, string? Original, string? Revision );

    private async Task SynchronizeAsync( bool manual, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            if ( !manual )
            {
                _syncWaiting = true;
                try
                {
                    await Task.Delay( host.Interval, ct );
                }
                finally
                {
                    if ( operation.IsCurrent )
                    {
                        _syncWaiting = false;
                    }
                }
            }

            if ( host.Unavailable() is { } unavailable )
            {
                if ( manual )
                {
                    host.Report( unavailable, manual );
                }

                return;
            }
            var session = host.Session;
            var state = session.Workspace;
            var leader = host.ActiveSyncPane;
            var side = state.ActiveSide;
            var group = state.EffectiveSyncGroup & host.Visible;
            var resource = leader == SyncPanes.Pdf ? null : state.ResourceFor( side, session.BookFor( side )! );
            var reading = leader != SyncPanes.Pdf && _reading.GetValueOrDefault( side );
            var ( path, location, _ ) = DocumentPosition.Resolve( state, side, resource, reading );
            if ( leader != SyncPanes.Pdf && location is null )
            {
                host.Report( SynchronizationText.NoSemanticLocationInTheActiveDocumentSelectText, manual );
                return;
            }
            if ( leader != SyncPanes.Pdf && session.FindBuffer( side, location!.Path ) is { Error: not null } && ( !reading || path is not null && state.ViewFor( side, path ).ActiveSubview == EditorView.Code ) )
            {
                host.Report( SynchronizationText.ActiveSourceDraftIsInvalidFixItBeforeAligning, manual );
                return;
            }
            var map = await maps.GetAsync( ct, () => host.Report( SynchronizationText.SyncPreparing, manual ) );
            ct.ThrowIfCancellationRequested();
            if ( !operation.IsCurrent || !ReferenceEquals( session, host.Session ) || host.ActiveSyncPane != leader || group != ( state.EffectiveSyncGroup & host.Visible ) )
                return;
            var viewport = reading && path is not null ? state.ViewFor( side, path ).Reading : null;
            var plan = SyncPlanner.Plan( map, leader, group, location, viewport, session.Project.PdfPage, session.Project.PageMapping, host.PageCount, host.ShownPdfText );
            var outcome = await plan.ApplyAsync( host.Followers, viewport, ct );
            if ( !operation.IsCurrent || !ReferenceEquals( session, host.Session ) )
                return;
            _aligned = Shown();
            if ( outcome is not null )
            {
                host.Report( outcome, manual );
            }
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = host.Failure( ex );
            if ( !ct.IsCancellationRequested && failure is not null )
            {
                // A failure is reported in the global status even after automatic synchronization, so it is never hidden.
                host.Report( failure, manual: true );
            }
        }
    }
}
