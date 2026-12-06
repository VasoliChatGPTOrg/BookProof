namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _draftReviewRefresh = new();
    private DraftReview? _draftReview;

    internal Task DraftReviewTask { get; private set; } = Task.CompletedTask;

    internal DraftReview? CurrentDraftReview => _draftReview?.Version == Session.ChangeVersion ? _draftReview : null;

    private void QueueDraftReview()
    {
        _draftReviewRefresh.Cancel();
        _draftReview = null;
        if ( !Session.HasDrafts || Session.Buffers.Any( buffer => buffer is { Modified: true, Error: not null } ) )
            return;

        var session = Session;
        DraftReviewTask = _draftReviewRefresh.RunAsync( async work =>
        {
            await Task.Delay( Options.Timing.DraftPreviewMilliseconds, work.Token ).ConfigureAwait(false);
            DraftReview? result;
            try
            {
                result = await _analysis.PreviewDraftsAsync( session, work.Token ).ConfigureAwait(false);
            }
            catch ( Exception error ) when ( error is not OperationCanceledException )
            {
                var failure = OperationFailure( error, UiText.Review, UiText.DraftAnalysisFailed );
                if ( work.IsCurrent && !_closed && failure is not null )
                {
                    GlobalStatus.Text = failure;
                }
                return;
            }
            if ( !work.IsCurrent || _closed || !ReferenceEquals( Session, session ) || result?.Version != session.ChangeVersion )
                return;
            _draftReview = result;
            UpdateComparisonFreshness();
            UpdateValidationStatus();
        } );
    }
}
