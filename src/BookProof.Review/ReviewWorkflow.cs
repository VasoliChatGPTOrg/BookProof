using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Connects the active document and queue to the host's confirmation, input lock and refresh operations.</summary>
public interface IReviewWorkspaceHost
{
    EditingSession Session { get; }
    ReviewSession? Decisions { get; }
    Comparison? Comparison { get; }
    TextChange? Focus { get; }
    bool Current { get; }
    bool Closed { get; }
    ChangesPanel Changes { get; }
    CorrectionPanel Correction { get; }

    Task<bool> ConfirmAsync( ReviewBatchRequest request );

    IDisposable LockInput();

    void Report( string message );

    void UpdateAvailability();

    void Refilter();

    void RefreshDecisions();

    Task RefreshDocumentAsync();

    Task RevealAsync( bool reselect );
}

/// <summary>Runs decisions against the captured book and restores the queue cursor only while that book remains active.</summary>
public sealed class ReviewWorkflow( IReviewWorkspaceHost host, Func<string, string> text ) : IDisposable
{
    private readonly LatestOperation _reviewActions = new();
    private readonly LatestOperation _reviewBatches = new();

    public void Dispose()
    {
        _reviewActions.Dispose();
        _reviewBatches.Dispose();
    }

    public Task ApplyAsync( ChangeReviewAction action ) => _reviewActions.RunAsync( async work =>
    {
        if ( host.Comparison is not { } comparison || host.Focus is not { } change )
            return;
        var session = host.Session;
        var correction = host.Correction.After.Text ?? "";
        host.Report( ReviewText.ProcessingReviewAction );
        var result = await session.ReviewChangeAsync( comparison, change, action, correction, work.Token );
        if ( !work.IsCurrent || host.Closed || !ReferenceEquals( session, host.Session ) )
            return;
        var advance = host.Focus?.Fingerprint == change.Fingerprint;
        var cursor = ReviewQueueCursor.Capture( host.Changes.Results.Items.OfType<TextChange>(), change );
        var version = session.ChangeVersion;
        if ( result.ContentChanged )
        {
            await host.RefreshDocumentAsync();
        }
        else
        {
            host.RefreshDecisions();
        }

        if ( !work.IsCurrent || host.Closed || !ReferenceEquals( session, host.Session ) || session.ChangeVersion != version )
            return;

        switch ( action )
        {
            case ChangeReviewAction.AcceptRevision:
                host.Report( result.DecisionChanged ? ReviewText.RevisionAccepted : ReviewText.RevisionAlreadyReviewed );
                if ( host.Focus?.Fingerprint == change.Fingerprint )
                    return;
                await host.RevealAsync( true );
                return;
            case ChangeReviewAction.RestoreOriginal when result.ContentChanged && !session.Workspace.RestoredChanges.Contains( change.Fingerprint ):
                session.Workspace.RestoredChanges.Add( change.Fingerprint );
                host.Refilter();
                break;
            case ChangeReviewAction.RestoreOriginal:
            case ChangeReviewAction.ApplyCorrection:
            default:
                break;
        }

        host.Report( action == ChangeReviewAction.RestoreOriginal ? ReviewText.OriginalTextRestored :
            result.ContentChanged ? ReviewText.CorrectionApplied : ReviewText.CorrectionUnchanged );
        if ( advance )
        {
            await FollowQueueAsync( cursor );
        }
    } );

    public Task FollowQueueAsync( ReviewQueueCursor cursor )
    {
        var queue = host.Changes.Results;
        queue.SelectedItem = cursor.After( queue.Items.OfType<TextChange>().ToArray(), host.Focus );
        return host.RevealAsync( false );
    }

    public ReviewQueue CurrentReviewQueue()
    {
        var changes = host.Changes;
        return new( host.Comparison,
            host.Current,
            host.Focus,
            host.Correction.After.Text,
            changes.Filter.SelectedIndex,
            changes.Query.Text ?? "",
            changes.Results.ItemCount,
            changes.Results.Items.OfType<TextChange>(),
            changes.Results.SelectedItems?.OfType<TextChange>() ?? [],
            changes.Results.SelectedIndex );
    }

    public Task AcceptBatchAsync( ReviewBatchScope scope ) => _reviewBatches.RunAsync( async work =>
    {
        var queue = CurrentReviewQueue();
        if ( host.Decisions is not { } decisions || decisions.Prepare( queue, scope ) is not { } approval )
        {
            host.Report( queue.Unavailable( scope, text ) ?? ReviewText.ChangeTypesUnavailable );
            return;
        }

        var session = host.Session;
        var preview = approval.Preview;
        var content = ChangeTypeText.Scope( preview.Options.Scope );
        var filters = scope == ReviewBatchScope.WholeBook
            ? ControlsText.Format( ReviewText.ReviewBatchWholeBookFilters, content, queue.VisibleCount )
            : ControlsText.Format( ReviewText.ReviewBatchFilters, host.Changes.Filter.SelectedItem, string.IsNullOrEmpty( queue.Query ) ? ReviewText.ReviewBatchNoSearch : queue.Query, content );
        if ( !await host.ConfirmAsync( new( preview, filters, session.CaptureChanges().Drafts.Length ) ) )
            return;
        if ( host.Closed || !ReferenceEquals( session, host.Session ) )
            return;
        if ( !work.IsCurrent || !ReferenceEquals( decisions, host.Decisions ) )
        {
            host.Report( text( "ReviewBatchChanged" ) );
            return;
        }

        ReviewBatchResult? result;
        try
        {
            using var gate = host.LockInput();
            host.Report( ReviewText.ProcessingReviewAction );
            result = await decisions.AcceptAsync( approval, CurrentReviewQueue(), work.Token );
        }
        finally
        {
            if ( !host.Closed && ReferenceEquals( session, host.Session ) )
            {
                host.UpdateAvailability();
            }
        }
        if ( !work.IsCurrent || host.Closed || !ReferenceEquals( session, host.Session ) )
            return;
        if ( result is null )
        {
            host.Report( text( "ReviewBatchChanged" ) );
            return;
        }

        host.RefreshDecisions();
        host.Report( result.NewDecisions == 0 ? ReviewText.ReviewBatchAlreadyReviewed :
            ControlsText.Format( ReviewText.ReviewBatchAccepted, result.NewDecisions, result.AlreadyReviewed ) );
    } );
}
