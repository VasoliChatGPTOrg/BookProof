using Avalonia.Automation;
using Avalonia.Input;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _findWork = new();
    private readonly DocumentSearch _search;
    private FindPanel _findPanel = null!;
    private bool _navigatingFind, _syncingChangeSearch;

    private readonly record struct SearchContext( long Version, BookSide Side, string? Path, bool Pdf, FindScope Scope, bool Rendered, SourceSearchOptions Settings );

    private SearchContext? _findContext;
    private string? _findAppliedChangeQuery;

    private EditingSession? _findSession => _search.Current?.Session;

    internal Task FindTask { get; private set; } = Task.CompletedTask;

    private void EnsureFindPaneSpace()
    {
        if ( ToolDock is not null && ( ToolDock.IsFloating( "find" ) || ToolDock.RegionFor( "find" ) != DockRegion.Bottom ) )
            return;
        var height = StudioLayout.Number( "Panel.FindMinimumHeight" );
        if ( DocumentHost.Content is Grid document && document.RowDefinitions[ 4 ].Height.Value < height )
        {
            document.RowDefinitions[ 4 ].Height = new GridLength( height );
        }
    }

    private Control BuildFindPanel() => _findPanel = new( _names, ( id, title, icon ) => Cmd( id, title, icon ), IconCommand );

    private void AttachFindActions()
    {
        _findPanel.Attach( () => QueueFind( true ), ExecuteAsync );
        var tabs = _toolTabsControl;
        tabs.SelectionChanged += ( _, e ) =>
        {
            if ( ReferenceEquals( e.Source, tabs ) && ToolPaneSelected( "find" ) )
            {
                EnsureFindPaneSpace();
                QueueFind( true );
            }
        };
        _changesPanel.Filter.SelectionChanged += ( _, _ ) =>
        {
            if ( _findPanel.Scope == FindScope.Changes )
            {
                QueueFind( true );
            }
        };
        _changesPanel.Query.TextChanged += ( _, _ ) =>
        {
            var text = _changesPanel.Query.Text ?? "";
            if ( _findPanel.Scope != FindScope.Changes || _syncingChangeSearch || text == _findAppliedChangeQuery )
                return;
            _findAppliedChangeQuery = text;
            _findPanel.Query = text;
        };
        AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            if ( e.Key != Key.F3 || string.IsNullOrEmpty( _findPanel.Query ) )
                return;
            e.Handled = true;
            await ExecuteAsync( e.KeyModifiers.HasFlag( KeyModifiers.Shift ) ? "find-previous" : "find-next" );
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
    }

    private SearchContext FindContext => new( Session.ChangeVersion, State.ActiveSide, State.ActivePath, State.PdfFocused, _findPanel.Scope, _findPanel.Rendered, _findPanel.Settings );

    private void CancelFind()
    => _findWork.Cancel();

    private void QueueFind( bool force = false )
    {
        if ( Mockup || Session is null || _closed || _navigatingFind )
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
        var ct = operation.Token;
        try
        {
            _search.Current = null;
            _findPanel.ShowResults( [], "Searching… · local processing" );
            var query = _findPanel.Query;
            if ( query.Length == 0 )
            {
                if ( _findPanel.Scope == FindScope.Changes )
                {
                    _findAppliedChangeQuery = "";
                    _syncingChangeSearch = true;
                    try
                    {
                        _changesPanel.Query.Text = "";
                        FilterLiveChanges();
                    }
                    finally
                    {
                        _syncingChangeSearch = false;
                    }
                }
                var targetCaption = _findPanel.Scope == FindScope.Changes ? "Changes" : _findPanel.Scope == FindScope.Revision ? "Revision EPUB" : "Current document · " + State.ActiveSide + " · " + ( State.ActivePath ?? "no book selected" );
                _findPanel.ShowResults( [],
                    targetCaption + " · enter text. " + ( _findPanel.Scope == FindScope.Changes ? "Committed change excerpt" : _findPanel.Rendered ? "Rendered proofreading text" : "Raw-source" ) + " search · " + ( _findPanel.Scope == FindScope.Changes ? "Ignore case" : _findPanel.Settings.Description ) );
                return;
            }
            await Task.Delay( Options.Timing.FindMilliseconds, ct );
            ct.ThrowIfCancellationRequested();
            var scope = _findPanel.Scope;
            var rendered = _findPanel.Rendered;
            var settings = _findPanel.Settings;
            if ( scope == FindScope.Changes )
            {
                if ( _liveComparison is null )
                {
                    _findPanel.ShowResults( [], "Changes · open an original and revision to compare first." );
                    return;
                }
                _findAppliedChangeQuery = query;
                _syncingChangeSearch = true;
                try
                {
                    _changesPanel.Query.Text = query;
                    FilterLiveChanges();
                }
                finally
                {
                    _syncingChangeSearch = false;
                }
                var changes = _changesPanel.Results.Items.OfType<TextChange>().Select( c =>
                    new FindPanelResult( c.BeforeText + " → " + c.AfterText, $"Change {c.Number} · {c.Kind} · {ContentScopeLabel( Session.Project.Options.Scope )}", c ) ).ToArray();
                var filter = _changesPanel.Filter.SelectedItem;
                ct.ThrowIfCancellationRequested();
                _search.Current = new( Session, new Dictionary<BookSide, Book>(), new SourceSearchResult( [], false ), "Changes", [] );
                _findPanel.ShowResults( changes, $"Changes · {filter} filter · {changes.Length} results · excerpts from committed comparison" );
                return;
            }
            var snapshot = await _search.FindAsync( Session, new( State.ActiveSide, State.ActivePath, State.PdfFocused, scope, rendered, settings, query ), ct );
            if ( !operation.IsCurrent || _closed )
                return;
            _search.Current = snapshot;
            var result = snapshot.Result;
            var target = snapshot.Target;
            var unreadable = snapshot.Skipped;
            var rows = result.Matches.Select( m => new FindPanelResult( m.Excerpt,
                $"{m.Document.Side} · {m.Document.Path} · {m.Line}:{m.Column} · {( m.Document.ReadOnly ? "Read-only" : "Revision source" )}" + ( m.Selection?.Anchor.BlockIndex is { } block ? $" · block {block + 1}, text {m.Selection.Anchor.TextOffset + 1}" : "" ),
                m ) ).ToArray();
            var status = target + $" · {rows.Length}" + ( result.Truncated ? "+" : "" ) + " results · " + ( rendered ? "rendered proofreading text from valid sources/drafts · opens active editor (Code range may include markup)" : "raw source including drafts · opens Code" );
            if ( result.Unmapped > 0 )
            {
                status += $" · {result.Unmapped} matches cross file/generated boundaries or lack reliable source ranges";
            }

            if ( unreadable.Count > 0 )
            {
                status += $" · {unreadable.Count} " + ( rendered ? "skipped resources" : "unreadable resources" );
            }

            status += " · " + settings.Description;
            _findPanel.ShowResults( rows, status, status + ( unreadable.Count > 0 ? "\n" + string.Join( "\n", unreadable ) : "" ) );
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( operation.IsCurrent && !_closed )
            {
                _findPanel.ShowResults( [], "Search failed: " + ex.Message );
            }
        }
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
        if ( FileWriteInProgress || !ReferenceEquals( _findSession, Session ) )
            return;
        var result = _findPanel.Selected;
        if ( result is null )
            return;
        _navigatingFind = true;
        try
        {
            if ( result.Target is TextChange change )
            {
                var current = _changesPanel.Results.Items.OfType<TextChange>().FirstOrDefault( c => c.Fingerprint == change.Fingerprint );
                if ( current is null )
                {
                    QueueFind( true );
                    GlobalStatus.Text = UiText.SearchResultsChangedRunFindAgain;
                    return;
                }
                await FocusToolAsync( "focus-changes" );
                _changesPanel.Results.SelectedItem = current;
                return;
            }
            if ( result.Target is not SourceSearchMatch hit )
                return;
            var buffer = Session.Open( hit.Document.Side, hit.Document.Path );
            if ( buffer.Draft != hit.Document.Source )
            {
                GlobalStatus.Text = UiText.TheSourceChangedSinceThisSearchRunFindAgain;
                return;
            }
            if ( hit.Selection is not null )
            {
                if ( !ReferenceEquals( _search.Current?.Books.GetValueOrDefault( hit.Document.Side ), Session.BookFor( hit.Document.Side ) ) )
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
        finally
        {
            _navigatingFind = false;
            _findContext = FindContext;
        }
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
        var renderer = view.Editor == EditorView.Code ? EditorView.Code : view.Editor == EditorView.Design ? EditorView.Design : view.ActiveSubview;
        await OpenExplorerLocationAsync( selection.Anchor );
        if ( buffer.Draft != hit.Document.Source )
            return;
        var restoring = _restoringLocations;
        _restoringLocations = true;
        try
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
            if ( renderer == EditorView.Design && selection.Active.BlockIndex is { } active && Views[ side ].DesignBlocks.TryGetValue( ( path, active ), out var target ) )
            {
                var display = target as SelectableTextBlock ?? ( target as Grid )?.Children.OfType<SelectableTextBlock>().FirstOrDefault();
                display?.Focus();
            }
        }
        finally
        {
            _restoringLocations = restoring;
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

    private bool _findReplacementComplete => _search.Current?.Complete == true;

    private DraftReplacementPlan? _replacementUndo;

    private async Task PreviewFindReplacementAsync( bool all )
    {
        await FindTask;
        if ( !ReferenceEquals( _findSession, Session ) )
        {
            throw new InvalidOperationException( UiText.RunFindInTheCurrentSessionBeforeReplacing );
        }

        if ( all && !_findReplacementComplete )
        {
            throw new InvalidOperationException( UiText.ReplaceAllRequiresCompleteResultsWithoutTruncationSkippedResources );
        }

        var list = _findPanel.Results;
        var hits = ( all ? list.Items.OfType<FindPanelResult>() : list.SelectedItem is FindPanelResult selected ? [ selected ] : Array.Empty<FindPanelResult>() ).Select( row => row.Target ).OfType<SourceSearchMatch>().ToArray();
        var plan = Session.PreviewReplacement( hits, _findPanel.Replacement );
        var dialog = new Window
        {
            Name = "StudioReplacementPreview",
            Title = UiText.PreviewReplacement,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Classes = { "studio", "studio-replace-preview-dialog" }
        };
        var names = new NameScope();
        NameScope.SetNameScope( dialog, names );
        var pages = new TabControl();
        foreach ( var edit in plan.Edits )
        {
            var grid = new Grid
            {
                ColumnDefinitions = new( "*,*" ),
                Margin = new Thickness( 8 )
            };
            var before = new TextBox
            {
                Text = edit.Before,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                PlaceholderText = UiText.Before,
                Margin = new Thickness( 0, 0, 4, 0 )
            };
            AutomationProperties.SetName( before, "Before · " + edit.Path );
            grid.Children.Add( before );
            var after = new TextBox
            {
                Text = edit.After,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                PlaceholderText = UiText.After,
                Margin = new Thickness( 4, 0, 0, 0 )
            };
            AutomationProperties.SetName( after, "After · " + edit.Path );
            Grid.SetColumn( after, 1 );
            grid.Children.Add( after );
            var first = 0;
            while ( first < edit.Before.Length && first < edit.After.Length && edit.Before[ first ] == edit.After[ first ] )
            {
                first ++;
            }

            before.CaretIndex = Math.Min( first, edit.Before.Length );
            after.CaretIndex = Math.Min( first, edit.After.Length );
            pages.Items.Add( new TabItem
            {
                Header = edit.Path + $" · {edit.Matches}",
                Content = grid
            } );
        }
        var apply = new Button
        {
            Name = "StudioConfirmReplacement",
            Content = UiText.ApplyToDrafts,
            IsDefault = true
        };
        var cancel = new Button
        {
            Name = "StudioCancelReplacement",
            Content = UiText.Cancel,
            IsCancel = true
        };
        names.Register( apply.Name!, apply );
        names.Register( cancel.Name!, cancel );
        apply.Click += ( _, _ ) => dialog.Close( true );
        cancel.Click += ( _, _ ) => dialog.Close( false );
        var layout = new Grid
        {
            RowDefinitions = new( "Auto,*,Auto" ),
            Margin = new Thickness( 12 )
        };
        layout.Children.Add( new TextBlock
        {
            Text = $"{plan.Matches} matches · {plan.Edits.Count} files · Before / After · literal replacement text (no regex substitution)\nChanges remain source drafts. Undo replacement restores this entire batch; Apply drafts commits it.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness( 0, 0, 0, 8 )
        } );
        Grid.SetRow( pages, 1 );
        layout.Children.Add( pages );
        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Children = { cancel, apply }
        };
        Grid.SetRow( buttons, 2 );
        layout.Children.Add( buttons );
        dialog.Content = layout;
        if ( !await dialog.ShowDialog<bool>( this ) )
            return;
        _replacementUndo = Session.ApplyReplacement( plan );
        UpdateReplacementUndo();
        await RefreshLiveAsync();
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
        await RefreshLiveAsync();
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
        _commandRouter.Register( "find", () => FocusToolAsync( "focus-find" ) );
        _commandRouter.Register( "find-run", async () =>
        {
            QueueFind( true );
            await FindTask;
        } );
        _commandRouter.Register( "find-next", () => MoveFindAsync( 1 ) );
        _commandRouter.Register( "find-previous", () => MoveFindAsync( - 1 ) );
        _commandRouter.Register( "find-selected", () => NavigateFindResultAsync() );
        _commandRouter.Register( "replace", () => PreviewFindReplacementAsync( false ) );
        _commandRouter.Register( "replace-all", () => PreviewFindReplacementAsync( true ) );
        _commandRouter.Register( "undo-replacement", () => UndoFindReplacementAsync() );
    }
}
