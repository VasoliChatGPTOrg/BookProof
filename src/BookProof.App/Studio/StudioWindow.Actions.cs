using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using BookProof.Core;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly CommandRouter _commandRouter;
    private bool _executing=>_commandRouter.IsExecuting;
    internal Task CommandTask=>_commandRouter.LastExecution;
    private bool _liveClosingApproved, _confirmingClose;
    internal Func<Task<string>>? ConfirmChoiceOverride;
    internal Task StartupTask = Task.CompletedTask;
    internal void CloseTestSession( )
    {
        _liveClosingApproved = true;
        Close( );
    }

    private string? _liveProjectPath;
    private void AttachActions( )
    {
        Session = new EditingSession( workspace:State );
        ObserveFileSession( );
        _inputGate.Changed += UpdateFileCommands;
        StudioAppearance.Load( );
        UpdateAppearanceStatus( );
        foreach ( var ( id, controls ) in Commands )
        {
            foreach ( var control in controls )
            {
                if ( control is Button button )
                {
                    button.Click += async ( _, _ )=>await ExecuteAsync( id );
                }
                else if ( control is MenuItem menu )
                {
                    menu.Click += async ( _, _ )=>await ExecuteAsync( id );
                }
            }
        }

        RegisterCommands( );
        _actionsAttached = true;
        AttachStyleActions( );
        AttachFindActions( );
        AttachZoomActions( );
        AttachPdfAlignmentActions( );
        AttachCommandSearch( );
        AttachDocumentTabActions( );
        AttachRibbonActions( );
        DocumentTabs.SelectionChanged += async ( _, _ )=>
        {
            if ( _rendering || DocumentTabs.SelectedItem is not TabItem { Tag:DocumentLocation location } )
                return;
            if ( location.Side == State.ActiveSide && location.Path == State.ActivePath )
                return;
            ActivateBookSource( location.Side, location.Path );
            await RefreshLiveAsync( );
        };
        this.FindControl<TreeView>( "StudioBookTree" ) !.SelectionChanged += async ( _, _ )=>
        {
            if ( ! _rendering && this.FindControl<TreeView>( "StudioBookTree" ) !.SelectedItem is TreeViewItem { Tag:ExplorerResource resource } )
            {
                ShowResourceInspection( resource );
                return;
            }
            if ( _rendering )
                return;
            try
            {
                await OpenExplorerLocationAsync( ( this.FindControl<TreeView>( "StudioBookTree" ) !.SelectedItem as TreeViewItem )?.Tag );
            }
            catch ( Exception ex )
            {
                GlobalStatus.Text = "Could not open resource: " + ex.Message;
            }
        };
        this.FindControl<ListBox>( "StudioChanges" ) !.SelectionChanged += ( _, _ )=>
        {
            if ( _rendering )
                return;
            _liveChange = this.FindControl<ListBox>( "StudioChanges" ) !.SelectedItem as TextChange;
            UpdateLiveCorrection( );
            QueueSelectedChange( );
        };
        this.FindControl<TextBox>( "StudioChangeSearch" ) !.TextChanged += ( _, _ )=>
        {
            if ( ! _rendering )
            {
                FilterLiveChanges( );
            }
        };
        this.FindControl<ComboBox>( "StudioReviewFilter" ) !.SelectionChanged += ( _, _ )=>
        {
            if ( ! _rendering )
            {
                FilterLiveChanges( );
            }
        };
        this.FindControl<NumericUpDown>( "StudioPdfAlignmentPage" ) !.ValueChanged += async ( _, _ )=>
        {
            if ( _settingPdfAlignment || _livePdfCount == 0 )
                return;
            var page = Math.Clamp( ( int ) ( this.FindControl<NumericUpDown>( "StudioPdfAlignmentPage" ) !.Value ?? 1 ), 1, _livePdfCount );
            if ( page == Session.Project.PdfPage )
                return;
            Session.Project.PdfPage = page;
            Session.Touch( );
            try
            {
                await RenderLivePdfAsync( );
            }
            catch ( Exception ex )
            {
                GlobalStatus.Text = ex.Message;
            }
        };
        this.FindControl<NumericUpDown>( "StudioPdfOffset" ) !.ValueChanged += async ( _, _ )=>
        {
            if ( _settingPdfAlignment )
                return;
            var offset = ( int ) ( this.FindControl<NumericUpDown>( "StudioPdfOffset" ) !.Value ?? 0 );
            if ( offset == Session.Project.PageMapping.Offset )
                return;
            CancelSynchronization( );
            Session.Project.PageMapping.Offset = offset;
            Session.Touch( );
            SaveLabel.Text = "● Unsaved";
            await FollowLivePdfAsync( );
        };
        this.FindControl<CheckBox>( "StudioPdfFollow" ) !.IsCheckedChanged += ( _, _ )=>
        {
            if ( _settingPdfAlignment )
                return;
            State.FollowPdf = this.FindControl<CheckBox>( "StudioPdfFollow" ) !.IsChecked == true;
            if ( ! State.FollowPdf )
            {
                SelectSyncGroup( SyncPanes.Books );
            }
            else
            {
                SelectSyncGroup( State.EffectiveSyncGroup | SyncPanes.Pdf );
            }
        };
        AddHandler( KeyDownEvent,
async ( _, e )=>
        {
            if ( e.KeyModifiers != KeyModifiers.Alt || e.Key is not ( Key.Down or Key.Up ) )
                return;
            if ( e.Source is Control origin && ( origin is ComboBox || origin.GetVisualAncestors( ).OfType<ComboBox>( ).Any( ) ) )
                return;
            e.Handled = true;
            ChangeShortcutTask = ExecuteAsync( e.Key == Key.Down ? "next":"previous" );
            await ChangeShortcutTask;
        },
Avalonia.Interactivity.RoutingStrategies.Tunnel,
true );
        KeyDown += async ( _, e )=>
        {
            if ( e.Key == Key.F5 && this.FindControl<TreeView>( "StudioBookTree" ) !.IsKeyboardFocusWithin )
            {
                e.Handled = true;
                await ExecuteAsync( "refresh-outline" );
                return;
            }
            if ( e.KeyModifiers.HasFlag( KeyModifiers.Alt ) )
                return;
            var id = CommandRouter.Shortcut( e );
            if ( id != null )
            {
                e.Handled = true;
                await ExecuteAsync( id );
            }
        };
        Closing += async ( _, e )=>
        {
            if ( FileWriteInProgress )
            {
                e.Cancel = true;
                _closeAfterWrite = true;
                GlobalStatus.Text = "Finishing the file write before closing…";
                return;
            }
            if ( _liveClosingApproved || ( ! Session.Dirty && ! Session.HasDrafts ) )
                return;
            e.Cancel = true;
            if ( _confirmingClose )
                return;
            _confirmingClose = true;
            try
            {
                if ( await ConfirmLiveReplacementAsync( ) )
                {
                    _liveClosingApproved = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post( Close );
                }
            }
            catch ( Exception ex )
            {
                GlobalStatus.Text = ex.Message;
            }
            finally
            {
                _confirmingClose = false;
            }
        };
        Closed += ( _, _ )=>
        {
            _closed = true;
            _analysis.Clear( );
            CancelSourceNavigation( );
            CancelFind( );
            DisposeSynchronization( );
            if ( _observedSession != null )
            {
                _observedSession.Changed -= OnFileSessionChanged;
            }
            CleanupLiveViews( );
            DisposeLivePdf( );
        };
        InitializeToolDocking( );
        _ = RefreshLiveAsync( );
    }

    internal async Task ExecuteAsync( string id )
    {
        if ( FileWriteInProgress || _inputGate.IsLocked )
        {
            GlobalStatus.Text = FileWriteInProgress ? "A file write is in progress. New edits remain unsaved.":"Wait for the document change to finish.";
            return;
        }
        if ( id == "command-search" )
        {
            await ShowCommandSearchAsync( );
            return;
        }
        if ( ( id is "save" or "export" ) && FileCommandUnavailable( id ) is { } unavailable )
        {
            if ( BlockingFileIssue( ) != null )
            {
                await ShowFileBlockAsync( unavailable );
            }
            else
            {
                GlobalStatus.Text = unavailable;
            }

            return;
        }
        if ( _executing )
            return;
        try
        {
            if ( _pdfFocused && id is "view-code" or "view-split" or "view-design" or "pages" or "continuous" or "current-html" or "entire-epub" or "ruler" )
            {
                GlobalStatus.Text = "Select an EPUB source to change its editor or document presentation. PDF has its own page controls.";
                return;
            }
            if ( await _commandRouter.ExecuteAsync( id ) is { } reason )
            {
                GlobalStatus.Text = reason;
            }
        }
        catch ( Exception error )
        {
            GlobalStatus.Text = error.Message;
        }
    }

    private void RegisterCommands( )
    {
        _commandRouter.Register( [ "show-blocking-error" ], async id=>
        {
            if ( BlockingFileIssue( ) is { } block )
            {
                await ShowFileBlockAsync( block );
            }
            else
            {
                GlobalStatus.Text = "No blocking source or validation error is available.";
            }
        } );
        _commandRouter.Register( [ "language" ], id=>
        {
            var languages = Commands[ "language" ].OfType<Button>( ).Single( );
            languages.ContextMenu !.Open( languages );
        } );
        _commandRouter.Register( [ "element-language", "document-language" ], async id=>
        {
            LanguageTask = EditLanguageAsync( id == "document-language" );
            await LanguageTask;
        } );
        _commandRouter.Register( [ "layout-edit", "layout-compare", "layout-pdf", "layout-save", "layout-reset" ], async id=>
        {
            await ChangeWorkspaceLayoutAsync( id );
        } );
        _commandRouter.Register( "licenses", ( )=>ShowLicensesAsync( ) );
        _commandRouter.Register( [ "modify-style", "new-style" ], async id=>
        {
            await EditNamedStyleAsync( id == "new-style" );
        } );
        _commandRouter.Register( [ "group-changes-file" ], id=>
        {
            State.GroupChangesByFile = ! State.GroupChangesByFile;
            FilterLiveChanges( );
        } );
        _commandRouter.Register( [ "ignore-whitespace", "ignore-soft-hyphens", "include-hidden" ], async id=>
        {
            await ToggleComparisonOptionAsync( id );
        } );
        _commandRouter.Register( "compare-main", ( )=>SetComparisonContentAsync( TextScope.MainText ) );
        _commandRouter.Register( "compare-notes", ( )=>SetComparisonContentAsync( TextScope.Footnotes ) );
        _commandRouter.Register( "compare-all", ( )=>SetComparisonContentAsync( TextScope.All ) );
        _commandRouter.Register( [ "theme-light", "theme-dark", "theme-system" ],
id=>
        {
            var theme = id == "theme-light" ? AppearancePreference.Light:id == "theme-dark" ? AppearancePreference.Dark:AppearancePreference.System;
            StudioAppearance.Apply( theme );
            UpdateAppearanceStatus( );
            GlobalStatus.Text = $"Appearance: {theme} · local processing";
            return;
        } );
        _commandRouter.Register( [ "paper-theme" ], async id=>
        {
            State.DarkPaper = ! State.DarkPaper;
            await RefreshLiveAsync( );
            GlobalStatus.Text = State.DarkPaper ? "Dark document paper":"Light document paper";
        } );
        _commandRouter.Register( [ "open-original", "open-revision" ],
async id=>
        {
            var side = id == "open-original" ? BookSide.Original:BookSide.Revision;
            var input = await PickLiveAsync( side + " book", side == BookSide.Original ? [ "*.epub", "*.html", "*.xhtml" ]:[ "*.epub" ] );
            if ( input != null )
            {
                await OpenBookFromPathAsync( side, input );
            }
        } );
        _commandRouter.Register( [ "open-pdf" ], async id=>
        {
            var pdfPath = await PickLiveAsync( "Original PDF", [ "*.pdf" ] );
            if ( pdfPath == null )
                return;
            await OpenPdfFromPathAsync( pdfPath );
        } );
        _commandRouter.Register( [ "three-way" ], async id=>
        {
            State.ThreeWay = true;
            SetWorkMode( WorkMode.Compare );
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( [ "two-way" ], async id=>
        {
            State.ThreeWay = false;
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( "pdf-previous", ( )=>MoveLivePdfAsync( - 1 ) );
        _commandRouter.Register( "pdf-next", ( )=>MoveLivePdfAsync( 1 ) );
        _commandRouter.Register( [ "verify-pdf" ], id=>
        {
            TogglePdfVerification( );
            UpdateSelectedChangeDetails( );
        } );
        _commandRouter.Register( "pdf-reference-region", ( )=>EditPdfRegionAsync( false ) );
        _commandRouter.Register( "pdf-clear-region", ( )=>EditPdfRegionAsync( true ) );
        _commandRouter.Register( "pdf-retry", ( )=>RenderLivePdfAsync( ) );
        _commandRouter.Register( "pdf-night-colors", ( )=>TogglePdfNightColorsAsync( ) );
        _commandRouter.Register( [ "pdf-fit" ], id=>
        {
            _pdfFitPage = false;
            _pdfFitWidth = true;
            ApplyLivePdfZoom( );
        } );
        _commandRouter.Register( [ "pdf-fit-page" ], id=>
        {
            _pdfFitPage = true;
            _pdfFitWidth = false;
            ApplyLivePdfZoom( );
        } );
        _commandRouter.Register( [ "pdf-zoom-in", "pdf-zoom-out" ],
id=>
        {
            _pdfFitPage = false;
            _pdfFitWidth = false;
            _livePdfZoom = Math.Clamp( _livePdfZoom + ( id == "pdf-zoom-in" ? .25:- .25 ), .1, 4 );
            ApplyLivePdfZoom( );
        } );
        _commandRouter.Register( [ "set-anchor", "remove-anchor" ],
async id=>
        {
            if ( PdfAnchorUnavailable( id ) is { } anchorReason )
            {
                GlobalStatus.Text = anchorReason;
                return;
            }
            CancelSynchronization( );
            var marker = SelectedLiveSourceMarker( );
            if ( id == "remove-anchor" && _pdfSelectedAnchor is { } selectedAnchor )
            {
                Session.Project.PageMapping.Anchors.Remove( selectedAnchor );
                _pdfSelectedAnchor = null;
                Session.Touch( );
                SaveLabel.Text = "● Unsaved";
                await FollowLivePdfAsync( );
                return;
            }
            if ( marker == null || Session.Project.PdfBytes == null )
            {
                GlobalStatus.Text = "Select an original page marker or a change with a known source page first.";
                return;
            }
            if ( id == "set-anchor" )
            {
                Session.Project.PageMapping.Calibrate( marker, Session.Project.PdfPage );
            }
            else
            {
                Session.Project.PageMapping.Anchors.RemoveAll( a=>a.MarkerKey == marker.Key );
            }

            Session.Touch( );
            SaveLabel.Text = "● Unsaved";
            await FollowLivePdfAsync( );
        } );
        _commandRouter.Register( [ "reset-anchors" ],
async id=>
        {
            CancelSynchronization( );
            Session.Project.PageMapping.Anchors.Clear( );
            Session.Touch( );
            SaveLabel.Text = "● Unsaved";
            await FollowLivePdfAsync( );
        } );
        _commandRouter.Register( [ "mode-edit" ], async id=>
        {
            SetWorkMode( WorkMode.Edit );
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( [ "mode-compare" ], async id=>
        {
            SetWorkMode( WorkMode.Compare );
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( "view-code", ( )=>SetActiveEditorAsync( EditorView.Code ) );
        _commandRouter.Register( "view-split", ( )=>SetActiveEditorAsync( EditorView.Split ) );
        _commandRouter.Register( "view-design", ( )=>SetActiveEditorAsync( EditorView.Design ) );
        _commandRouter.Register( "format-source", ( )=>FormatSourceAsync( ) );
        _commandRouter.Register( "clean-html", ( )=>CleanSourceAsync( ) );
        _commandRouter.Register( [ "source-toggle-fold", "source-collapse-folds", "source-expand-folds" ], id=>
        {
            ChangeSourceFolding( id );
        } );
        _commandRouter.Register( [ "source-go-line", "source-match-bracket", "source-match-tag", "source-open-reference" ], async id=>
        {
            SourceNavigationTask = NavigateSourceAsync( id );
            await SourceNavigationTask;
        } );
        _commandRouter.Register( "source-find", ( )=>FindSourceAsync( false ) );
        _commandRouter.Register( "source-replace", ( )=>FindSourceAsync( true ) );
        _commandRouter.Register( "source-complete", ( )=>CompleteSourceAsync( ) );
        _commandRouter.Register( [ "source-wrap", "source-unwrap", "source-rename" ], async id=>
        {
            await EditSourceStructureAsync( id );
        } );
        _commandRouter.Register( "source-view-preferences", ( )=>EditSourceViewAsync( ) );
        _commandRouter.Register( "document-view-preferences", ( )=>EditPresentationAsync( false ) );
        _commandRouter.Register( "reset-document-view", ( )=>EditPresentationAsync( true ) );
        _commandRouter.Register( [ "pages" ], async id=>
        {
            State.Flow = DocumentFlow.Pages;
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( [ "continuous" ], async id=>
        {
            State.Flow = DocumentFlow.Continuous;
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( [ "ruler" ],
async id=>
        {
            if ( State.Editor == EditorView.Code )
            {
                GlobalStatus.Text = "The ruler is available in Design or Split.";
                return;
            }
            State.ShowRuler = ! State.ShowRuler;
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( "current-html", ( )=>SetBookScopeAsync( BookViewScope.CurrentHtml ) );
        _commandRouter.Register( "entire-epub", ( )=>SetBookScopeAsync( BookViewScope.EntireEpub ) );
        _commandRouter.Register( [ "apply-drafts" ], async id=>
        {
            await Session.ApplyDraftsAsync( );
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( [ "discard-draft" ],
async id=>
        {
            var current = Session.Buffers.FirstOrDefault( b=>b.Side == State.ActiveSide && b.Path == State.ActivePath );
            current?.Discard( );
            await RefreshLiveAsync( );
        } );
        _commandRouter.Register( "undo", ( )=>UndoOrRedoAsync( false ) );
        _commandRouter.Register( "redo", ( )=>UndoOrRedoAsync( true ) );
        _commandRouter.Register( [ "move-tab-left", "move-tab-right" ],
async id=>
        {
            if ( ! _pdfFocused && State.ActivePath is { } moving )
            {
                await MoveDocumentTabAsync( new( State.ActiveSide, moving ), id == "move-tab-left" ? - 1:1 );
            }
        } );
        _commandRouter.Register( [ "close-document" ],
async id=>
        {
            if ( ! _pdfFocused && State.ActivePath is { } closing )
            {
                await CloseDocumentTabAsync( new( State.ActiveSide, closing ) );
            }
            else
            {
                GlobalStatus.Text = "Select an open book document to close.";
            }
        } );
        _commandRouter.Register( "save", ( )=>SaveLiveAsync( ) );
        _commandRouter.Register( "export", ( )=>ExportLiveAsync( ) );
        _commandRouter.Register( [ "open-project" ], async id=>
        {
            var path = await PickLiveAsync( "Open project", [ "*.bookproof" ] );
            if ( path == null )
                return;
            await LoadProjectLiveAsync( path, confirmReplacement:true );
        } );
        _commandRouter.Register( [ "stylesheet" ],
async id=>
        {
            var css = Session.Project.After?.Resources.Keys.FirstOrDefault( p=>p.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) );
            if ( css != null )
            {
                State.ActiveSide = BookSide.Revision;
                State.ActivePath = css;
                State.Scope = BookViewScope.CurrentHtml;
                State.ViewFor( BookSide.Revision, css ).Editor = EditorView.Code;
                State.Editor = EditorView.Code;
                await RefreshLiveAsync( );
            }
        } );
        _commandRouter.Register( "previous", ( )=>MoveLiveChangeAsync( - 1 ) );
        _commandRouter.Register( "next", ( )=>MoveLiveChangeAsync( 1 ) );
        _commandRouter.Register( [ "accept", "reviewed" ],
id=>
        {
            if ( _liveChange != null )
            {
                Session.MarkReviewed( _liveChange, id == "accept" || ! Session.Project.Reviewed.Contains( _liveChange.Fingerprint ) );
                FilterLiveChanges( );
                UpdateLiveCorrection( );
                SaveLabel.Text = "● Unsaved";
            }
        } );
        _commandRouter.Register( [ "restore", "apply-next" ],
async id=>
        {
            if ( _liveChange == null || _liveComparison == null )
                return;
            var replacement = id == "restore" ? _liveChange.BeforeText:this.FindControl<TextBox>( "StudioAfterChange" ) !.Text ?? "";
            var originalAnchor = _liveChange.BeforeStart;
            await Session.ReplaceChangeAsync( _liveComparison, _liveChange, replacement );
            await RefreshLiveAsync( );
            if ( _liveChange == null )
            {
                var queue = this.FindControl<ListBox>( "StudioChanges" ) !;
                var items = queue.Items.OfType<TextChange>( ).ToArray( );
                queue.SelectedItem = items.Where( c=>c.BeforeStart >= originalAnchor ).OrderBy( c=>c.BeforeStart ).FirstOrDefault( ) ?? items.LastOrDefault( );
                await SelectedChangeTask;
            }
        } );
        _commandRouter.Register( "find", ( )=>FocusToolAsync( "focus-find" ) );
        _commandRouter.Register( [ "find-run" ], async id=>
        {
            QueueFind( true );
            await FindTask;
        } );
        _commandRouter.Register( "find-next", ( )=>MoveFindAsync( 1 ) );
        _commandRouter.Register( "find-previous", ( )=>MoveFindAsync( - 1 ) );
        _commandRouter.Register( "find-selected", ( )=>NavigateFindResultAsync( ) );
        _commandRouter.Register( "replace", ( )=>PreviewFindReplacementAsync( false ) );
        _commandRouter.Register( "replace-all", ( )=>PreviewFindReplacementAsync( true ) );
        _commandRouter.Register( "undo-replacement", ( )=>UndoFindReplacementAsync( ) );
        _commandRouter.Register( "report", ( )=>ExportValidationReportAsync( ) );
        _commandRouter.Register( [ "validation" ], async id=>
        {
            await _analysis.PrepareAsync( Session.Project, Session.ChangeVersion, true );
            RenderValidationState( );
            UpdateFileCommands( );
            await FocusToolAsync( "focus-validation" );
        } );
        _commandRouter.Register( [ "sync" ],
id=>
        {
            var sync = Commands[ "sync" ].OfType<Button>( ).Single( b=>b.ContextMenu != null );
            sync.ContextMenu !.Open( sync );
        } );
        _commandRouter.Register( [ "sync-books", "sync-pdf-original", "sync-pdf-revision", "sync-all" ], id=>
        {
            SelectSyncGroup( SyncGroups.Single( g=>g.Id == id ).Group );
        } );
        _commandRouter.Register( "sync-locked", ( )=>SetSyncMode( SynchronizationMode.Locked ) );
        _commandRouter.Register( "sync-manual", ( )=>SetSyncMode( SynchronizationMode.Manual ) );
        _commandRouter.Register( "sync-now", ( )=>StartSynchronization( true ) );
        _commandRouter.Register( "split-scroll-link", ( )=>ToggleSplitScrolling( ) );
        _commandRouter.Register( "collapse-ribbon", ( )=>SetRibbonCollapsed( ! State.RibbonCollapsed ) );
        _commandRouter.Register( "auto-panels", ( )=>RestoreAutomaticPanels( ) );
        _commandRouter.Register( "tool-docking", ( )=>OpenToolDockOptions( ) );
        _commandRouter.Register( [ "hide-inspector" ], async id=>
        {
            if ( ToolDock != null )
            {
                await ChangeToolDockAsync( "hide", "inspector" );
            }
            else
            {
                HideInspector( );
            }
        } );
        _commandRouter.Register( "balance-source-columns", ( )=>BalanceSourceColumns( ) );
        _commandRouter.Register( "focus-source-divider", ( )=>FocusSourceDivider( ) );
        _commandRouter.Register( [ "refresh-outline" ], id=>
        {
            RefreshBookOutline( );
            GlobalStatus.Text = "Book outline refreshed from current drafts";
        } );
        _commandRouter.Register( "zoom-active", ( )=>SetActiveZoomAsync( ZoomSlider.Value / 100 ) );
        _commandRouter.Register( "zoom-reset", ( )=>SetActiveZoomAsync( 1 ) );
        _commandRouter.RegisterPrefix( "tool:",
async id=>
        {
            var parts = id.Split( ':', 3 );
            if ( parts.Length == 3 && ToolDock?.PaneIds.Contains( parts[ 2 ] ) == true )
            {
                await ChangeToolDockAsync( parts[ 1 ], parts[ 2 ] );
            }
        } );
        _commandRouter.RegisterPrefix( "select-style:", id=>ApplySelectedStyleAsync( id[ 13 .. ] ) );
        _commandRouter.RegisterPrefix( "focus-", FocusToolAsync );
        _commandRouter.VerifyCatalog( );
    }

    private async Task SetActiveEditorAsync( EditorView editor )
    {
        if ( State.ActivePath == null )
            return;
        if ( editor != EditorView.Code && Session.BookFor( State.ActiveSide )?.AllDocuments.Any( d=>d.Path == State.ActivePath ) != true )
        {
            GlobalStatus.Text = "Design and Split are available for HTML/XHTML documents. This resource uses Code.";
            return;
        }
        CaptureWorkspaceReading( );
        var view = State.ViewFor( State.ActiveSide, State.ActivePath );
        view.Editor = editor;
        if ( editor != EditorView.Split )
        {
            view.ActiveSubview = editor;
        }

        State.Editor = editor;
        _focusRestoredDocument = true;
        await RefreshLiveAsync( false );
    }

    private async Task<string?> PickLiveAsync( string title, string[ ] patterns )
    {
        if ( OpenPathOverride != null )
            return await OpenPathOverride( title, patterns );
        var picked = await StorageProvider.OpenFilePickerAsync( new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [ new FilePickerFileType( title )
            {
                Patterns = patterns
            } ]
        } );
        return picked.FirstOrDefault( )?.TryGetLocalPath( );
    }
    private async Task<string?> SaveLivePathAsync( string name, string pattern )
        =>SavePathOverride != null ? await SavePathOverride( name, pattern ):( await StorageProvider.SaveFilePickerAsync( new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            ShowOverwritePrompt = true,
            FileTypeChoices = [ new FilePickerFileType( pattern )
            {
                Patterns = [ pattern ]
            } ]
        } ) )?.TryGetLocalPath( );
    private async Task SaveLiveAsync( )
    {
        var session = Session;
        var path = _liveProjectPath ?? await SaveLivePathAsync( Session.Project.RequiresCompatibilityCopy ? "review-compatibility-copy.bookproof":"review.bookproof", "*.bookproof" );
        if ( path == null || ! ReplacementSessionCurrent( session ) )
            return;
        await SaveProjectToAsync( path );
    }
    private async Task ExportLiveAsync( )
    {
        var book = Session.Project.After;
        if ( book == null )
            return;
        var path = await SaveLivePathAsync( System.IO.Path.GetFileNameWithoutExtension( book.Name ) + ".reviewed.epub", "*.epub" );
        if ( path == null )
            return;
        await ExportRevisionToAsync( path );
    }
    internal async Task LoadDemoLiveAsync( )
    {
        await LoadBookAsync( BookSide.Original, await Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) ) );
        await LoadBookAsync( BookSide.Revision, await Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) ) );
        await LoadLivePdfAsync( BundledAssets.Sample( "source.pdf" ), "source.pdf", markDirty:false );
        Session.MarkSaved( );
        await RefreshLiveAsync( );
        SaveLabel.Text = "Demo";
        GlobalStatus.Text = "Demo loaded · local processing";
        Ribbon.SelectedIndex = 3;
    }
    private async Task<bool> ConfirmLiveReplacementAsync( )
    {
        if ( _closed || FileWriteInProgress )
            return false;
        var session = Session;
        var version = session.ChangeVersion;
        if ( ! session.Dirty && ! session.HasDrafts )
            return true;
        var result = ConfirmChoiceOverride != null ? await ConfirmChoiceOverride( ):await ShowUnsavedDialogAsync( );
        if ( ! ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
        {
            GlobalStatus.Text = "Project changed while the confirmation was open. Repeat the operation.";
            return false;
        }
        if ( result == "save" )
        {
            await SaveLiveAsync( );
            return ReplacementSessionCurrent( session ) && ! session.Dirty && ! session.HasDrafts;
        }
        if ( result != "discard" )
            return false;
        foreach ( var buffer in session.Buffers.Where( b=>b.Modified ) )
        {
            buffer.Discard( );
        }

        session.MarkSaved( );
        return true;
    }
    private async Task<string?> ShowUnsavedDialogAsync( )
    {
        var dialog = new Window
        {
            Name = "StudioUnsavedDialog",
            Classes =
            {
                "studio"
            },
            Title = "Unsaved project",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var panel = new StackPanel
        {
            Margin = new Thickness( 20 ),
            Spacing = 16,
            Children =
            {
                new TextBlock
                {
                    Text = "Save the current project before continuing? Save includes all source drafts. Discard discards all unapplied source drafts across open and inactive files. Cancel keeps the current session.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                }
            }
        };
        var choices = Row( );
        foreach ( var ( label, value ) in new[ ]
        {
            ( "Save", "save" ),
            ( "Discard", "discard" ),
            ( "Cancel", "cancel" )
        } )
        {
            var b = new Button
            {
                Content = label
            };
            b.Click += ( _, _ )=>dialog.Close( value );
            choices.Children.Add( b );
        }
        panel.Children.Add( choices );
        dialog.Content = panel;
        return await dialog.ShowDialog<string>( this );
    }
}
