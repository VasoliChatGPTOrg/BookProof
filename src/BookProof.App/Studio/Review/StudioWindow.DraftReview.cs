using Vipl.BookProof.Findings.Localization;
using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private DraftReviewMonitor? DraftMonitor => SessionParticipants?.Find<DraftReviewMonitor>();

    internal Task DraftReviewTask => DraftMonitor?.Pending ?? Task.CompletedTask;

    internal DraftReview? CurrentDraftReview => DraftMonitor?.Current;

    private void ObserveDraftReview()
    {
        if ( DraftMonitor is not { } monitor )
            return;
        monitor.Delay = TimeSpan.FromMilliseconds( Options.Timing.DraftPreviewMilliseconds );
        monitor.Published += () =>
        {
            UpdateComparisonFreshness();
            UpdateValidationStatus();
        };
        monitor.Failed += error =>
        {
            if ( OperationFailure( error, ControlsText.Review, FindingsText.DraftAnalysisFailed ) is { } failure )
            {
                GlobalStatus.Text = failure;
            }
        };
    }
}
