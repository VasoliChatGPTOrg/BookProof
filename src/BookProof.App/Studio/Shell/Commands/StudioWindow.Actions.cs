using System.Globalization;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    partial void RegisterReferenceCommands();

    private readonly CommandRouter _commandRouter;

    private bool CommandExecuting => _commandRouter.IsExecuting;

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
        RegisterCommands();
        _actionsAttached = true;
        StyleInspector.Attach();
        AttachFindActions();
        AttachZoomActions();
        AttachPdfAlignmentActions();
        SearchShortcuts.Attach( this, TimeSpan.FromMilliseconds( Options.Timing.DoubleShiftMilliseconds ), key => _commandRouter.Shortcut( key ), StartCommand );
        AttachDocumentTabActions();
        AttachRibbonActions();
        AttachDocumentAndReviewEvents();
        AttachPdfActions();
        AttachWorkspaceShortcuts();
        AttachInlineFormattingShortcuts();
        AttachPasteShortcuts();
        AttachProjectLifecycle();
        InitializeToolDocking();
        _ = RefreshAfterStructureChangeAsync();
    }

    private void AttachDocumentAndReviewEvents()
    {
        Activity.WaitWhenIdle( () => SplitView.PreviewUpdateTask );
        Activity.WaitWhenIdle( () => SelectedChangeTask );
        Activity.WaitWhenIdle( () => ProblemNavigationTask );
        Activity.WaitWhenSettled( () => PositionStatusTask );
        Explorer.Attach( _navigation.Tree, NavigationHost, resource => ShowResourceInspection( resource ), () => UiText.Book );
        _navigation.Changes.Attach( () => _rendering.Suppressed, change =>
        {
            _liveChange = change;
            UpdateLiveCorrection();
        }, QueueSelectedChange, () => FilterLiveChanges() );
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
            if ( _commandRouter.Shortcut( e ) is not { } command )
                return;
            e.Handled = true;
            await ExecuteAsync( command );
        } ),
            RoutingStrategies.Tunnel,
            true );
        KeyDown += ( _, e ) => Events.Start( async () =>
        {
            if ( _navigation.Tree.IsKeyboardFocusWithin && _commandRouter.ExplorerShortcut( e ) is { } refresh )
            {
                e.Handled = true;
                await ExecuteAsync( refresh );
                return;
            }
            if ( e.KeyModifiers.HasFlag( KeyModifiers.Alt ) )
                return;
            var id = _commandRouter.Shortcut( e );
            if ( id is not null && !InlineFormattingCommands.ToggleIds.Contains( id ) )
            {
                e.Handled = true;
                await ExecuteAsync( id );
            }
        } );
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
            DisposeLivePdf();
            _printing?.Cancel();
            // A successor window shows the same comparison; it clears it when it closes.
            if ( !_handedOver )
            {
                _analysis.Clear();
            }
        };
    }

    /// <summary>Dispatches a command; <see cref="WhenIdleAsync"/> waits for it wherever it was started (TD-87, #640).</summary>
    internal Task ExecuteAsync( string id ) => Activity.Track( DispatchCommandAsync( id ) );

    private async Task DispatchCommandAsync( string id )
    {
        CultureInfo.CurrentUICulture = _interfaceCulture;
        try
        {
            if ( await _commandRouter.DispatchAsync( id, _fileWrites, _inputGate, BlockingFileIssue, ShowFileBlockAsync ) is { } reason )
            {
                GlobalStatus.Text = reason;
            }
        }
        catch ( Exception error )
        {
            ShowOperationFailure( error, CommandTitle( id ) );
        }
        finally
        {
            QueueDraftStyles();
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
        RegisterFootnoteCommands();
        RegisterPageMarkerCommands();
        RegisterPasteCommands();
        RegisterHistoryCommands();
        RegisterWorkspaceCommands();
        RegisterPdfCommands();
        RegisterDocumentViewCommands();
        RegisterComparisonCommands();
        RegisterStyleCommands();
        RegisterFindCommands();
        RegisterSynchronizationCommands();
        _commandRouter.Register( "licenses", () => DialogViewWindow.ShowAsync<object?>( this,
            new LicensesDialog( BundledAssets.LicenseNames.Select( name => ( name, BundledAssets.License( name ) ) ) ) ) );
        RegisterReferenceCommands();
        _commandRouter.Register( "command-search", () => PlaceSearch.ShowAsync( SearchCategory.Actions ), CommandExecutionMode.Picker );
        _commandRouter.Register( "search-everywhere", () => PlaceSearch.ShowAsync( SearchCategory.All ), CommandExecutionMode.Picker );
        _commandRouter.VerifyCatalog( Commands.Keys, StudioCommandCatalog.PendingPlacements );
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
        => Storage.PickAsync( StorageProvider, title, patterns );

    private Task<string?> SaveLivePathAsync( string name, string pattern )
        => Storage.SavePathAsync( StorageProvider, name, pattern );

    private async Task SaveLiveAsync()
    {
        var session = Session;
        var path = _liveProjectPath ?? await SaveLivePathAsync( FilePatterns.ProjectFileName( Session.Project ), FilePatterns.Project );
        if ( path is null || !ProjectReader.ReplacementSessionCurrent( session ) )
            return;
        await SaveProjectToAsync( path );
    }

    private async Task ExportLiveAsync()
    {
        var book = Session.Project.After;
        if ( book is null )
            return;
        var name = FilePatterns.ExportBookFileName( book.Name, State.Mode );
        if ( !Storage.SavesToPaths )
        {
            await ExportBrowserBookAsync( name );
            return;
        }
        var path = await SaveLivePathAsync( name, FilePatterns.Epub );
        if ( path is null )
            return;
        await ExportRevisionToAsync( path );
    }

    internal async Task LoadDemoLiveAsync()
    {
        await LoadBookAsync( BookSide.Original, await Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) ) );
        await LoadBookAsync( BookSide.Revision, await Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) ) );
        await LoadLivePdfAsync( BundledAssets.Sample( "source.pdf" ), "source.pdf", markDirty: false );
        SetWorkMode( WorkMode.Edit );
        Session.MarkSaved();
        await RefreshAfterStructureChangeAsync();
        SaveLabel.Text = UiText.Demo;
        GlobalStatus.Text = UiText.DemoLoadedLocalProcessing;
    }
}
