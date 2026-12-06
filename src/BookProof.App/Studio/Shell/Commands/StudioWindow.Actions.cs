using Avalonia.Input;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly CommandRouter _commandRouter;

    private bool CommandExecuting => _commandRouter.IsExecuting;

    internal Task CommandTask => _commandRouter.LastExecution;

    private bool _liveClosingApproved;
    private readonly SuppressionScope _confirmingClose = new();
    internal Task StartupTask = Task.CompletedTask;

    internal void CloseTestSession()
    {
        _liveClosingApproved = true;
        Close();
    }

    private string? _liveProjectPath;

    private void AttachActions()
    {
        ObserveFileSession();
        _inputGate.Changed += UpdateFileCommands;
        Appearance.Load();
        foreach ( var ( id, controls ) in Commands )
        {
            foreach ( var control in controls )
            {
                if ( control is Button button )
                {
                    button.Click += ( _, _ ) => StartCommand( id );
                }
                else if ( control is MenuItem menu )
                {
                    menu.Click += ( _, _ ) => StartCommand( id );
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
        AttachInlineFormattingShortcuts();
        AttachPasteShortcuts();
        AttachProjectLifecycle();
        InitializeToolDocking();
        _ = RefreshLiveAsync();
    }

    private void AttachDocumentAndReviewEvents()
    {
        DocumentTabs.SelectionChanged += ( _, _ ) => Events.Start( async () =>
        {
            if ( _rendering.Suppressed )
                return;
            if ( DocumentTabs.SelectedItem is TabItem { Tag: BookSide side } && Session.BookFor( side ) is { } book )
            {
                if ( State.ResourceFor( side, book ) is { } path )
                {
                    ActivateBookSource( side, path );
                }

                return;
            }

            if ( DocumentTabs.SelectedItem is not TabItem { Tag: DocumentLocation location } )
                return;
            if ( location.Side == State.ActiveSide && location.Path == State.ActivePath )
                return;
            ActivateBookSource( location.Side, location.Path );
            await RefreshLiveAsync().ConfigureAwait(false);
        } );
        _navigation.Tree.SelectionChanged += ( _, _ ) => Events.Start( async () =>
        {
            if ( !_rendering.Suppressed && _navigation.Tree.SelectedItem is TreeViewItem { Tag: ExplorerResource resource } )
            {
                ShowResourceInspection( resource );
                return;
            }
            if ( _rendering.Suppressed )
                return;
            try
            {
                await OpenExplorerLocationAsync( ( _navigation.Tree.SelectedItem as TreeViewItem )?.Tag ).ConfigureAwait(false);
            }
            catch ( Exception ex )
            {
                ShowOperationFailure( ex, UiText.Book, UiText.CouldNotOpenResourceMessage );
            }
        } );
        _navigation.Changes.Results.SelectionChanged += ( _, _ ) =>
        {
            if ( _rendering.Suppressed )
                return;
            _liveChange = _navigation.Changes.Results.SelectedItem as TextChange;
            UpdateLiveCorrection();
            QueueSelectedChange();
        };
        _navigation.Changes.OverviewInvoked += QueueSelectedChange;
        _navigation.Changes.Query.TextChanged += ( _, _ ) =>
        {
            if ( !_rendering.Suppressed )
            {
                FilterLiveChanges();
            }
        };
        _navigation.Changes.Filter.SelectionChanged += ( _, _ ) =>
        {
            if ( !_rendering.Suppressed )
            {
                _navigation.Changes.Filter.AfterDropDownCloses( () => FilterLiveChanges() );
            }
        };
    }

    private void AttachPdfInputEvents()
    {
        _pdfAlignment.Page.ValueChanged += ( _, _ ) => Events.Start( async () =>
        {
            if ( !_settingPdfAlignment.Suppressed )
            {
                await SetLivePdfPageAsync( ( int ) ( _pdfAlignment.Page.Value ?? 1 ), synchronize: false ).ConfigureAwait(false);
            }
        } );
        _pdfAlignment.Offset.ValueChanged += ( _, _ ) => Events.Start( async () =>
        {
            if ( _settingPdfAlignment.Suppressed )
                return;
            var offset = ( int ) ( _pdfAlignment.Offset.Value ?? 0 );
            if ( offset == Session.Project.PageMapping.Offset )
                return;
            CancelSynchronization();
            Session.SetPdfPageOffset( offset );
            SaveLabel.Text = UiText.Unsaved;
            await FollowLivePdfAsync().ConfigureAwait(false);
        } );
        _pdfAlignment.Follow.IsCheckedChanged += ( _, _ ) =>
        {
            if ( _settingPdfAlignment.Suppressed )
                return;
            State.FollowPdf = _pdfAlignment.Follow.IsChecked == true;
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
        KeyboardEscape.Attach( this );
        AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( e.KeyModifiers != KeyModifiers.Alt || e.Key is not ( Key.Down or Key.Up ) )
                return;
            if ( e.Source is Control origin && ( origin is ComboBox || origin.GetVisualAncestors().OfType<ComboBox>().Any() ) )
                return;
            e.Handled = true;
            ChangeShortcutTask = ExecuteAsync( e.Key == Key.Down ? "next" : "previous" );
            await ChangeShortcutTask.ConfigureAwait(false);
        } ),
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
        KeyDown += ( _, e ) => Events.Start( async () =>
        {
            if ( e.Key == Key.F5 && _navigation.Tree.IsKeyboardFocusWithin )
            {
                e.Handled = true;
                await ExecuteAsync( "refresh-outline" ).ConfigureAwait(false);
                return;
            }
            if ( e.KeyModifiers.HasFlag( KeyModifiers.Alt ) )
                return;
            var id = CommandRouter.Shortcut( e );
            if ( id is not null && !InlineCommandIds.Contains( id ) )
            {
                e.Handled = true;
                await ExecuteAsync( id ).ConfigureAwait(false);
            }
        } );
    }

    private void AttachProjectLifecycle()
    {
        Closing += ( _, e ) => Events.Start( async () =>
        {
            if ( FileWriteInProgress )
            {
                e.Cancel = true;
                _closeAfterWrite = true;
                GlobalStatus.Text = UiText.FinishingTheFileWriteBeforeClosing;
                return;
            }
            if ( _liveClosingApproved || Session is { Dirty: false, HasDrafts: false } )
                return;
            e.Cancel = true;
            if ( _confirmingClose.Suppressed )
                return;
            var confirming = _confirmingClose.Enter();
            try
            {
                if ( await ConfirmLiveReplacementAsync().ConfigureAwait(false) )
                {
                    _liveClosingApproved = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post( Close );
                }
            }
            catch ( Exception ex )
            {
                ShowOperationFailure( ex, UiText.Project );
            }
            finally
            {
                confirming.Dispose();
            }
        } );
        Closed += ( _, _ ) =>
        {
            _closed = true;
            _runtime.StyleOptimizer.Reset();
            CancelSourceWork();
            CancelFind();
            DisposeSynchronization();
            if ( _observedSession is not null )
            {
                _observedSession.Changed -= OnFileSessionChanged;
            }
            CleanupLiveViews();
            DisposeLivePdf();
            _printPreviewRefresh.Cancel();
            _printOutput.Cancel();
            // A successor window shows the same comparison; it clears it when it closes.
            if ( !_handedOver )
            {
                _analysis.Clear();
            }
        };
    }

    internal async Task ExecuteAsync( string id )
    {
        System.Globalization.CultureInfo.CurrentUICulture = _interfaceCulture;
        try
        {
            await ExecuteCommandAsync( id ).ConfigureAwait(false);
        }
        catch ( Exception error )
        {
            ShowOperationFailure( error, CommandTitle( id ) );
        }
        finally
        {
            if ( !_closed && !_optimizingStyles.Suppressed && !_applyingDraftStyles.Suppressed )
            {
                BackgroundStyleTask = QueueDraftStylesAsync();
            }
        }
    }

    private async Task ExecuteCommandAsync( string id )
    {
        if ( FileWriteInProgress || _inputGate.IsLocked )
        {
            GlobalStatus.Text = FileWriteInProgress ? UiText.AFileWriteIsInProgressNewEditsRemain : UiText.WaitForTheDocumentChangeToFinish;
            return;
        }
        if ( id is "command-search" or "search-everywhere" )
        {
            await ShowCommandSearchAsync( id == "command-search" ? SearchCategory.Actions : SearchCategory.All ).ConfigureAwait(false);
            return;
        }
        if ( ( id is "save" or "export" ) && FileCommandUnavailable( id ) is { } unavailable )
        {
            if ( BlockingFileIssue() is not null )
            {
                await ShowFileBlockAsync( unavailable ).ConfigureAwait(false);
            }
            else
            {
                GlobalStatus.Text = unavailable;
            }

            return;
        }
        // Validation holds the command router while it runs, so its Cancel is handled here instead of waiting behind it.
        if ( id == CancelValidationCommand )
        {
            if ( !CommandRefused( id ) )
            {
                CancelValidation();
            }

            return;
        }
        if ( CommandExecuting )
            return;
        if ( PdfFocused && id is "view-code" or "view-split" or "view-design" or "pages" or "continuous" or "current-html" or "entire-epub" or "ruler" )
        {
            GlobalStatus.Text = UiText.SelectAnEPUBSourceToChangeItsEditorOr;
            return;
        }
        if ( await _commandRouter.ExecuteAsync( id ).ConfigureAwait(false) is { } reason )
        {
            GlobalStatus.Text = reason;
        }
    }

    private void RegisterCommands()
    {
        RegisterFileCommands();
        RegisterApplicationMenu();
        RegisterBookContents();
        RegisterContentsHistory();
        RegisterNamedLayouts();
        RegisterDocumentTabPin();
        RegisterNotesPanel();
        RegisterRibbonCommands();
        RegisterSourceCommands();
        RegisterInlineFormattingCommands();
        RegisterCharacterFormattingCommands();
        RegisterFontCommands();
        RegisterParagraphCommands();
        RegisterFormatCommands();
        RegisterCommandMenus();
        RegisterClipboardCommands();
        RegisterTypographyCommands();
        RegisterDictionaryLookupCommand();
        RegisterInkCommands();
        RegisterListCommands();
        RegisterLinkCommands();
        RegisterImageCommands();
        RegisterResourceCommands();
        RegisterMetadataCommands();
        RegisterContentsCommands();
        RegisterAttributeCommands();
        RegisterFileStructureCommands();
        RegisterSourceComparisonCommands();
        RegisterChangeTypeCommands();
        RegisterTableCommands();
        RegisterFootnoteCommands();
        RegisterPageMarkerCommands();
        RegisterPasteCommands();
        RegisterHistoryCommands();
        RegisterPendingDraftCommands();
        RegisterWorkspaceCommands();
        RegisterPdfCommands();
        RegisterDocumentViewCommands();
        RegisterComparisonCommands();
        RegisterStyleCommands();
        RegisterFindCommands();
        RegisterSynchronizationCommands();
        _commandRouter.Register( "licenses", () => ShowLicensesAsync() );
        _commandRouter.Register( "import-references", ImportReferencesAsync, () => OperatingSystem.IsBrowser() ? UiText.ReferenceImportDesktopOnly : null );
        _commandRouter.Register( "add-citation", AddCitationAsync, CitationRecordsUnavailable );
        _commandRouter.Register( "link-citation", LinkExistingCitationAsync, CitationRecordsUnavailable );
        RegisterReferenceUsageCommand();
        _commandRouter.Register( "unlink-citations", UnlinkCitationsAsync, UnlinkCitationsUnavailable );
        _commandRouter.Register( "edit-citation", EditCitationAsync, EditCitationUnavailable );
        _commandRouter.Register( "citation-library", BrowseZoteroLibraryAsync, ZoteroLibraryUnavailable );
        _commandRouter.Register( "zotero-connect", ConnectZoteroAsync, () => OperatingSystem.IsBrowser() ? UiText.ZoteroDesktopOnly : null );
        _commandRouter.Register( "citation-style", ChooseCitationStyleAsync, RevisionUnavailable );
        _commandRouter.Register( InsertBibliographyCommand, InsertBibliographyAsync, InsertBibliographyUnavailable );
        _commandRouter.Register( RefreshCitationsCommand, RefreshCitationsAsync, RefreshCitationsUnavailable );
        _commandRouter.Register( "zotero-web-connect", ConnectZoteroWebAsync, ZoteroWebConnectUnavailable );
        _commandRouter.Register( "zotero-web-refresh", RefreshZoteroWebAsync, ZoteroWebRefreshUnavailable );
        _commandRouter.Register( "zotero-web-disconnect", DisconnectZoteroWeb, ZoteroWebDisconnectUnavailable );
        _commandRouter.Register( "accessibility-audit", AuditAccessibilityAsync, RevisionUnavailable );
        _commandRouter.Register( "command-search", () => ShowCommandSearchAsync() );
        _commandRouter.Register( "search-everywhere", () => ShowCommandSearchAsync( SearchCategory.All ) );
        _commandRouter.VerifyCatalog( Commands.Keys );
    }

    private async Task SetActiveEditorAsync( EditorView editor )
    {
        if ( State.ActivePath is null )
            return;
        if ( editor != EditorView.Code && Session.BookFor( State.ActiveSide )?.FindDocument( State.ActivePath ) is null )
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
        await RefreshLiveAsync( false ).ConfigureAwait(false);
    }

    private Task<string?> PickLiveAsync( string title, string[] patterns )
        => Storage.PickAsync( StorageProvider, title, patterns );

    private Task<string?> SaveLivePathAsync( string name, string pattern )
        => Storage.SavePathAsync( StorageProvider, name, pattern );

    private async Task SaveLiveAsync()
    {
        var session = Session;
        var path = _liveProjectPath ?? await SaveLivePathAsync( FilePatterns.ProjectFileName( Session.Project ), FilePatterns.Project ).ConfigureAwait(false);
        if ( path is null || !ReplacementSessionCurrent( session ) )
            return;
        await SaveProjectToAsync( path ).ConfigureAwait(false);
    }

    private async Task ExportLiveAsync()
    {
        var book = Session.Project.After;
        if ( book is null )
            return;
        var name = FilePatterns.ExportBookFileName( book.Name, State.Mode );
        if ( OperatingSystem.IsBrowser() )
        {
            await ExportBrowserBookAsync( name ).ConfigureAwait(false);
            return;
        }
        var path = await SaveLivePathAsync( name, FilePatterns.Epub ).ConfigureAwait(false);
        if ( path is null )
            return;
        await ExportRevisionToAsync( path ).ConfigureAwait(false);
    }

    internal async Task LoadDemoLiveAsync()
    {
        await LoadBookAsync( BookSide.Original, await Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) ).ConfigureAwait(false) ).ConfigureAwait(false);
        await LoadBookAsync( BookSide.Revision, await Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) ).ConfigureAwait(false) ).ConfigureAwait(false);
        if ( PdfRasterizer.IsSupported )
        {
            await LoadLivePdfAsync( BundledAssets.Sample( "source.pdf" ), "source.pdf", markDirty: false ).ConfigureAwait(false);
        }
        SetWorkMode( WorkMode.Edit );
        Session.MarkSaved();
        await RefreshLiveAsync().ConfigureAwait(false);
        SaveLabel.Text = UiText.Demo;
        GlobalStatus.Text = UiText.DemoLoadedLocalProcessing;
    }

    private async Task<bool> ConfirmLiveReplacementAsync()
    {
        if ( _closed || FileWriteInProgress )
            return false;
        var session = Session;
        var version = session.ChangeVersion;
        if ( session is { Dirty: false, HasDrafts: false } )
            return true;
        var result = await Choices.UnsavedProjectAsync( this ).ConfigureAwait(false);
        if ( !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
        {
            GlobalStatus.Text = UiText.ProjectChangedWhileTheConfirmationWasOpenRepeatThe;
            return false;
        }
        if ( result == ConfirmationChoice.Save )
        {
            await SaveLiveAsync().ConfigureAwait(false);
            return ReplacementSessionCurrent( session ) && session is { Dirty: false, HasDrafts: false };
        }
        if ( result != ConfirmationChoice.Discard )
            return false;
        foreach ( var buffer in session.Buffers.Where( b => b.Modified ) )
        {
            buffer.Discard();
        }

        session.MarkSaved();
        return true;
    }
}
