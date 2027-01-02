using System.Globalization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    partial void RegisterReferenceCommands();

    private readonly CommandRouter _commandRouter;

    internal Task CommandTask => _commandRouter.LastExecution;

    private bool _liveClosingApproved;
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
        PlacedCommands.Attach( StartCommand );
        AttachBesideText();
        RegisterCommands();
        _actionsAttached = true;
        StyleInspector.Attach();
        AttachFindActions();
        AttachZoomActions();
        AttachDocumentTabActions();
        AttachRibbonActions();
        AttachDocumentAndReviewEvents();
        AttachPdfActions();
        AttachWorkspaceKeys( this, _navigation.Tree, InlineFormattingCommands.ToggleIds, () => Views[ State.ActiveSide ].HasKeyboard || ActiveCode is { IsKeyboardFocusWithin: true } );
        KeyboardEscape.AttachRegions( this, Ribbon, LeftHost, DocumentHost, InspectorHost, _status.Root );
        SelectionToolbar.Attach( DocumentHost );
        AttachPasteShortcuts();
        AttachProjectLifecycle();
        InitializeToolDocking();
        _ = RefreshAfterStructureChangeAsync();
    }

    /// <summary>The keys that work in the main window and in the window of a floating document.</summary>
    private void AttachWorkspaceKeys( Control window, Control? outline, IReadOnlyCollection<string> documentCommands, Func<bool> enterDocument )
    {
        SearchShortcuts.Attach( window, TimeSpan.FromMilliseconds( Options.Timing.DoubleShiftMilliseconds ), key => _commandRouter.Shortcut( key ), StartFromKey );
        KeyboardEscape.Attach( window );
        FindController.AttachKeys( window, StartFromKey );
        Shortcuts.Attach( window, outline, documentCommands, enterDocument );
    }

    private void AttachDocumentAndReviewEvents()
    {
        Activity.WaitWhenIdle( () => SplitView.PreviewUpdateTask );
        Activity.WaitWhenIdle( () => SelectedChangeTask );
        Activity.WaitWhenIdle( () => ProblemNavigationTask );
        Activity.WaitWhenSettled( () => PositionStatusTask );
        Explorer.Attach( _navigation.Tree, NavigationHost, InspectResource, () => UiText.Book );
        ReviewActions.Attach();
    }

    private WorkspaceShortcuts Shortcuts => field ??= new( _commandRouter, StartFromKey );

    /// <summary>Starts the command of a key. While a dialog waits for its answer no window of the workspace takes one (#63).</summary>
    private void StartFromKey( string id )
    {
        if ( App.DialogAbove( this ) is null )
        {
            StartCommand( id );
        }
    }

    private void AttachProjectLifecycle()
    {
        Closing += ( _, e ) => Events.Start( async () =>
        {
            try
            {
                await ProjectReader.RequestCloseAsync( () => e.Cancel = true, _liveClosingApproved );
            }
            catch ( Exception ex )
            {
                ShowOperationFailure( ex, ShellText.Project );
            }
        } );
        Closed += ( _, _ ) =>
        {
            _closed = true;
            _sourceTool?.Show( null );
            StopObservingFileSession();
            CancelSourceWork();
            DisposeSynchronization();
            CleanupLiveViews();
            PdfPages.Retire( _handedOver );
            _printing?.Cancel();
            // A successor window shows the same comparison; it clears it when it closes.
            if ( _handedOver )
                return;
            ProjectReader.CompleteClose();
            _analysis.Clear();
        };
    }

    /// <summary>Dispatches a command; <see cref="WhenIdleAsync"/> waits for it wherever it was started (TD-87, #640).</summary>
    internal Task ExecuteAsync( string id ) => Activity.Track( DispatchCommandAsync( id ) );

    private async Task DispatchCommandAsync( string id )
    {
        CultureInfo.CurrentUICulture = _interfaceCulture;
        var before = GlobalStatus.Text;
        try
        {
            // The focus stays where it was, so a screen reader would not find what the command answered (#709).
            if ( !Refused( await _commandRouter.DispatchAsync( id, _fileWrites, _inputGate, BlockingFileIssue, ShowFileBlockAsync ) )
                && GlobalStatus.Text is { Length: > 0 } outcome && outcome != before && outcome != _restingStatus )
            {
                Announcer.Announce( AnnouncementTopic.Outcome, outcome );
            }
        }
        catch ( Exception error )
        {
            ShowOperationFailure( error, CommandTitle( id ) );
        }
        finally
        {
            DraftStyles.Queue();
        }
    }

    private void RegisterCommands()
    {
        RegisterFileCommands();
        _sessionCommands = _commandRouter.RegisterGroup( RegisterSessionCommands );
        RegisterApplicationMenu();
        RegisterBookNavigation();
        RegisterNamedLayouts();
        RegisterDocumentPaneCommands();
        RegisterRibbonCommands();
        RegisterSourceCommands();
        _commandRouter.RegisterContentGroup( RegisterEditingCommands );
        RegisterCommandMenus();
        RegisterResourceCommands();
        RegisterContentsCommands();
        RegisterFileStructureCommands();
        RegisterPasteCommands();
        RegisterHistoryCommands();
        RegisterWorkspaceCommands();
        PdfPages.RegisterCommands( _commandRouter, UiText.Lookup );
        RegisterDocumentViewCommands();
        RegisterComparisonCommands();
        RegisterStyleCommands();
        RegisterFindCommands();
        RegisterSynchronizationCommands();
        _commandRouter.Register( "licenses", () => DialogViewWindow.ShowAsync<object?>( this,
            new LicensesDialog( BundledAssets.LicenseNames.Select( name => ( name, BundledAssets.License( name ) ) ) ) ) );
        RegisterReferenceCommands();
        PlaceSearch.Register( _commandRouter );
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
        Positions.FocusDocument = true;
        await RefreshAfterDraftEditAsync();
    }

    private Task<string?> PickLiveAsync( string title, string[] patterns )
        => App.AskAsync( this, window => Storage.PickAsync( window.StorageProvider, title, patterns ) );

    private Task<string?> SaveLivePathAsync( string name, string pattern )
        => App.AskAsync( this, window => Storage.SavePathAsync( window.StorageProvider, name, pattern ) );

    private async Task SaveLiveAsync()
    {
        var session = Session;
        // The system of a phone can withdraw the access to a document it once gave, and the project then needs a place again (#575).
        if ( _liveProjectPath is { } lost && !Storage.CanWrite( lost ) )
        {
            GlobalStatus.Text = UiText.Format( UiText.DocumentAccessLost, Path.GetFileName( lost ) );
            _liveProjectPath = null;
        }

        var path = _liveProjectPath ?? await SaveLivePathAsync( FilePatterns.ProjectFileName( Session.Project ), FilePatterns.Project );
        if ( path is null || !ProjectReader.ReplacementSessionCurrent( session ) )
            return;
        await SaveProjectToAsync( path );
    }

    private async Task ExportLiveAsync()
    {
        var session = Session;
        var version = session.ChangeVersion;
        var book = session.Project.After;
        if ( book is null )
            return;
        var name = FilePatterns.ExportBookFileName( book.Name, State.Mode );
        if ( !Storage.SavesToPaths )
        {
            await ExportBrowserBookAsync( name );
            return;
        }
        var path = await SaveLivePathAsync( name, FilePatterns.Epub );
        if ( path is null || !ProjectReader.ReplacementSessionCurrent( session ) || version != session.ChangeVersion )
            return;
        await ExportRevisionToAsync( path );
    }

    internal async Task LoadDemoLiveAsync()
    {
        await LoadBookAsync( BookSide.Original, await Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) ) );
        await LoadBookAsync( BookSide.Revision, await Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) ) );
        await PdfPages.OpenAsync( [ .. BundledAssets.Sample( "source.pdf" ) ], "source.pdf", markDirty: false );
        SetWorkMode( WorkMode.Edit );
        Session.MarkSaved();
        await RefreshAfterStructureChangeAsync();
        SaveLabel.Text = UiText.Demo;
        GlobalStatus.Text = UiText.DemoLoadedLocalProcessing;
    }
}
