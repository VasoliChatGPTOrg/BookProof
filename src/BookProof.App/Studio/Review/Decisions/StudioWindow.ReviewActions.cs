namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept, a command run that reads the comparison and the session when it starts.
    private readonly LatestOperation _reviewActions = new();

    private void RegisterReviewActionCommands()
    {
        foreach ( var ( id, action ) in new[]
        {
            ( "accept", ChangeReviewAction.AcceptRevision ),
            ( "restore", ChangeReviewAction.RestoreOriginal ),
            ( "apply-next", ChangeReviewAction.ApplyCorrection )
        } )
        {
            _commandRouter.Register( id, () => ApplyReviewActionAsync( action ),
                () => VisibleChangeUnavailable() ?? ( action != ChangeReviewAction.AcceptRevision ? DraftPolicy.RevisionChangeBlocked( Session.Buffers ) : null ) );
        }
    }

    private Task ApplyReviewActionAsync( ChangeReviewAction action ) => _reviewActions.RunAsync( async work =>
    {
        if ( LiveComparison is not { } comparison || _liveChange is not { } change )
            return;
        var session = Session;
        var correction = _correction.After.Text ?? "";
        GlobalStatus.Text = UiText.ProcessingReviewAction;
        var result = await session.ReviewChangeAsync( comparison, change, action, correction, work.Token );
        if ( !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) )
            return;
        var advance = _liveChange?.Fingerprint == change.Fingerprint;
        var cursor = ReviewQueueCursor.Capture( _navigation.Changes.Results.Items.OfType<TextChange>(), change );
        var version = session.ChangeVersion;
        if ( result.ContentChanged )
        {
            await RefreshAfterStructureChangeAsync();
        }
        else
        {
            FilterLiveChanges();
            UpdateLiveCorrection();
            UpdateFileCommands();
        }

        if ( !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) || session.ChangeVersion != version )
            return;

        switch ( action )
        {
            case ChangeReviewAction.AcceptRevision:
                GlobalStatus.Text = result.DecisionChanged ? UiText.RevisionAccepted : UiText.RevisionAlreadyReviewed;
                if ( _liveChange?.Fingerprint == change.Fingerprint )
                    return;
                QueueSelectedChange();
                await SelectedChangeTask;
                return;
            case ChangeReviewAction.RestoreOriginal when result.ContentChanged && !State.RestoredChanges.Contains( change.Fingerprint ):
                State.RestoredChanges.Add( change.Fingerprint );
                FilterLiveChanges();
                break;
            case ChangeReviewAction.RestoreOriginal:
            case ChangeReviewAction.ApplyCorrection:
            default:
                break;
        }

        GlobalStatus.Text = action == ChangeReviewAction.RestoreOriginal ? UiText.OriginalTextRestored :
            result.ContentChanged ? UiText.CorrectionApplied : UiText.CorrectionUnchanged;
        if ( !advance )
            return;
        var queue = _navigation.Changes.Results;
        var visible = queue.Items.OfType<TextChange>().ToArray();
        queue.SelectedItem = cursor.After( visible, _liveChange );
        if ( queue.SelectedItem is not null )
        {
            queue.ScrollIntoView( queue.SelectedItem );
        }

        await SelectedChangeTask;
    } );

    private void UpdateReviewCommandAvailability()
    {
        foreach ( var id in new[] { "accept", "reviewed", "restore", "apply-next" } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = CommandUnavailable( id ) is null;
            }
        }

        UpdateReviewBatchAvailability();
    }
}
