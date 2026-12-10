namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept, a command run that reads the comparison when it starts.
    private readonly LatestOperation _reviewBatches = new();

    private void RegisterReviewBatchCommands()
    {
        foreach ( var ( id, scope ) in ReviewBatchCommands )
        {
            _commandRouter.Register( id, () => AcceptReviewBatchAsync( scope ), () => ReviewBatchUnavailable( scope ) );
        }
        _correction.After.TextChanged += ( _, _ ) => UpdateReviewBatchAvailability();
        _navigation.Changes.Results.SelectionChanged += ( _, _ ) => UpdateReviewBatchAvailability();
    }

    /// <summary>The selected changes that the current filters still show, in queue order; hidden selections never join a batch.</summary>
    private ImmutableArray<TextChange> SelectedVisibleChanges()
    {
        var results = _navigation.Changes.Results;
        var selected = ( results.SelectedItems?.OfType<TextChange>() ?? [] ).Select( change => change.Fingerprint ).ToHashSet( StringComparer.Ordinal );
        return [ .. results.Items.OfType<TextChange>().Where( change => selected.Contains( change.Fingerprint ) ) ];
    }

    private string? ReviewBatchUnavailable( ReviewBatchScope scope )
    {
        if ( LiveComparison is null || LiveComparison.Changes.Count == 0 || scope != ReviewBatchScope.WholeBook && _navigation.Changes.Results.ItemCount == 0 )
            return UiText.NoChangesMatchTheCurrentFilters;
        if ( !_analysis.IsComparisonCurrent( Session.Project ) )
            return UiText.ReviewBatchChanged;
        return scope switch
        {
            ReviewBatchScope.SelectedFile when _liveChange is null || LiveComparison.FileOf( _liveChange ) is null => UiText.ReviewBatchSelectFile,
            ReviewBatchScope.SelectedChanges when SelectedVisibleChanges().IsEmpty => UiText.ReviewBatchSelectChanges,
            _ => _liveChange is not null && _correction.After.Text != _liveChange.AfterText ? UiText.ReviewBatchPendingCorrection : null
        };
    }

    private Task AcceptReviewBatchAsync( ReviewBatchScope scope ) => _reviewBatches.RunAsync( async work =>
    {
        var reason = ReviewBatchUnavailable( scope );
        if ( reason is not null || LiveComparison is not { } comparison )
        {
            GlobalStatus.Text = reason ?? UiText.ChangeTypesUnavailable;
            return;
        }

        var session = Session;
        var file = _liveChange is { } change ? comparison.FileOf( change ) : null;
        var visible = _navigation.Changes.Results.Items.OfType<TextChange>().ToImmutableArray();
        var selection = SelectedVisibleChanges();
        var preview = session.PreviewAcceptBatch( comparison, scope == ReviewBatchScope.SelectedChanges ? selection : visible, scope, file );
        var filter = _navigation.Changes.Filter.SelectedItem;
        var query = _navigation.Changes.Query.Text ?? "";
        var filters = scope == ReviewBatchScope.WholeBook
            ? UiText.Format( UiText.ReviewBatchWholeBookFilters, ContentScopeLabel( comparison.Options.Scope ), visible.Length )
            : UiText.Format( UiText.ReviewBatchFilters, filter, string.IsNullOrEmpty( query ) ? UiText.ReviewBatchNoSearch : query, ContentScopeLabel( comparison.Options.Scope ) );
        if ( !await Dialogs.ReviewBatchAsync( this, new( preview, filters, session.CaptureChanges().Drafts.Length ) ) )
            return;
        if ( !Current() )
        {
            if ( !_closed && ReferenceEquals( session, Session ) )
            {
                GlobalStatus.Text = UiText.ReviewBatchChanged;
            }

            return;
        }

        await CommitReviewBatchAsync( session, preview, work );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && session.ChangeVersion == preview.Version &&
                          ReferenceEquals( comparison, LiveComparison ) && Equals( filter, _navigation.Changes.Filter.SelectedItem ) && query == ( _navigation.Changes.Query.Text ?? "" ) &&
                          ( scope != ReviewBatchScope.SelectedFile || _liveChange is { } selected && comparison.FileOf( selected ) == file ) &&
                          ( scope != ReviewBatchScope.SelectedChanges || SelectedVisibleChanges().SequenceEqual( selection ) ) && ReviewBatchUnavailable( scope ) is null;
    } );

    private async Task CommitReviewBatchAsync( EditingSession session, ReviewBatchPreview preview, LatestOperation.Ticket work )
    {
        ReviewBatchResult result;
        try
        {
            using var gate = _inputGate.Lock( _correction.After, _navigation.Changes );
            GlobalStatus.Text = UiText.ProcessingReviewAction;
            result = await session.AcceptBatchAsync( preview, work.Token );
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
        FilterLiveChanges();
        UpdateLiveCorrection();
        UpdateFileCommands();
        GlobalStatus.Text = result.NewDecisions == 0 ? UiText.ReviewBatchAlreadyReviewed :
            UiText.Format( UiText.ReviewBatchAccepted, result.NewDecisions, result.AlreadyReviewed );
    }

    private static readonly ( string Id, ReviewBatchScope Scope )[] ReviewBatchCommands = [
        ( "accept-file", ReviewBatchScope.SelectedFile ), ( "accept-visible", ReviewBatchScope.VisibleQueue ),
        ( "batch-whole-book", ReviewBatchScope.WholeBook ), ( "batch-selected", ReviewBatchScope.SelectedChanges )
    ];

    private void UpdateReviewBatchAvailability()
    {
        foreach ( var ( id, scope ) in ReviewBatchCommands )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = ReviewBatchUnavailable( scope ) is null;
            }
        }
    }
}
