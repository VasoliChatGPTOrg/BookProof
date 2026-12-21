using Avalonia.Input;
using Avalonia.Interactivity;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly DocumentSearch _search;
    private readonly FindPanel _findPanel;

    private FindSession? ActiveFind => SessionParticipants?.Find<FindSession>();

    private ReplacementSession? Replacements => SessionParticipants?.Find<ReplacementSession>();

    private void EnsureFindPaneSpace() => EnsureBottomToolSpace( WorkspaceDockingState.FindPane, "Panel.FindMinimumHeight" );

    private void AttachFindActions()
    {
        FindController.Attach( _navigation.Changes.Filter, _navigation.Changes.Query, StartCommand );
        WaitWhenIdle( () => FindController.Pending );
        var tabs = _document.Tools;
        tabs.SelectionChanged += ( _, e ) =>
        {
            if ( !ReferenceEquals( e.Source, tabs ) || !ToolPaneSelected( "find" ) )
                return;
            EnsureFindPaneSpace();
            QueueFind( true );
        };
        AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( e.Key != Key.F3 || string.IsNullOrEmpty( _findPanel.Query ) )
                return;
            e.Handled = true;
            await ExecuteAsync( e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? FindCommands.Previous : FindCommands.Next );
        } ),
            RoutingStrategies.Tunnel,
            true );
    }

    private void ResetFindForSession()
    {
        FindController.Reset();
        if ( Replacements is { } replacements )
        {
            replacements.UndoChanged += UpdateReplacementUndo;
        }
        UpdateReplacementUndo();
    }

    private FindPanelController FindController => field ??= new( new FindHost( this ), _search, _findPanel );

    private void QueueFind( bool force = false ) => FindController.Queue( force );

    /// <summary>Searches the changed document again while the find pane is the one shown.</summary>
    private void RefreshShownFind()
    {
        if ( ToolPaneSelected( "find" ) )
        {
            QueueFind( true );
        }
    }

    private sealed class FindHost( StudioWindow window ) : IFindPanelHost, IPlaceNavigationHost
    {
        public EditingSession Session => window.Session;

        public ReviewAnalysis Analysis => window._analysis;

        public FindSession? ActiveFind => window.ActiveFind;

        public bool Closed => window._closed;

        public bool Writing => window.FileWriteInProgress;

        public bool PanelSelected => window.ToolPaneSelected( "find" );

        public int DelayMilliseconds => window.Options.Timing.FindMilliseconds;

        public IDisposable ReportSearch( Action cancel ) => window.Work.Begin( WorkKind.Searching, UiText.WorkSearching, cancel );

        public string? Failure( Exception exception ) => window.OperationFailure( exception, NavigationText.Find, UiText.SearchFailed );

        public void FilterChanges( string query )
        {
            window._navigation.Changes.Query.Text = query;
            window.FilterLiveChanges();
        }

        public IEnumerable<TextChange> Changes => window._navigation.Changes.Results.Items.OfType<TextChange>();

        public object? ChangeFilter => window._navigation.Changes.Filter.SelectedItem;

        public ( string Title, string Detail ) Describe( TextChange change ) => ChangeDescriptions.SearchLabel( change, window.Session.Project.Options.Scope );

        public Task FocusChangesAsync() => window.FocusToolAsync( WorkspaceDockingState.ChangesPane );

        public void SelectChange( TextChange change ) => window._navigation.Changes.Results.SelectedItem = change;

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public EditingSession? AvailableSession => Closed ? null : Session;

        public void ClearChangeQuery()
        {
            if ( string.IsNullOrEmpty( window._navigation.Changes.Query.Text ) )
                return;
            window._navigation.Changes.Query.Text = "";
            window.FilterLiveChanges( false );
        }

        public void SearchFailed( Exception exception ) => Report( window.OperationFailure( exception, NavigationText.SearchEverywhere, UiText.SearchFailed ) ?? UiText.SearchFailed );

        public void Unavailable() => Report( UiText.SearchEverywherePlaceUnavailable );

        public void ChangeHidden() => Report( UiText.SearchEverywhereChangeHidden );

        public Task OpenLocationAsync( DocumentLocation location, Func<bool> current ) => window.OpenExplorerLocationAsync( location, current );

        public Task OpenMatchAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book>? books ) => window.NavigateSourceMatchAsync( hit, books );
    }

    private async Task NavigateSourceMatchAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book>? searchedBooks )
    {
        SearchMatchNavigation navigation = new( () => _closed ? null : Session, OpenExplorerLocationAsync );
        if ( await navigation.OpenAsync( hit, searchedBooks, Linked.SelectCodeMatch, SelectRenderedMatch ) is { } message )
        {
            GlobalStatus.Text = message;
        }
    }

    private void SelectRenderedMatch( SourceBuffer buffer, DocumentSelection selection, DocumentViewState view )
    {
        var side = buffer.Side;
        var path = buffer.Path;
        Linked.SelectRenderedMatch( buffer, selection, view );
        if ( selection.Active.BlockIndex is { } block )
        {
            StyleSelection = new( side, path, block, buffer.Revision );
            UpdateStyleInspector();
        }
        StoreReading( new( selection.Active ) );
        SuppressBookRevealReads( side );
        NavigationChanged( side, false, true );
        UpdateDocumentStatus();
    }

    private async Task<ReplacementQuery?> ReplacementQueryAsync()
    {
        if ( ActiveFind is not { } find || await find.ResultAsync() is not { } snapshot || !ReferenceEquals( ActiveFind, find ) )
            return null;
        return new( snapshot.Result.Matches, snapshot.Complete, _findPanel.Selected?.Target as SourceSearchMatch );
    }

    private void UpdateReplacementUndo()
    {
        if ( _actionsAttached )
        {
            UpdateCommandAvailability( [ FindCommands.Undo ] );
        }
    }

    private Task FocusFindAsync() => FocusToolAsync( WorkspaceDockingState.FindPane );

    private void RegisterFindCommands()
    {
        SessionViews.Add( ResetFindForSession, RefreshShownFind );
        ReplacementWorkflow editing = new( () => _closed ? null : Replacements,
            ReplacementQueryAsync,
            () => _findPanel.Replacement,
            plan => DialogViewWindow.ShowAsync<bool>( this, new ReplacementPreviewDialog( plan ) ),
            RefreshAfterStructureChangeAsync,
            message =>
            {
                QueueFind( true );
                GlobalStatus.Text = message;
            } );
        FindController.Register( _commandRouter, UiText.Lookup, FocusFindAsync,
            new( editing.PreviewAsync, () => editing.CanUndo, editing.UndoAsync ) );
    }
}
