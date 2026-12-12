using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by CancelFind.
    private readonly LatestOperation _findWork = new();
    private readonly DocumentSearch _search;
    private readonly FindPanel _findPanel;
    private readonly SuppressionScope _navigatingFind = new();
    private readonly SuppressionScope _syncingChangeSearch = new();

    private readonly record struct SearchContext( long Version, BookSide Side, string? Path, bool Pdf, FindScope Scope, bool Rendered, SourceSearchOptions Settings );

    private SearchContext? _findContext;
    private string? _findAppliedChangeQuery;

    private EditingSession? FindSession => _search.Current?.Session;

    internal Task FindTask { get; private set; } = Task.CompletedTask;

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
            await ExecuteAsync( e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? "find-previous" : "find-next" );
        } ),
            RoutingStrategies.Tunnel,
            true );
    }

    private SearchContext FindContext => new( Session.ChangeVersion, State.ActiveSide, State.ActivePath, State.PdfFocused, _findPanel.Scope, _findPanel.Rendered, _findPanel.Settings );

    /// <summary>Cancels the replaced session's search and forgets its context and results (TD-81).</summary>
    private void ResetFindForSession()
    {
        CancelFind();
        _findContext = null;
        _search.Current = null;
        _findPanel.ShowResults( [], UiText.SelectASearchTargetAndEnterText );
        FindTask = Task.CompletedTask;
    }

    private void CancelFind()
    => _findWork.Cancel();

    private void QueueFind( bool force = false )
    {
        if ( _closed || _navigatingFind.Suppressed )
            return;
        if ( !force && ( _findContext == FindContext || !ToolPaneSelected( "find" ) ) )
            return;
        _findPanel.UpdateOptions();
        _findContext = FindContext;
        CancelFind();
        FindTask = RunFindAsync( _findWork.Begin() );
    }

    private async Task RunFindAsync( LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        using var report = Work.Begin( WorkKind.Searching, UiText.WorkSearching, CancelFind );
        var ct = operation.Token;
        try
        {
            _search.Current = null;
            _findPanel.ShowResults( [], UiText.SearchingLocalProcessing );
            var query = _findPanel.Query;
            if ( query.Length == 0 )
            {
                if ( _findPanel.Scope == FindScope.Changes )
                {
                    ApplyFindChangeQuery( "" );
                }

                _findPanel.ShowResults( [], EmptyFindStatus() );
                return;
            }

            await Task.Delay( Options.Timing.FindMilliseconds, ct );
            ct.ThrowIfCancellationRequested();
            var scope = _findPanel.Scope;
            var rendered = _findPanel.Rendered;
            var settings = _findPanel.Settings;
            if ( scope == FindScope.Changes )
            {
                ShowChangeFindResults( query, ct );
                return;
            }

            var snapshot = await _search.FindAsync( Session, new( State.ActiveSide, State.ActivePath, State.PdfFocused, scope, rendered, settings, query ), ct );
            if ( !operation.IsCurrent || _closed )
                return;
            _search.Current = snapshot;
            ShowSourceFindResults( snapshot, rendered, settings );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = OperationFailure( ex, UiText.Find, UiText.SearchFailed );
            if ( operation.IsCurrent && !_closed && failure is not null )
            {
                _findPanel.ShowResults( [], failure );
            }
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

    /// <summary>Lists the comparison changes that the Changes panel filter keeps for the query.</summary>
    private void ShowChangeFindResults( string query, CancellationToken ct )
    {
        if ( LiveComparison is null )
        {
            _findPanel.ShowResults( [], UiText.FindChangesNeedComparison );
            return;
        }

        ApplyFindChangeQuery( query );
        var changes = FindResults.ChangeRows( _navigation.Changes.Results.Items.OfType<TextChange>(), ContentScopeLabel( Session.Project.Options.Scope ) );
        var filter = _navigation.Changes.Filter.SelectedItem;
        ct.ThrowIfCancellationRequested();
        _search.Current = new( Session, new Dictionary<BookSide, Book>(), new SourceSearchResult( [], false ), UiText.Changes, [] );
        _findPanel.ShowResults( changes, UiText.Format( UiText.FindChangesStatus, filter, changes.Length ) );
    }

    private void ShowSourceFindResults( SearchSnapshot snapshot, bool rendered, SourceSearchOptions settings )
    {
        var rows = FindResults.SourceRows( snapshot.Result );
        var ( status, details ) = FindResults.Summary( snapshot, rows.Length, rendered, settings );
        _findPanel.ShowResults( rows, status, details );
    }

    private async Task MoveFindAsync( int direction )
    {
        await FindTask;
        if ( !_findPanel.MoveSelection( direction ) )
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
        if ( FileWriteInProgress || !ReferenceEquals( FindSession, Session ) )
            return;
        var result = _findPanel.Selected;
        if ( result is null )
            return;
        var navigating = _navigatingFind.Enter();
        try
        {
            switch ( result.Target )
            {
                case SourceSearchMatch hit:
                    await NavigateSourceMatchAsync( hit, _search.Current?.Books );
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
                    _navigation.Changes.Results.SelectedItem = current;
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

    private bool FindReplacementComplete => _search.Current?.Complete == true;

    private DraftReplacementPlan? _replacementUndo;

    private async Task PreviewFindReplacementAsync( bool all )
    {
        await FindTask;
        if ( !ReferenceEquals( FindSession, Session ) )
        {
            throw new BookOperationRefusedException( UiText.RunFindInTheCurrentSessionBeforeReplacing );
        }

        if ( all && !FindReplacementComplete )
        {
            throw new BookOperationRefusedException( UiText.ReplaceAllRequiresCompleteResultsWithoutTruncationSkippedResources );
        }

        var list = _findPanel.Results;
        var hits = ( all ? list.Items.OfType<FindPanelResult>() : list.SelectedItem is FindPanelResult selected ? [ selected ] : Array.Empty<FindPanelResult>() ).Select( row => row.Target ).OfType<SourceSearchMatch>().ToArray();
        var plan = Session.PreviewReplacement( hits, _findPanel.Replacement );
        if ( !await new ReplacementPreviewDialog( plan ).ShowDialog<bool>( this ) )
            return;
        _replacementUndo = Session.ApplyReplacement( plan );
        UpdateReplacementUndo();
        await RefreshAfterStructureChangeAsync();
        QueueFind( true );
        GlobalStatus.Text = UiText.Format( UiText.ReplacedMatchesInRevisionDraftFilesUndoReplacementRestores, plan.Matches, plan.Edits.Count );
    }

    private async Task UndoFindReplacementAsync()
    {
        if ( _replacementUndo is null )
            return;
        Session.ApplyReplacement( _replacementUndo );
        _replacementUndo = null;
        UpdateReplacementUndo();
        await RefreshAfterStructureChangeAsync();
        QueueFind( true );
        GlobalStatus.Text = UiText.ReplacementBatchUndoneOtherDraftsRetained;
    }

    private void UpdateReplacementUndo()
    {
        foreach ( var control in Commands.GetValueOrDefault( "undo-replacement" ) ?? [] )
        {
            control.IsEnabled = _replacementUndo is not null;
        }
    }

    private void RegisterFindCommands()
    {
        _commandRouter.Register( "find", () => FocusToolAsync( WorkspaceDockingState.FindPane ) );
        _commandRouter.Register( "find-run", async () =>
        {
            QueueFind( true );
            await FindTask;
        } );
        _commandRouter.Register( "find-next", () => MoveFindAsync( 1 ) );
        _commandRouter.Register( "find-previous", () => MoveFindAsync( - 1 ) );
        _commandRouter.Register( "find-selected", NavigateFindResultAsync );
        _commandRouter.Register( "replace", () => PreviewFindReplacementAsync( false ) );
        _commandRouter.Register( "replace-all", () => PreviewFindReplacementAsync( true ) );
        _commandRouter.Register( "undo-replacement", UndoFindReplacementAsync );
    }

    private string EmptyFindStatus()
    {
        var target = _findPanel.Scope switch
        {
            FindScope.Changes => UiText.Changes,
            FindScope.Revision => UiText.RevisionEpubTarget,
            _ => UiText.Format( UiText.FindCurrentDocumentTarget, State.ActiveSide, State.ActivePath ?? UiText.NoBookSelected )
        };
        var changes = _findPanel.Scope == FindScope.Changes;
        var representation = changes ? UiText.FindChangeExcerptRepresentation : _findPanel.Rendered ? UiText.FindRenderedRepresentation : UiText.FindRawRepresentation;
        return UiText.Format( UiText.FindEnterTextStatus, target, representation, changes ? UiText.IgnoreCase : FindPanel.DescribeSettings( _findPanel.Settings ) );
    }
}
