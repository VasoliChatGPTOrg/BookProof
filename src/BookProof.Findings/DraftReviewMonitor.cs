using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.TextComparison;

namespace Vipl.BookProof.Findings;

/// <summary>
/// Owns the pending review and result for one view of a session, and starts the view without the comparison and
/// validation that the workspace analysed for the previous one (#648, #661). The host supplies the typing delay
/// and presents results on the dispatcher where it delivered the change. Between two typing pauses the workspace
/// keeps the comparison of the last one (#739), so its marks and counts do not go back while the reader types.
/// </summary>
public sealed class DraftReviewMonitor( ReviewAnalysis analysis ) : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _refresh = new();
    private EditingSession? _session;
    private DraftReview? _review;

    public TimeSpan Delay { get; set; }
    public Task Pending { get; private set; } = Task.CompletedTask;

    public DraftReview? Current => _review?.Version == _session?.ChangeVersion ? _review : null;

    /// <summary>The comparison that the workspace shows: with the drafts as they were at the last typing pause, otherwise of the committed books.</summary>
    public Comparison? Comparison => ReviewedDrafts ?? analysis.Comparison;

    /// <summary>Whether the comparison that the workspace shows has every draft in it.</summary>
    public bool ComparesDrafts => Current is not null && ReviewedDrafts is not null;

    private Comparison? ReviewedDrafts => _session is { } session && _review is { Comparison: { } drafts } review && ReferenceEquals( review.Committed, analysis.Comparison ) &&
        ( session.HasDrafts || !analysis.IsComparisonCurrent( session.Project ) ) ? drafts : null;

    /// <summary>A new review was finished, or the last draft is gone and the committed comparison applies again.</summary>
    public event Action? Published;

    public event Action<Exception>? Failed;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session )
    {
        analysis.Clear();
        _session = session;
    }

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        if ( _session is not { } session )
            return;
        _refresh.Cancel();
        if ( session.HasDrafts ? InvalidDrafts( session ) : _review is null )
            return;
        Pending = _refresh.RunAsync( work => session.HasDrafts ? ReviewAsync( session, work ) : ReturnAsync( session, work ) );
    }

    /// <summary>Reviews waiting drafts again after the committed comparison was replaced, for example for other comparison options.</summary>
    public void Renew()
    {
        if ( Pending.IsCompleted && _session is { HasDrafts: true } session && !InvalidDrafts( session ) && ( Current is null || !ReferenceEquals( _review!.Committed, analysis.Comparison ) ) )
        {
            Pending = _refresh.RunAsync( work => ReviewAsync( session, work ) );
        }
    }

    private static bool InvalidDrafts( EditingSession session ) => session.Buffers.Any( buffer => buffer is { Modified: true, Error: not null } );

    private async Task ReviewAsync( EditingSession session, LatestOperation.Ticket work )
    {
        await Task.Delay( Delay, work.Token );
        DraftReview? result;
        try
        {
            do
            {
                result = await analysis.PreviewDraftsAsync( session, work.Token );
            }
            // The committed books can be compared anew while their drafts are; the result would then be one of the past.
            while ( work.IsCurrent && result is not null && !ReferenceEquals( result.Committed, analysis.Comparison ) );
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            if ( work.IsCurrent )
            {
                Failed?.Invoke( error );
            }
            return;
        }
        if ( !work.IsCurrent || result?.Version != session.ChangeVersion )
            return;
        _review = result;
        Published?.Invoke();
    }

    /// <summary>Goes back to the committed comparison after the last draft was undone or discarded. A commit brings its own new comparison.</summary>
    private async Task ReturnAsync( EditingSession session, LatestOperation.Ticket work )
    {
        await Task.Delay( Delay, work.Token );
        _review = null;
        if ( analysis.IsComparisonCurrent( session.Project ) )
        {
            Published?.Invoke();
        }
    }

    public void Dispose()
    {
        Published = null;
        Failed = null;
        _session = null;
        _review = null;
        _refresh.Dispose();
    }
}
