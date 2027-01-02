using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>The active document, comparison panel and navigation operations shared by search hosts.</summary>
public interface IFindPanelHost : ISearchResultHost
{
    EditingSession Session { get; }
    bool HasComparison { get; }

    Comparison? CurrentComparison( EditingSession session );

    FindSession? ActiveFind { get; }
    bool Closed { get; }
    bool Writing { get; }
    bool PanelSelected { get; }

    IDisposable ReportSearch( Action cancel );

    void FilterChanges( string query );

    object? ChangeFilter { get; }

    ( string Title, string Detail ) Describe( TextChange change );

    void UpdateCommands( IEnumerable<string> ids );
}

/// <summary>Coordinates query changes, cancellation and navigation for one Find panel.</summary>
public sealed class FindPanelController( IFindPanelHost host, DocumentSearch search, FindPanel panel )
{
    private readonly ChangeQueryLink _changeQuery = new();
    private readonly SuppressionScope _navigatingFind = new();

    private readonly record struct SearchContext( long Version, BookSide Side, string? Path, bool Pdf, FindScope Scope, bool Rendered, SourceSearchOptions Settings );

    private SearchContext? _findContext;
    private ImmutableArray<string> _keptCommands = [];

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    private FindSession? ActiveFind => host.ActiveFind;

    private SearchContext FindContext => new( Session.ChangeVersion, State.ActiveSide, State.ActivePath, State.PdfFocused, panel.Scope, panel.Rendered, panel.Settings );

    public Task Pending => ActiveFind?.Pending ?? Task.CompletedTask;

    public void Register<T>( CommandRegistry<T> router, Func<string, string> text, Func<Task> focus,
        FindReplacementActions? editing = null ) where T : ICommandDeclaration
    {
        FindCommands commands = new( () => ActiveFind, text );
        commands.Register( router, focus, RunAsync, MoveAsync, NavigateAsync, editing );
        KeptSearchCommands kept = new( () => ActiveFind, () => panel.Search );
        _keptCommands = kept.Register( router, Keep, () => ChooseKeptAsync( focus ) );
    }

    private void Keep()
    {
        if ( ActiveFind is not { } find || panel.Search is not { } currentSearch )
            return;
        find.Keep( currentSearch );
        UpdateKept();
    }

    private async Task ChooseKeptAsync( Func<Task> focus )
    {
        if ( ActiveFind is not { } find )
            return;
        await focus();
        if ( host.Closed || !ReferenceEquals( ActiveFind, find ) )
            return;
        panel.OpenKept( find.Kept, Show, keptSearch =>
        {
            find.Forget( keptSearch );
            UpdateKept();
        } );
        return;

        void Show( KeptSearch keptSearch )
        {
            // The menu stays open over a change of project, whose searches are its own.
            if ( host.Closed || !ReferenceEquals( ActiveFind, find ) )
                return;
            Restore( keptSearch );
        }
    }

    /// <summary>Restore the options and run the final query once, ignoring intermediate control changes.</summary>
    public void Restore( KeptSearch searchState )
    {
        using ( _navigatingFind.Enter() )
        {
            panel.Show( searchState );
        }
        Queue( true );
        UpdateKept();
    }

    private void UpdateKept() => host.UpdateCommands( _keptCommands );

    private Task RunAsync()
    {
        Queue( true );
        return Pending;
    }

    public async Task<int?> ListReferencesAsync( string name, Func<Task> focus )
    {
        if ( ActiveFind is not { } find || Session.Project.After is not { } book )
            return null;
        await focus();
        if ( !Current() )
            return null;
        panel.FocusRevisionSource( name );
        Queue( true );
        // Changing scope and representation can queue another pass for this same file.
        Task pending;
        do
        {
            pending = find.Pending;
            await pending;
        }
        while ( Current() && !ReferenceEquals( pending, find.Pending ) );

        return Current() && find.Current is not null && panel.Query == name && panel is { Scope: FindScope.Revision, Rendered: false }
            ? panel.Results.ItemCount : null;

        bool Current() => !host.Closed && ReferenceEquals( ActiveFind, find ) && ReferenceEquals( Session.Project.After, book );
    }

    /// <summary>Follows the panel and the queue of changes.</summary>
    public void Attach( ComboBox changeFilter, TextBox changeQuery, Action<string> execute )
    {
        panel.Attach( () =>
        {
            Queue( true );
            UpdateKept();
        }, execute );
        changeFilter.SelectionChanged += ( _, _ ) =>
        {
            if ( panel.Scope == FindScope.Changes )
            {
                changeFilter.AfterDropDownCloses( () => Queue( true ) );
            }
        };
        changeQuery.TextChanged += ( _, _ ) =>
        {
            var text = changeQuery.Text ?? "";
            if ( _changeQuery.Accept( panel.Scope, text ) )
            {
                panel.Query = text;
            }
        };
    }

    /// <summary>F3 moves through the results wherever the focus is in a window of the workspace.</summary>
    public void AttachKeys( Control window, Action<string> execute )
    {
        window.AddHandler( InputElement.KeyDownEvent, MoveThroughResults, RoutingStrategies.Tunnel, true );
        return;

        void MoveThroughResults( object? sender, KeyEventArgs e )
        {
            if ( e.Key != Key.F3 || string.IsNullOrEmpty( panel.Query ) )
                return;
            e.Handled = true;
            execute( e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? FindCommands.Previous : FindCommands.Next );
        }
    }

    public void Reset()
    {
        _changeQuery.Reset();
        _findContext = null;
        panel.ShowResults( [], NavigationText.SelectASearchTargetAndEnterText );
        UpdateKept();
    }

    public void Queue( bool force = false )
    {
        if ( host.Closed || _navigatingFind.Suppressed || ActiveFind is not { } find )
            return;
        if ( !force && ( _findContext == FindContext || !host.PanelSelected ) )
            return;
        panel.UpdateOptions();
        _findContext = FindContext;
        var request = new SearchRequest( State.ActiveSide, State.ActivePath, State.PdfFocused, panel.Scope, panel.Rendered, panel.Settings, panel.Query );
        find.Queue( ct => RunFindAsync( find, request, ct ), snapshot => ShowFindResults( snapshot, request ) );
    }

    private async Task<SearchSnapshot?> RunFindAsync( FindSession find, SearchRequest request, CancellationToken ct )
    {
        using var report = host.ReportSearch( find.Cancel );
        try
        {
            panel.ShowResults( [], NavigationText.SearchingLocalProcessing );
            if ( request.Query.Length == 0 )
            {
                if ( request.Scope == FindScope.Changes )
                {
                    _changeQuery.Apply( "", host.FilterChanges );
                }

                panel.ShowResults( [], EmptyFindStatus() );
                return null;
            }

            await Task.Delay( host.DelayMilliseconds, ct );
            ct.ThrowIfCancellationRequested();
            if ( request.Scope != FindScope.Changes )
                return await search.FindAsync( Session, request, ct );
            if ( SearchSnapshot.ForChanges( Session, host.CurrentComparison, ControlsText.Changes ) is not { } snapshot )
            {
                panel.ShowResults( [], host.HasComparison ? NavigationText.SearchResultsChangedRunFindAgain : NavigationText.FindChangesNeedComparison );
                return null;
            }
            _changeQuery.Apply( request.Query, host.FilterChanges );
            return snapshot;
        }
        catch ( OperationCanceledException )
        {
            return null;
        }
        catch ( Exception ex )
        {
            var failure = host.Failure( ex, NavigationText.Find, NavigationText.SearchFailed );
            if ( !ct.IsCancellationRequested && !host.Closed && failure is not null )
            {
                panel.ShowResults( [], failure );
            }
            return null;
        }
    }

    private void ShowFindResults( SearchSnapshot snapshot, SearchRequest request )
    {
        if ( request.Scope == FindScope.Changes )
        {
            var changes = FindResults.Rows( host.Changes, host.Describe );
            var filter = host.ChangeFilter;
            panel.ShowResults( changes, ControlsText.Format( NavigationText.FindChangesStatus, filter, changes.Length ) );
            return;
        }

        var rows = FindResults.SourceRows( snapshot.Result );
        var ( status, details ) = FindResults.Summary( snapshot, rows.Length, request.Rendered, request.Settings );
        panel.ShowResults( rows, status, details );
    }

    private async Task MoveAsync( int direction )
    {
        if ( ActiveFind is not { } find )
            return;
        var pending = find.Pending;
        await pending;
        if ( host.Closed || !ReferenceEquals( ActiveFind, find ) || !ReferenceEquals( pending, find.Pending ) )
            return;
        if ( find.Current is null || !panel.MoveSelection( direction ) )
        {
            Queue( true );
            if ( await find.ResultAsync() is null || host.Closed || !ReferenceEquals( ActiveFind, find ) || !panel.MoveSelection( direction ) )
                return;
        }
        await NavigateAsync();
    }

    private async Task NavigateAsync()
    {
        if ( host.Writing || panel.Selected is not { } result )
            return;
        if ( ActiveFind?.Current is not { } snapshot )
        {
            Queue( true );
            return;
        }
        var navigating = _navigatingFind.Enter();
        try
        {
            switch ( result.Target )
            {
                case SourceSearchMatch hit:
                    await host.OpenMatchAsync( hit, snapshot.Books );
                    return;
                case TextChange change:
                    await PlaceNavigation.OpenChangeAsync( host, change, () => ReferenceEquals( ActiveFind?.Current, snapshot ), () =>
                    {
                        Queue( true );
                        host.Report( NavigationText.SearchResultsChangedRunFindAgain );
                    } );
                    break;
            }
        }
        finally
        {
            navigating.Dispose();
            _findContext = FindContext;
        }
    }

    private string EmptyFindStatus()
    {
        var target = panel.Scope switch
        {
            FindScope.Changes => ControlsText.Changes,
            FindScope.Revision => NavigationText.RevisionEpubTarget,
            _ => ControlsText.Format( NavigationText.FindCurrentDocumentTarget, State.ActiveSide, State.ActivePath ?? ControlsText.NoBookSelected )
        };
        var changes = panel.Scope == FindScope.Changes;
        var representation = changes ? NavigationText.FindChangeExcerptRepresentation : panel.Rendered ? NavigationText.FindRenderedRepresentation : NavigationText.FindRawRepresentation;
        return ControlsText.Format( NavigationText.FindEnterTextStatus, target, representation, changes ? NavigationText.IgnoreCase : FindPanel.DescribeSettings( panel.Settings ) );
    }
}
