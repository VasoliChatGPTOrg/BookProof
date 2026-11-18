using Avalonia.Input;
using Avalonia.VisualTree;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly CommandRouter _commandRouter;

    private bool _executing => _commandRouter.IsExecuting;

    internal Task CommandTask => _commandRouter.LastExecution;

    private bool _liveClosingApproved, _confirmingClose;
    internal Func<Task<string>>? ConfirmChoiceOverride;
    internal Task StartupTask = Task.CompletedTask;

    internal void CloseTestSession()
    {
        _liveClosingApproved = true;
        Close();
    }

    private string? _liveProjectPath;

    private void AttachActions()
    {
        Session = new EditingSession( workspace: State );
        ObserveFileSession();
        _inputGate.Changed += UpdateFileCommands;
        StudioAppearance.Load();
        UpdateAppearanceStatus();
        foreach ( var ( id, controls ) in Commands )
        {
            foreach ( var control in controls )
            {
                if ( control is Button button )
                {
                    button.Click += async ( _, _ ) => await ExecuteAsync( id );
                }
                else if ( control is MenuItem menu )
                {
                    menu.Click += async ( _, _ ) => await ExecuteAsync( id );
                }
            }
        }

        RegisterCommands();
        _actionsAttached = true;
        AttachStyleActions();
        AttachFindActions();
        AttachZoomActions();
        AttachPdfAlignmentActions();
        AttachCommandSearch();
        AttachDocumentTabActions();
        AttachRibbonActions();
        AttachDocumentAndReviewEvents();
        AttachPdfInputEvents();
        AttachWorkspaceShortcuts();
        AttachProjectLifecycle();
        InitializeToolDocking();
        _ = RefreshLiveAsync();
    }

    private void AttachDocumentAndReviewEvents()
    {
        DocumentTabs.SelectionChanged += async ( _, _ ) =>
        {
            if ( _rendering || DocumentTabs.SelectedItem is not TabItem { Tag: DocumentLocation location } )
                return;
            if ( location.Side == State.ActiveSide && location.Path == State.ActivePath )
                return;
            ActivateBookSource( location.Side, location.Path );
            await RefreshLiveAsync();
        };
        _bookTreeControl.SelectionChanged += async ( _, _ ) =>
        {
            if ( !_rendering && _bookTreeControl.SelectedItem is TreeViewItem { Tag: ExplorerResource resource } )
            {
                ShowResourceInspection( resource );
                return;
            }
            if ( _rendering )
                return;
            try
            {
                await OpenExplorerLocationAsync( ( _bookTreeControl.SelectedItem as TreeViewItem )?.Tag );
            }
            catch ( Exception ex )
            {
                GlobalStatus.Text = UiText.Format( UiText.CouldNotOpenResourceMessage, ex.Message );
            }
        };
        _changesPanel.Results.SelectionChanged += ( _, _ ) =>
        {
            if ( _rendering )
                return;
            _liveChange = _changesPanel.Results.SelectedItem as TextChange;
            UpdateLiveCorrection();
            QueueSelectedChange();
        };
        _changesPanel.Query.TextChanged += ( _, _ ) =>
        {
            if ( !_rendering )
            {
                FilterLiveChanges();
            }
        };
        _changesPanel.Filter.SelectionChanged += ( _, _ ) =>
        {
            if ( !_rendering )
            {
                FilterLiveChanges();
            }
        };
    }

    private void AttachPdfInputEvents()
    {
        _pdfAlignmentPageControl.ValueChanged += async ( _, _ ) =>
        {
            if ( _settingPdfAlignment || _livePdfCount == 0 )
                return;
            var page = Math.Clamp( ( int ) ( _pdfAlignmentPageControl.Value ?? 1 ), 1, _livePdfCount );
            if ( page == Session.Project.PdfPage )
                return;
            Session.Project.PdfPage = page;
            Session.Touch();
            try
            {
                await RenderLivePdfAsync();
            }
            catch ( Exception ex )
            {
                GlobalStatus.Text = ex.Message;
            }
        };
        _pdfOffsetControl.ValueChanged += async ( _, _ ) =>
        {
            if ( _settingPdfAlignment )
                return;
            var offset = ( int ) ( _pdfOffsetControl.Value ?? 0 );
            if ( offset == Session.Project.PageMapping.Offset )
                return;
            CancelSynchronization();
            Session.Project.PageMapping.Offset = offset;
            Session.Touch();
            SaveLabel.Text = UiText.Unsaved;
            await FollowLivePdfAsync();
        };
        _pdfFollowControl.IsCheckedChanged += ( _, _ ) =>
        {
            if ( _settingPdfAlignment )
                return;
            State.FollowPdf = _pdfFollowControl.IsChecked == true;
            if ( !State.FollowPdf )
            {
                SelectSyncGroup( SyncPanes.Books );
            }
            else
            {
                SelectSyncGroup( State.EffectiveSyncGroup | SyncPanes.Pdf );
            }
        };
    }

    private void AttachWorkspaceShortcuts()
    {
        AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            if ( e.KeyModifiers != KeyModifiers.Alt || e.Key is not ( Key.Down or Key.Up ) )
                return;
            if ( e.Source is Control origin && ( origin is ComboBox || origin.GetVisualAncestors().OfType<ComboBox>().Any() ) )
                return;
            e.Handled = true;
            ChangeShortcutTask = ExecuteAsync( e.Key == Key.Down ? "next" : "previous" );
            await ChangeShortcutTask;
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
        KeyDown += async ( _, e ) =>
        {
            if ( e.Key == Key.F5 && _bookTreeControl.IsKeyboardFocusWithin )
            {
                e.Handled = true;
                await ExecuteAsync( "refresh-outline" );
                return;
            }
            if ( e.KeyModifiers.HasFlag( KeyModifiers.Alt ) )
                return;
            var id = CommandRouter.Shortcut( e );
            if ( id is not null )
            {
                e.Handled = true;
                await ExecuteAsync( id );
            }
        };
    }

    private void AttachProjectLifecycle()
    {
        Closing += async ( _, e ) =>
        {
            if ( FileWriteInProgress )
            {
                e.Cancel = true;
                _closeAfterWrite = true;
                GlobalStatus.Text = UiText.FinishingTheFileWriteBeforeClosing;
                return;
            }
            if ( _liveClosingApproved || ( !Session.Dirty && !Session.HasDrafts ) )
                return;
            e.Cancel = true;
            if ( _confirmingClose )
                return;
            _confirmingClose = true;
            try
            {
                if ( await ConfirmLiveReplacementAsync() )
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
        Closed += ( _, _ ) =>
        {
            _closed = true;
            _inputReplacement.Dispose();
            _reviewRefresh.Dispose();
            _analysis.Clear();
            CancelSourceNavigation();
            CancelFind();
            DisposeSynchronization();
            if ( _observedSession is not null )
            {
                _observedSession.Changed -= OnFileSessionChanged;
            }
            CleanupLiveViews();
            DisposeLivePdf();
        };
    }

    internal async Task ExecuteAsync( string id )
    {
        if ( FileWriteInProgress || _inputGate.IsLocked )
        {
            GlobalStatus.Text = FileWriteInProgress ? UiText.AFileWriteIsInProgressNewEditsRemain : UiText.WaitForTheDocumentChangeToFinish;
            return;
        }
        if ( id == "command-search" )
        {
            await ShowCommandSearchAsync();
            return;
        }
        if ( ( id is "save" or "export" ) && FileCommandUnavailable( id ) is { } unavailable )
        {
            if ( BlockingFileIssue() is not null )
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
                GlobalStatus.Text = UiText.SelectAnEPUBSourceToChangeItsEditorOr;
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

    private void RegisterCommands()
    {
        RegisterFileCommands();
        RegisterSourceCommands();
        RegisterWorkspaceCommands();
        RegisterPdfCommands();
        RegisterDocumentViewCommands();
        RegisterComparisonCommands();
        RegisterStyleCommands();
        RegisterFindCommands();
        RegisterSynchronizationCommands();
        _commandRouter.Register( "licenses", () => ShowLicensesAsync() );
        _commandRouter.VerifyCatalog();
    }

    private async Task SetActiveEditorAsync( EditorView editor )
    {
        if ( State.ActivePath is null )
            return;
        if ( editor != EditorView.Code && Session.BookFor( State.ActiveSide )?.AllDocuments.Any( d => d.Path == State.ActivePath ) != true )
        {
            GlobalStatus.Text = UiText.DesignAndSplitAreAvailableForHTMLXHTMLDocuments;
            return;
        }
        CaptureWorkspaceReading();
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

    private Task<string?> PickLiveAsync( string title, string[] patterns )
        => OpenPathOverride?.Invoke( title, patterns ) ?? _files.PickAsync( StorageProvider, title, patterns );

    private Task<string?> SaveLivePathAsync( string name, string pattern )
        => SavePathOverride?.Invoke( name, pattern ) ?? _files.SavePathAsync( StorageProvider, name, pattern );

    private async Task SaveLiveAsync()
    {
        var session = Session;
        var path = _liveProjectPath ?? await SaveLivePathAsync( Session.Project.RequiresCompatibilityCopy ? "review-compatibility-copy.bookproof" : "review.bookproof", "*.bookproof" );
        if ( path is null || !ReplacementSessionCurrent( session ) )
            return;
        await SaveProjectToAsync( path );
    }

    private async Task ExportLiveAsync()
    {
        var book = Session.Project.After;
        if ( book is null )
            return;
        var path = await SaveLivePathAsync( System.IO.Path.GetFileNameWithoutExtension( book.Name ) + ".reviewed.epub", "*.epub" );
        if ( path is null )
            return;
        await ExportRevisionToAsync( path );
    }

    internal async Task LoadDemoLiveAsync()
    {
        await LoadBookAsync( BookSide.Original, await Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) ) );
        await LoadBookAsync( BookSide.Revision, await Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) ) );
        await LoadLivePdfAsync( BundledAssets.Sample( "source.pdf" ), "source.pdf", markDirty: false );
        Session.MarkSaved();
        await RefreshLiveAsync();
        SaveLabel.Text = UiText.Demo;
        GlobalStatus.Text = UiText.DemoLoadedLocalProcessing;
        Ribbon.SelectedIndex = 3;
    }

    private async Task<bool> ConfirmLiveReplacementAsync()
    {
        if ( _closed || FileWriteInProgress )
            return false;
        var session = Session;
        var version = session.ChangeVersion;
        if ( !session.Dirty && !session.HasDrafts )
            return true;
        var result = ConfirmChoiceOverride is not null ? await ConfirmChoiceOverride() : await ShowUnsavedDialogAsync();
        if ( !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
        {
            GlobalStatus.Text = UiText.ProjectChangedWhileTheConfirmationWasOpenRepeatThe;
            return false;
        }
        if ( result == "save" )
        {
            await SaveLiveAsync();
            return ReplacementSessionCurrent( session ) && !session.Dirty && !session.HasDrafts;
        }
        if ( result != "discard" )
            return false;
        foreach ( var buffer in session.Buffers.Where( b => b.Modified ) )
        {
            buffer.Discard();
        }

        session.MarkSaved();
        return true;
    }

    private async Task<string?> ShowUnsavedDialogAsync()
    {
        var dialog = new Window
        {
            Name = "StudioUnsavedDialog",
            Classes = { "studio", "studio-confirm-changes-dialog" },
            Title = UiText.UnsavedProject,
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
                    Text = UiText.SaveTheCurrentProjectBeforeContinuingSaveIncludesAll,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                }
            }
        };
        var choices = Row();
        foreach ( var ( label, value ) in new[]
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
            b.Click += ( _, _ ) => dialog.Close( value );
            choices.Children.Add( b );
        }
        panel.Children.Add( choices );
        dialog.Content = panel;
        return await dialog.ShowDialog<string>( this );
    }
}
