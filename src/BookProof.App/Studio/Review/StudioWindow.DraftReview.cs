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
        monitor.Published += PresentDraftReview;
        monitor.Failed += error =>
        {
            if ( OperationFailure( error, ControlsText.Review, FindingsText.DraftAnalysisFailed ) is { } failure )
            {
                GlobalStatus.Text = failure;
            }
        };
    }

    /// <summary>
    /// Shows the comparison of the drafts after a typing pause (#739): the changes, their counts and marks, and the linked text. The pages are not
    /// built again, so the caret, the selection and the place of the text in the window stay.
    /// </summary>
    private void PresentDraftReview()
    {
        using ( _rendering.Enter() )
        {
            DesignView.ShowComparison();
        }

        if ( ReviewActions.ShowComparison() )
        {
            GlobalStatus.Text = ComparisonSelection.Status( true, LiveComparison );
        }
        ChangeNavigation.MarkSelected();
        UpdateDocumentStatus();
        UpdateValidationStatus();
        Synchronizer.Renew();
    }
}
