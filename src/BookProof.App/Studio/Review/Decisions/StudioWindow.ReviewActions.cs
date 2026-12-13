using Vipl.BookProof.Review;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept, a command run that reads the comparison and the session when it starts.
    private readonly LatestOperation _reviewActions = new();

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
        if ( advance )
        {
            await FollowQueueAsync( cursor );
        }
    } );

    private Task FollowQueueAsync( ReviewQueueCursor cursor )
    {
        var queue = _navigation.Changes.Results;
        queue.SelectedItem = cursor.After( queue.Items.OfType<TextChange>().ToArray(), _liveChange );
        return RevealQueueSelectionAsync();
    }

    private Task RevealQueueSelectionAsync()
    {
        var list = _navigation.Changes.Results;
        if ( list.SelectedItem is not null )
        {
            list.ScrollIntoView( list.SelectedItem );
        }
        return SelectedChangeTask;
    }

    private void UpdateReviewCommandAvailability()
    {
        UpdateCommandAvailability( _changeNavigationCommands );
        UpdateCommandAvailability( _decisionCommands );
    }
}
