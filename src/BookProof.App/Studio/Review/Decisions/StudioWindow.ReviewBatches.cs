namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _reviewBatches = new();

    private void RegisterReviewBatchCommands()
    {
        _commandRouter.Register( "accept-file", () => AcceptReviewBatchAsync( ReviewBatchScope.SelectedFile ), () => ReviewBatchUnavailable( ReviewBatchScope.SelectedFile ) );
        _commandRouter.Register( "accept-visible", () => AcceptReviewBatchAsync( ReviewBatchScope.VisibleQueue ), () => ReviewBatchUnavailable( ReviewBatchScope.VisibleQueue ) );
        _correction.After.TextChanged += ( _, _ ) => UpdateReviewBatchAvailability();
    }

    private string? ReviewBatchUnavailable( ReviewBatchScope scope )
    {
        if ( _liveComparison is null || _navigation.Changes.Results.ItemCount == 0 )
            return UiText.NoChangesMatchTheCurrentFilters;
        if ( !_analysis.IsComparisonCurrent( Session.Project ) )
            return UiText.ReviewBatchChanged;
        if ( scope == ReviewBatchScope.SelectedFile && ( _liveChange is null || _liveComparison.FileOf( _liveChange ) is null ) )
            return UiText.ReviewBatchSelectFile;
        return _liveChange is not null && _correction.After.Text != _liveChange.AfterText ? UiText.ReviewBatchPendingCorrection : null;
    }

    private Task AcceptReviewBatchAsync( ReviewBatchScope scope ) => _reviewBatches.RunAsync( async work =>
    {
        var reason = ReviewBatchUnavailable( scope );
        if ( reason is not null || _liveComparison is not { } comparison )
        {
            GlobalStatus.Text = reason ?? UiText.ChangeTypesUnavailable;
            return;
        }

        var session = Session;
        var file = _liveChange is { } change ? comparison.FileOf( change ) : null;
        var visible = _navigation.Changes.Results.Items.OfType<TextChange>().ToImmutableArray();
        var preview = session.PreviewAcceptBatch( comparison, visible, scope, file );
        var filter = _navigation.Changes.Filter.SelectedItem;
        var query = _navigation.Changes.Query.Text ?? "";
        var filters = UiText.Format( UiText.ReviewBatchFilters, filter, string.IsNullOrEmpty( query ) ? UiText.ReviewBatchNoSearch : query, ContentScopeLabel( comparison.Options.Scope ) );
        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( session, Session ) && session.ChangeVersion == preview.Version &&
            ReferenceEquals( comparison, _liveComparison ) && Equals( filter, _navigation.Changes.Filter.SelectedItem ) && query == ( _navigation.Changes.Query.Text ?? "" ) &&
            ( scope != ReviewBatchScope.SelectedFile || _liveChange is { } selected && comparison.FileOf( selected ) == file ) && ReviewBatchUnavailable( scope ) is null;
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

    private void UpdateReviewBatchAvailability()
    {
        foreach ( var ( id, scope ) in new[]
        {
            ( "accept-file", ReviewBatchScope.SelectedFile ), ( "accept-visible", ReviewBatchScope.VisibleQueue )
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = ReviewBatchUnavailable( scope ) is null;
            }
        }
    }
}
