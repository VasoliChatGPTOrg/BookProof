using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Navigation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.ReviewEngine;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly DocumentSearch _search;
    private readonly FindPanel _findPanel;
    private readonly SuppressionScope _syncingChangeSearch = new();

    private string? _findAppliedChangeQuery;

    private FindSession? ActiveFind => _sessionScope?.Find<FindSession>();

    private ReplacementSession? Replacements => _sessionScope?.Find<ReplacementSession>();

    internal Task FindTask => FindController.Pending;

    private void EnsureFindPaneSpace() => EnsureBottomToolSpace( WorkspaceDockingState.FindPane, "Panel.FindMinimumHeight" );

    private void AttachFindActions()
    {
        _findPanel.Attach( () => QueueFind( true ), StartCommand );
        var tabs = _document.Tools;
        tabs.SelectionChanged += ( _, e ) =>
        {
            if ( !ReferenceEquals( e.Source, tabs ) || !ToolPaneSelected( "find" ) )
                return;
            EnsureFindPaneSpace();
            QueueFind( true );
        };
        _navigation.Changes.Filter.SelectionChanged += ( _, _ ) =>
        {
            if ( _findPanel.Scope == FindScope.Changes )
            {
                _navigation.Changes.Filter.AfterDropDownCloses( () => QueueFind( true ) );
            }
        };
        _navigation.Changes.Query.TextChanged += ( _, _ ) =>
        {
            var text = _navigation.Changes.Query.Text ?? "";
            if ( _findPanel.Scope != FindScope.Changes || _syncingChangeSearch.Suppressed || text == _findAppliedChangeQuery )
                return;
            _findAppliedChangeQuery = text;
            _findPanel.Query = text;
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
        _findAppliedChangeQuery = null;
        FindController.Reset();
        if ( Replacements is { } replacements )
        {
            replacements.UndoChanged += UpdateReplacementUndo;
        }
        UpdateReplacementUndo();
    }

    private FindPanelController FindController => field ??= new( new FindHost( this ), _search, _findPanel );

    private void QueueFind( bool force = false ) => FindController.Queue( force );

    private sealed class FindHost( StudioWindow window ) : IFindPanelHost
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
        public void FilterChanges( string query ) => window.ApplyFindChangeQuery( query );
        public IEnumerable<TextChange> Changes => window._navigation.Changes.Results.Items.OfType<TextChange>();
        public object? ChangeFilter => window._navigation.Changes.Filter.SelectedItem;
        public ( string Title, string Detail ) Describe( TextChange change ) => ChangeDescriptions.SearchLabel( change, window.Session.Project.Options.Scope );
        public Task FocusChangesAsync() => window.FocusToolAsync( WorkspaceDockingState.ChangesPane );
        public void SelectChange( TextChange change ) => window._navigation.Changes.Results.SelectedItem = change;
        public void Report( string message ) => window.GlobalStatus.Text = message;
        public Task OpenMatchAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book> books ) => window.NavigateSourceMatchAsync( hit, books );
    }

    /// <summary>Find in Changes drives the Changes panel filter without echoing that edit back into Find.</summary>
    private void ApplyFindChangeQuery( string query )
    {
        _findAppliedChangeQuery = query;
        using ( _syncingChangeSearch.Enter() )
        {
            _navigation.Changes.Query.Text = query;
            FilterLiveChanges();
        }
    }

    private async Task NavigateSourceMatchAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book>? searchedBooks )
    {
        SearchMatchNavigation navigation = new( () => _closed ? null : Session, ( location, current ) => OpenExplorerLocationAsync( location, current ) );
        if ( await navigation.OpenAsync( hit, searchedBooks, SelectCodeMatch, SelectRenderedMatch ) is { } message )
        {
            GlobalStatus.Text = message;
        }
    }

    private void SelectCodeMatch( SourceSearchMatch hit )
    {
        var editor = Views[ hit.Document.Side ].Editors[ hit.Document.Path ];
        editor.Select( hit.Offset, hit.Length );
        editor.TextArea.Focus();
        Linked.RevealCodeCaret( hit.Document.Side, editor );
    }

    private void SelectRenderedMatch( SourceBuffer buffer, DocumentSelection selection, DocumentViewState view )
    {
        var side = buffer.Side;
        var path = buffer.Path;
        var renderer = view.ActiveSubview;
        using ( _restoringLocations.Enter() )
        {
            if ( Views[ side ].Editors.TryGetValue( path, out var code ) )
            {
                Linked.RestoreCodeSelection( buffer, code, view );
                Linked.RevealCodeCaret( side, code );
                if ( renderer == EditorView.Code )
                {
                    code.TextArea.Focus();
                }
            }
            Linked.HighlightDesignSelection( buffer, true, expandCaretElement: false );
            if ( renderer == EditorView.Design && selection.Active.BlockIndex is { } active && Views[ side ].TryGetDesignBlock( ( path, active ), out var target ) )
            {
                var display = EditableDesignParagraph.DisplayOf( target );
                display?.Focus();
            }
        }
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

    private async Task PreviewFindReplacementAsync( bool all )
    {
        await FindTask;
        if ( ActiveFind?.Current is not { } snapshot || Replacements is not { } replacements )
        {
            throw new BookOperationRefusedException( SourceEditingText.RunFindInTheCurrentSessionBeforeReplacing );
        }

        var list = _findPanel.Results;
        IEnumerable<FindPanelResult> targets = all ? list.Items.OfType<FindPanelResult>() : list.SelectedItem is FindPanelResult selected ? [ selected ] : Array.Empty<FindPanelResult>();
        var hits = targets.Select( row => row.Target ).OfType<SourceSearchMatch>().ToArray();
        var message = await replacements.PreviewAsync( hits, _findPanel.Replacement, all, snapshot.Complete,
            plan => DialogViewWindow.ShowAsync<bool>( this, new ReplacementPreviewDialog( plan ) ) );
        if ( message is null )
            return;
        await RefreshAfterStructureChangeAsync();
        QueueFind( true );
        GlobalStatus.Text = message;
    }

    private async Task RefreshAfterReplacementUndoAsync()
    {
        await RefreshAfterStructureChangeAsync();
        QueueFind( true );
        GlobalStatus.Text = SourceEditingText.ReplacementBatchUndoneOtherDraftsRetained;
    }

    private void UpdateReplacementUndo()
    {
        if ( _actionsAttached )
        {
            UpdateCommandAvailability( [ FindCommands.Undo ] );
        }
    }

    private void RegisterFindCommands()
    {
        FindCommands commands = new( () => ActiveFind, UiText.Lookup );
        commands.Register( _commandRouter,
            () => FocusToolAsync( WorkspaceDockingState.FindPane ),
            RunPanelSearch,
            FindController.MoveAsync,
            FindController.NavigateAsync,
            new( PreviewFindReplacementAsync, () => Replacements?.CanUndo == true,
                () => Replacements?.UndoReplacement() == true, RefreshAfterReplacementUndoAsync ) );
        return;

        Task RunPanelSearch()
        {
            QueueFind( true );
            return FindTask;
        }
    }
}
