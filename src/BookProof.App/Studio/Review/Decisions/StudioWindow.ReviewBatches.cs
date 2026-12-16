using Vipl.BookProof.Review;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept, a command run that reads the comparison when it starts.
    private readonly LatestOperation _reviewBatches = new();

    private ImmutableArray<string> _decisionCommands = [];

    private ReviewSession? Decisions => _sessionScope?.Find<ReviewSession>();

    private void RegisterDecisionCommands()
    {
        ReviewCommands commands = new( () => Decisions, CurrentReviewQueue, UiText.Lookup );
        _decisionCommands = commands.Register( _commandRouter, ApplyReviewActionAsync, AcceptReviewBatchAsync );
        _correction.After.TextChanged += ( _, _ ) => UpdateCommandAvailability( _decisionCommands );
        _navigation.Changes.Results.SelectionChanged += ( _, _ ) => UpdateCommandAvailability( _decisionCommands );
    }

    private ReviewQueue CurrentReviewQueue()
    {
        var changes = _navigation.Changes;
        return new( LiveComparison,
            _analysis.IsComparisonCurrent( Session.Project ),
            _liveChange,
            _correction.After.Text,
            changes.Filter.SelectedIndex,
            changes.Query.Text ?? "",
            changes.Results.ItemCount,
            changes.Results.Items.OfType<TextChange>(),
            changes.Results.SelectedItems?.OfType<TextChange>() ?? [],
            changes.Results.SelectedIndex );
    }

    private Task AcceptReviewBatchAsync( ReviewBatchScope scope ) => _reviewBatches.RunAsync( async work =>
    {
        var queue = CurrentReviewQueue();
        if ( Decisions is not { } decisions || decisions.Prepare( queue, scope ) is not { } approval )
        {
            GlobalStatus.Text = queue.Unavailable( scope, UiText.Lookup ) ?? UiText.ChangeTypesUnavailable;
            return;
        }

        var session = Session;
        var preview = approval.Preview;
        var content = ChangeTypeText.Scope( preview.Options.Scope );
        var filters = scope == ReviewBatchScope.WholeBook
            ? UiText.Format( UiText.ReviewBatchWholeBookFilters, content, queue.VisibleCount )
            : UiText.Format( UiText.ReviewBatchFilters, _navigation.Changes.Filter.SelectedItem, string.IsNullOrEmpty( queue.Query ) ? UiText.ReviewBatchNoSearch : queue.Query, content );
        if ( !await Dialogs.ReviewBatchAsync( this, new( preview, filters, session.CaptureChanges().Drafts.Length ) ) )
            return;
        if ( _closed || !ReferenceEquals( session, Session ) )
            return;
        if ( !work.IsCurrent || !ReferenceEquals( decisions, Decisions ) )
        {
            GlobalStatus.Text = UiText.ReviewBatchChanged;
            return;
        }

        ReviewBatchResult? result;
        try
        {
            using var gate = _inputGate.Lock( _correction.After, _navigation.Changes );
            GlobalStatus.Text = UiText.ProcessingReviewAction;
            result = await decisions.AcceptAsync( approval, CurrentReviewQueue(), work.Token );
        }
        finally
        {
            if ( !_closed && ReferenceEquals( session, Session ) )
            {
                UpdateFileCommands();
                UpdateReviewCommandAvailability();
            }
        }
        if ( !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) )
            return;
        if ( result is null )
        {
            GlobalStatus.Text = UiText.ReviewBatchChanged;
            return;
        }

        FilterLiveChanges();
        UpdateLiveCorrection();
        UpdateFileCommands();
        GlobalStatus.Text = result.NewDecisions == 0 ? UiText.ReviewBatchAlreadyReviewed :
            UiText.Format( UiText.ReviewBatchAccepted, result.NewDecisions, result.AlreadyReviewed );
    } );
}
