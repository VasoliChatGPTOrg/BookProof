using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Navigation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly DocumentSearch _search;
    private readonly FindPanel _findPanel;
    private readonly SuppressionScope _navigatingFind = new();
    private readonly SuppressionScope _syncingChangeSearch = new();

    private readonly record struct SearchContext( long Version, BookSide Side, string? Path, bool Pdf, FindScope Scope, bool Rendered, SourceSearchOptions Settings );

    private SearchContext? _findContext;
    private string? _findAppliedChangeQuery;

    private FindSession? ActiveFind => _sessionScope?.Find<FindSession>();

    private ReplacementSession? Replacements => _sessionScope?.Find<ReplacementSession>();

    internal Task FindTask => ActiveFind?.Pending ?? Task.CompletedTask;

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

    private SearchContext FindContext => new( Session.ChangeVersion, State.ActiveSide, State.ActivePath, State.PdfFocused, _findPanel.Scope, _findPanel.Rendered, _findPanel.Settings );

    private void ResetFindForSession()
    {
        _findContext = null;
        _findAppliedChangeQuery = null;
        _findPanel.ShowResults( [], NavigationText.SelectASearchTargetAndEnterText );
        if ( Replacements is { } replacements )
        {
            replacements.UndoChanged += UpdateReplacementUndo;
        }
        UpdateReplacementUndo();
    }

    private void QueueFind( bool force = false )
    {
        if ( _closed || _navigatingFind.Suppressed || ActiveFind is not { } find )
            return;
        if ( !force && ( _findContext == FindContext || !ToolPaneSelected( "find" ) ) )
            return;
        _findPanel.UpdateOptions();
        _findContext = FindContext;
        var request = new SearchRequest( State.ActiveSide, State.ActivePath, State.PdfFocused, _findPanel.Scope, _findPanel.Rendered, _findPanel.Settings, _findPanel.Query );
        find.Queue( ct => RunFindAsync( find, request, ct ), snapshot => ShowFindResults( snapshot, request ) );
    }

    private async Task<SearchSnapshot?> RunFindAsync( FindSession find, SearchRequest request, CancellationToken ct )
    {
        using var report = Work.Begin( WorkKind.Searching, UiText.WorkSearching, find.Cancel );
        try
        {
            _findPanel.ShowResults( [], UiText.SearchingLocalProcessing );
            if ( request.Query.Length == 0 )
            {
                if ( request.Scope == FindScope.Changes )
                {
                    ApplyFindChangeQuery( "" );
                }

                _findPanel.ShowResults( [], EmptyFindStatus() );
                return null;
            }

            await Task.Delay( Options.Timing.FindMilliseconds, ct );
            ct.ThrowIfCancellationRequested();
            if ( request.Scope != FindScope.Changes )
                return await _search.FindAsync( Session, request, ct );
            if ( SearchSnapshot.ForChanges( Session, _analysis, ControlsText.Changes ) is not { } snapshot )
            {
                _findPanel.ShowResults( [], LiveComparison is null ? UiText.FindChangesNeedComparison : UiText.SearchResultsChangedRunFindAgain );
                return null;
            }
            ApplyFindChangeQuery( request.Query );
            return snapshot;
        }
        catch ( OperationCanceledException )
        {
            return null;
        }
        catch ( Exception ex )
        {
            var failure = OperationFailure( ex, NavigationText.Find, UiText.SearchFailed );
            if ( !ct.IsCancellationRequested && !_closed && failure is not null )
            {
                _findPanel.ShowResults( [], failure );
            }
            return null;
        }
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

    private void ShowFindResults( SearchSnapshot snapshot, SearchRequest request )
    {
        if ( request.Scope == FindScope.Changes )
        {
            var changes = FindResults.Rows( _navigation.Changes.Results.Items.OfType<TextChange>(), change => ChangeDescriptions.SearchLabel( change, Session.Project.Options.Scope ) );
            var filter = _navigation.Changes.Filter.SelectedItem;
            _findPanel.ShowResults( changes, UiText.Format( UiText.FindChangesStatus, filter, changes.Length ) );
            return;
        }

        var rows = FindResults.SourceRows( snapshot.Result );
        var ( status, details ) = FindResults.Summary( snapshot, rows.Length, request.Rendered, request.Settings );
        _findPanel.ShowResults( rows, status, details );
    }

    private async Task MoveFindAsync( int direction )
    {
        await FindTask;
        if ( ActiveFind?.Current is null || !_findPanel.MoveSelection( direction ) )
        {
            QueueFind( true );
            await FindTask;
            if ( !_findPanel.MoveSelection( direction ) )
                return;
        }
        await NavigateFindResultAsync();
    }

    private async Task NavigateFindResultAsync()
    {
        if ( FileWriteInProgress || _findPanel.Selected is not { } result )
            return;
        if ( ActiveFind?.Current is not { } snapshot )
        {
            QueueFind( true );
            return;
        }
        var navigating = _navigatingFind.Enter();
        try
        {
            switch ( result.Target )
            {
                case SourceSearchMatch hit:
                    await NavigateSourceMatchAsync( hit, snapshot.Books );
                    return;
                case TextChange change:
                    var current = _navigation.Changes.Results.Items.OfType<TextChange>().FirstOrDefault( c => c.Fingerprint == change.Fingerprint );
                    if ( current is null )
                    {
                        QueueFind( true );
                        GlobalStatus.Text = UiText.SearchResultsChangedRunFindAgain;
                        return;
                    }
                    await FocusToolAsync( WorkspaceDockingState.ChangesPane );
                    if ( ReferenceEquals( ActiveFind?.Current, snapshot ) )
                    {
                        _navigation.Changes.Results.SelectedItem = current;
                    }
                    break;
            }
        }
        finally
        {
            navigating.Dispose();
            _findContext = FindContext;
        }
    }

    /// <summary>
    /// Opens a source match where it was found: rendered matches select their text in the current view and raw matches select
    /// their source in Code. A match whose source or book changed after the search is refused.
    /// </summary>
    private async Task NavigateSourceMatchAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book>? searchedBooks )
    {
        var buffer = Session.Open( hit.Document.Side, hit.Document.Path );
        if ( buffer.Draft != hit.Document.Source )
        {
            GlobalStatus.Text = UiText.TheSourceChangedSinceThisSearchRunFindAgain;
            return;
        }
        if ( hit.Selection is not null )
        {
            if ( !ReferenceEquals( searchedBooks?.GetValueOrDefault( hit.Document.Side ), Session.BookFor( hit.Document.Side ) ) )
            {
                GlobalStatus.Text = UiText.TheBookChangedSinceRenderedSearchRunFindAgain;
                return;
            }
            await NavigateRenderedFindAsync( hit, buffer );
            return;
        }
        State.ViewFor( hit.Document.Side, hit.Document.Path ).Editor = EditorView.Code;
        await OpenExplorerLocationAsync( new DocumentLocation( hit.Document.Side, hit.Document.Path )
        {
            SourceOffset = hit.Offset
        } );
        var editor = Views[ hit.Document.Side ].Editors[ hit.Document.Path ];
        editor.Select( hit.Offset, hit.Length );
        editor.TextArea.Focus();
        RevealCodeCaret( hit.Document.Side, editor );
        GlobalStatus.Text = UiText.Format( UiText.SourceMatch, hit.Document.Side, hit.Document.Path, hit.Line, hit.Column );
    }

    private async Task NavigateRenderedFindAsync( SourceSearchMatch hit, SourceBuffer buffer )
    {
        var selection = hit.Selection!;
        var side = hit.Document.Side;
        var path = hit.Document.Path;
        var view = State.ViewFor( side, path );
        if ( view.Editor is null )
        {
            var previous = State.ActiveResources.GetValueOrDefault( side );
            var prior = previous is null ? null : State.ViewFor( side, previous );
            view.Editor = prior?.Editor ?? ( State.ActiveSide == side ? State.Editor : EditorView.Design );
            view.ActiveSubview = prior?.ActiveSubview ?? EditorView.Design;
        }
        var renderer = view.Editor switch
        {
            EditorView.Code => EditorView.Code,
            EditorView.Design => EditorView.Design,
            _ => view.ActiveSubview
        };
        await OpenExplorerLocationAsync( selection.Anchor );
        if ( buffer.Draft != hit.Document.Source )
            return;
        using ( _restoringLocations.Enter() )
        {
            view.Selection = selection;
            view.Position = selection.Active;
            view.SelectionStart = hit.Offset;
            view.SelectionEnd = hit.Offset + hit.Length;
            view.ActiveSubview = renderer;
            if ( Views[ side ].Editors.TryGetValue( path, out var code ) )
            {
                RestoreCodeSelection( buffer, code, view );
                RevealCodeCaret( side, code );
                if ( renderer == EditorView.Code )
                {
                    code.TextArea.Focus();
                }
            }
            HighlightDesignSelection( buffer, true, expandCaretElement: false );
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
        GlobalStatus.Text = UiText.Format( UiText.RenderedTextMatchSource, side, path, view.Editor, hit.Line, hit.Column );
    }

    private async Task PreviewFindReplacementAsync( bool all )
    {
        await FindTask;
        if ( ActiveFind?.Current is not { } snapshot || Replacements is not { } replacements )
        {
            throw new BookOperationRefusedException( UiText.RunFindInTheCurrentSessionBeforeReplacing );
        }

        if ( all && !snapshot.Complete )
        {
            throw new BookOperationRefusedException( UiText.ReplaceAllRequiresCompleteResultsWithoutTruncationSkippedResources );
        }

        var list = _findPanel.Results;
        var hits = ( all ? list.Items.OfType<FindPanelResult>() : list.SelectedItem is FindPanelResult selected ? [ selected ] : Array.Empty<FindPanelResult>() ).Select( row => row.Target ).OfType<SourceSearchMatch>().ToArray();
        var plan = Session.PreviewReplacement( hits, _findPanel.Replacement );
        if ( !await DialogViewWindow.ShowAsync<bool>( this, new ReplacementPreviewDialog( plan ) ) )
            return;
        if ( !ReferenceEquals( Replacements, replacements ) || !replacements.ApplyReplacement( plan ) )
            return;
        await RefreshAfterStructureChangeAsync();
        QueueFind( true );
        GlobalStatus.Text = UiText.Format( UiText.ReplacedMatchesInRevisionDraftFilesUndoReplacementRestores, plan.Matches, plan.Edits.Count );
    }

    private async Task RefreshAfterReplacementUndoAsync()
    {
        await RefreshAfterStructureChangeAsync();
        QueueFind( true );
        GlobalStatus.Text = UiText.ReplacementBatchUndoneOtherDraftsRetained;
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
            MoveFindAsync,
            NavigateFindResultAsync,
            new( PreviewFindReplacementAsync, () => Replacements?.CanUndo == true,
                () => Replacements?.UndoReplacement() == true, RefreshAfterReplacementUndoAsync ) );
        return;

        Task RunPanelSearch()
        {
            QueueFind( true );
            return FindTask;
        }
    }

    private string EmptyFindStatus()
    {
        var target = _findPanel.Scope switch
        {
            FindScope.Changes => ControlsText.Changes,
            FindScope.Revision => UiText.RevisionEpubTarget,
            _ => UiText.Format( UiText.FindCurrentDocumentTarget, State.ActiveSide, State.ActivePath ?? NavigationText.NoBookSelected )
        };
        var changes = _findPanel.Scope == FindScope.Changes;
        var representation = changes ? UiText.FindChangeExcerptRepresentation : _findPanel.Rendered ? UiText.FindRenderedRepresentation : UiText.FindRawRepresentation;
        return UiText.Format( UiText.FindEnterTextStatus, target, representation, changes ? NavigationText.IgnoreCase : FindPanel.DescribeSettings( _findPanel.Settings ) );
    }
}
