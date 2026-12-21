using Vipl.BookProof.Modules;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Findings;

/// <summary>
/// Owns the pending review and result for one view of a session, and starts the view without the comparison and
/// validation that the workspace analysed for the previous one (#648, #661). The host supplies the typing delay
/// and presents results on the dispatcher where it delivered the change.
/// </summary>
public sealed class DraftReviewMonitor( ReviewAnalysis analysis ) : ISessionParticipant<EditingSession>
{
    private readonly LatestOperation _refresh = new();
    private EditingSession? _session;
    private DraftReview? _review;

    public TimeSpan Delay { get; set; }
    public Task Pending { get; private set; } = Task.CompletedTask;

    public DraftReview? Current => _review?.Version == _session?.ChangeVersion ? _review : null;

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
        _review = null;
        if ( !session.HasDrafts || session.Buffers.Any( buffer => buffer is { Modified: true, Error: not null } ) )
            return;
        Pending = _refresh.RunAsync( work => ReviewAsync( session, work ) );
    }

    private async Task ReviewAsync( EditingSession session, LatestOperation.Ticket work )
    {
        await Task.Delay( Delay, work.Token );
        DraftReview? result;
        try
        {
            result = await analysis.PreviewDraftsAsync( session, work.Token );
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

    public void Dispose()
    {
        Published = null;
        Failed = null;
        _session = null;
        _review = null;
        _refresh.Dispose();
    }
}
