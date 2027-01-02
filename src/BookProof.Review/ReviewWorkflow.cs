using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Connects the review to the open book, its comparison, the commands and the workspace around the list of changes.</summary>
public interface IReviewWorkspaceHost
{
    EditingSession Session { get; }
    WorkspaceState State { get; }
    ReviewSession? Decisions { get; }
    ReviewAnalysis Analysis { get; }

    /// <summary>The comparison that the workspace shows, with the drafts of the last typing pause when there are any (#739).</summary>
    Comparison? Comparison { get; }

    /// <summary>Whether that comparison has every draft in it.</summary>
    bool ComparesDrafts { get; }

    ChangesPanel Changes { get; }
    bool Closed { get; }
    SuppressionScope Rendering { get; }
    IReadOnlyDictionary<string, List<Control>> Commands { get; }

    /// <summary>What the analysis of the open drafts found, or null while there is none.</summary>
    string? DraftSummary { get; }

    Button Command( string id, string label, string icon, bool primary );

    string? Shortcut( string id );

    Task<bool> ConfirmAsync( ReviewBatchRequest request );

    IDisposable LockInput( params Control[] controls );

    void Report( string message );

    void Announce( string message );

    /// <summary>The PDF verification of the selected change, and whether an earlier one no longer applies to it.</summary>
    ( PdfVerification? Current, bool Stale ) ReadVerification();

    void ShowDetails( string? details );

    void UpdateFiles();

    void RefreshCommands( ImmutableArray<string> ids );

    Task RefreshAfterStructureChangeAsync();

    void Navigate();

    Task RevealAsync( bool reselect );
}

/// <summary>Runs decisions against the captured book and restores the queue cursor only while that book remains active.</summary>
public sealed partial class ReviewWorkflow( IReviewWorkspaceHost host, INameScope names, Func<string, string> text, Action? refreshOptions = null ) : IDisposable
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
        _navigation = queue.Register( router, SelectAsync, Status, () => Refilter(), RefreshAsync );
        ComparisonCommands options = new( () => host.Decisions, text );
        options.Register( router,
            host.RefreshAfterStructureChangeAsync,
            ( id, value ) => host.Report( ComparisonOptionsMenu.Applied( id, value ) ),
            host.Analysis,
            () =>
        {
            refreshOptions?.Invoke();
            ShowCurrency();
        } );
        ReviewCommands decisions = new( () => host.Decisions, CurrentReviewQueue, text );
        _decisions = decisions.Register( router, ApplyAsync, AcceptBatchAsync );
        Correction.After.TextChanged += DecisionChanged;
        host.Changes.Results.SelectionChanged += DecisionChanged;
    }

    private void DecisionChanged( object? sender, EventArgs args ) => host.RefreshCommands( _decisions );

    private void RefreshAvailability()
    {
        host.RefreshCommands( _navigation );
        host.RefreshCommands( _decisions );
        host.RefreshCommands( ComparisonTools.ResultCommands );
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
        Refilter( cursor is null );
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
        Correction.After.TextChanged -= DecisionChanged;
        host.Changes.Results.SelectionChanged -= DecisionChanged;
        _reviewActions.Dispose();
        _reviewBatches.Dispose();
    }

    private Task ApplyAsync( ChangeReviewAction action ) => _reviewActions.RunAsync( async work =>
    {
        if ( _listed is not { } comparison || Selected is not { } change )
            return;
        var session = host.Session;
        var correction = Correction.After.Text ?? "";
        host.Report( ReviewText.ProcessingReviewAction );
        var result = await session.ReviewChangeAsync( comparison, change, action, correction, work.Token );
        if ( !work.IsCurrent || host.Closed || !ReferenceEquals( session, host.Session ) )
            return;
        var advance = Selected?.Fingerprint == change.Fingerprint;
        var cursor = ReviewQueueCursor.Capture( host.Changes.Results.Items.OfType<TextChange>(), change );
        var version = session.ChangeVersion;
        if ( result.ContentChanged )
        {
            await host.RefreshAfterStructureChangeAsync();
        }
        else
        {
            ShowDecisions();
        }

        if ( !work.IsCurrent || host.Closed || !ReferenceEquals( session, host.Session ) || session.ChangeVersion != version )
            return;

        switch ( action )
        {
            case ChangeReviewAction.AcceptRevision:
                host.Report( result.DecisionChanged ? ReviewText.RevisionAccepted : ReviewText.RevisionAlreadyReviewed );
                if ( Selected?.Fingerprint == change.Fingerprint )
                    return;
                await host.RevealAsync( true );
                return;
            case ChangeReviewAction.RestoreOriginal when result.ContentChanged && !session.Workspace.RestoredChanges.Contains( change.Fingerprint ):
                session.Workspace.RestoredChanges.Add( change.Fingerprint );
                Refilter();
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

    private void ShowDecisions()
    {
        Refilter();
        host.UpdateFiles();
    }

    private Task FollowQueueAsync( ReviewQueueCursor cursor )
    {
        var queue = host.Changes.Results;
        queue.SelectedItem = cursor.After( queue.Items.OfType<TextChange>().ToArray(), Selected );
        return RevealSelectionAsync();
    }

    public ReviewQueue CurrentReviewQueue()
    {
        var changes = host.Changes;
        return new( _listed,
            Current,
            Selected,
            Correction.After.Text,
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
            using var gate = host.LockInput( Correction.After, host.Changes );
            host.Report( ReviewText.ProcessingReviewAction );
            result = await decisions.AcceptAsync( approval, CurrentReviewQueue(), work.Token );
        }
        finally
        {
            if ( !host.Closed && ReferenceEquals( session, host.Session ) )
            {
                host.UpdateFiles();
                RefreshAvailability();
            }
        }
        if ( !work.IsCurrent || host.Closed || !ReferenceEquals( session, host.Session ) )
            return;
        if ( result is null )
        {
            host.Report( text( "ReviewBatchChanged" ) );
            return;
        }

        ShowDecisions();
        host.Report( result.NewDecisions == 0 ? ReviewText.ReviewBatchAlreadyReviewed :
            ControlsText.Format( ReviewText.ReviewBatchAccepted, result.NewDecisions, result.AlreadyReviewed ) );
    } );
}
