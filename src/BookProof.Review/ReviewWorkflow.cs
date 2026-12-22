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

    void Refilter( bool selectFirst = true );

    void UpdateFiles();

    void RefreshCommands( ImmutableArray<string> ids );

    void RefreshDecisions();

    Task RefreshDocumentAsync();

    Task RevealAsync( bool reselect );
}

/// <summary>Runs decisions against the captured book and restores the queue cursor only while that book remains active.</summary>
public sealed class ReviewWorkflow( IReviewWorkspaceHost host, Func<string, string> text ) : IDisposable
{
    // Session: kept, a command run that reads the comparison and the session when it starts.
    private readonly LatestOperation _reviewActions = new();
    // Session: kept, a command run that reads the comparison and the session when it starts.
    private readonly LatestOperation _reviewBatches = new();

    private ImmutableArray<string> _navigation = [];
    private ImmutableArray<string> _decisions = [];

    public void RegisterFilters<T>( CommandRegistry<T> router, Func<string?> unavailable ) where T : ICommandDeclaration
    {
        router.Register( [ "review-filter-all", "review-filter-pending", "review-filter-reviewed", "review-filter-skipped", "review-filter-restored" ],
            id =>
        {
            var value = ReviewFilterFor( id );
            host.Changes.Filter.SelectedItem = host.Changes.Filter.Items.OfType<ViewChoice<ChangeFilter>>().Single( item => item.Value == value );
        },
            _ => unavailable() );
        // The status filter's own command opens the same choice the menu entries set.
        router.Register( "change-status-filter", () => host.Changes.Filter.IsDropDownOpen = true, unavailable );
    }

    private static ChangeFilter ReviewFilterFor( string id ) => id switch
    {
        "review-filter-pending" => ChangeFilter.Pending,
        "review-filter-reviewed" => ChangeFilter.Reviewed,
        "review-filter-skipped" => ChangeFilter.Skipped,
        "review-filter-restored" => ChangeFilter.Restored,
        _ => ChangeFilter.All
    };

    public bool? FilterState( string id ) =>
        id.StartsWith( "review-filter-", StringComparison.Ordinal ) && host.Changes.Filter.SelectedItem is ViewChoice<ChangeFilter> selected
            ? ReviewFilterFor( id ) == selected.Value : null;

    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
    {
        ChangeQueueCommands queue = new( () => host.Decisions, CurrentReviewQueue, text );
        _navigation = queue.Register( router, SelectAsync, Status, () => host.Refilter(), RefreshAsync );
        ComparisonCommands options = new( () => host.Decisions, text );
        options.Register( router, host.RefreshDocumentAsync, ( id, value ) => host.Report( ComparisonOptionsMenu.Applied( id, value ) ) );
        ReviewCommands decisions = new( () => host.Decisions, CurrentReviewQueue, text );
        _decisions = decisions.Register( router, ApplyAsync, AcceptBatchAsync );
        host.Correction.After.TextChanged += DecisionChanged;
        host.Changes.Results.SelectionChanged += DecisionChanged;
    }

    private void DecisionChanged( object? sender, EventArgs args ) => host.RefreshCommands( _decisions );

    public void RefreshAvailability()
    {
        host.RefreshCommands( _navigation );
        host.RefreshCommands( _decisions );
    }

    private Task SelectAsync( int index )
    {
        host.Changes.Results.SelectedIndex = index;
        return RevealSelectionAsync();
    }

    private void Status( string message, int? number ) =>
        host.Report( number is { } value ? ControlsText.Format( message, value ) : message );

    private Task RefreshAsync( ReviewQueueCursor? cursor )
    {
        host.Refilter( cursor is null );
        host.UpdateFiles();
        return cursor is null ? Task.CompletedTask : FollowQueueAsync( cursor );
    }

    private Task RevealSelectionAsync()
    {
        var list = host.Changes.Results;
        if ( list.SelectedItem is { } selected )
        {
            list.ScrollIntoView( selected );
        }
        return host.RevealAsync( false );
    }

    public void Dispose()
    {
        host.Correction.After.TextChanged -= DecisionChanged;
        host.Changes.Results.SelectionChanged -= DecisionChanged;
        _reviewActions.Dispose();
        _reviewBatches.Dispose();
    }

    private Task ApplyAsync( ChangeReviewAction action ) => _reviewActions.RunAsync( async work =>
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

    private Task FollowQueueAsync( ReviewQueueCursor cursor )
    {
        var queue = host.Changes.Results;
        queue.SelectedItem = cursor.After( queue.Items.OfType<TextChange>().ToArray(), host.Focus );
        return RevealSelectionAsync();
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

    private Task AcceptBatchAsync( ReviewBatchScope scope ) => _reviewBatches.RunAsync( async work =>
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
