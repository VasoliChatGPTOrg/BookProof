using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Synchronization;

public enum SyncStatus
{
    NoLocation,
    InvalidDraft,
    Preparing
}

/// <summary>Reads live source positions and applies a semantic plan through the current view's scroll and PDF adapters.</summary>
public interface ISyncHost
{
    EditingSession Session { get; }
    SyncPanes Active { get; }
    SyncPanes Visible { get; }
    int PageCount { get; }
    int Interval { get; }

    bool Reading( BookSide side );

    string? Unavailable();

    ( DocumentLocation? Location, double Fraction ) Position( BookSide side, string? path, bool reading );

    string Describe( SyncStatus status );

    void Report( string message, bool manual );

    string? Failure( Exception exception );

    Task<string> ApplyAsync( SyncPlan plan, double fraction, bool reading, CancellationToken ct );
}

/// <summary>Coalesces locked scrolling and checks session, leader and group ownership after the shared map is built.</summary>
public sealed class SyncCoordinator( ISyncHost host, NavigationMapCache maps ) : IDisposable
{
    private readonly LatestOperation _syncWork = new();
    private bool _syncWaiting;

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
        Cancel();
        return Completion = SynchronizeAsync( manual, _syncWork.Begin() );
    }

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
            var leader = host.Active;
            var side = state.ActiveSide;
            var group = state.EffectiveSyncGroup & host.Visible;
            var path = leader == SyncPanes.Pdf ? null : state.ResourceFor( side, session.BookFor( side )! );
            var reading = leader != SyncPanes.Pdf && host.Reading( side );
            if ( reading && state.ReadingResources.TryGetValue( side, out var readingPath ) )
            {
                path = readingPath;
            }

            var ( location, fraction ) = host.Position( side, path, reading );
            if ( leader != SyncPanes.Pdf && location is null )
            {
                host.Report( host.Describe( SyncStatus.NoLocation ), manual );
                return;
            }
            if ( leader != SyncPanes.Pdf && session.FindBuffer( side, location!.Path ) is { Error: not null } && ( !reading || path is not null && state.ViewFor( side, path ).ActiveSubview == EditorView.Code ) )
            {
                host.Report( host.Describe( SyncStatus.InvalidDraft ), manual );
                return;
            }
            var map = await maps.GetAsync( ct, () => host.Report( host.Describe( SyncStatus.Preparing ), manual ) );
            ct.ThrowIfCancellationRequested();
            if ( !operation.IsCurrent || !ReferenceEquals( session, host.Session ) || host.Active != leader || group != ( state.EffectiveSyncGroup & host.Visible ) )
                return;
            var plan = SyncPlanner.Plan( map, leader, group, location, session.Project.PdfPage, session.Project.PageMapping, host.PageCount );
            var outcome = await host.ApplyAsync( plan, fraction, reading, ct );
            if ( operation.IsCurrent && ReferenceEquals( session, host.Session ) )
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
