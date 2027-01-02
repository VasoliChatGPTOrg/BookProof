using System.Reflection;
using Avalonia.Threading;
using Vipl.BookProof.Findings.Navigation;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: kept, it runs the replacement of the session itself.
    private readonly LatestOperation _inputReplacement = new();

    private Task ReplaceInputAsync( Func<LatestOperation.Ticket, Task> replace ) => _closed ? Task.CompletedTask : _inputReplacement.RunAsync( async request =>
    {
        using var report = Work.Begin( WorkKind.Opening, UiText.WorkOpening, _inputReplacement.Cancel );
        await replace( request );
    } );

    private SessionObservation? _observation;

    private SessionScope<EditingSession>? SessionParticipants => _observation?.Participants;

    /// <summary>
    /// What the window features keep for the document in view (#648, #661). A feature registers its view in its own
    /// registration method; a window operation that a view resets states that method in its session policy.
    /// </summary>
    private SessionViews SessionViews => field ??= new( () => _observation );

    private readonly InputGate _inputGate = new();
    private Control? _keyboardBeside;

    private static readonly FileCommandRules FileRules = new();
    private readonly FileWriteState _fileWrites = new();
    private bool _closed;

    private bool FileWriteInProgress => _fileWrites.InProgress;

    /// <summary>
    /// Give registered modules a fresh scope for this view of the session and every window feature a fresh view of it
    /// (#648, #661). The features register their views themselves, so this owner names none of them; it resets only the
    /// file writes it owns. Window-owned operations reset in a registered view or in <see cref="RetireLiveWorkspace"/>
    /// under the TD-81 lifecycle check (#634).
    /// </summary>
    private void ObserveFileSession()
    {
        StopObservingFileSession();
        var observation = new SessionObservation( Session, _runtime.OpenSession, DispatchSessionChange,
            session => !_closed && ReferenceEquals( Session, session ), _ => RefreshSession() );
        _observation = observation;
        _fileWrites.ClearFailures();
        SessionViews.OpenIn( observation );
    }

    private void StopObservingFileSession()
    {
        var previous = _observation;
        _observation = null;
        previous?.Dispose();
    }

    private static void DispatchSessionChange( Action deliver )
    {
        if ( Dispatcher.UIThread.CheckAccess() )
        {
            deliver();
        }
        else
        {
            Dispatcher.UIThread.Post( deliver );
        }
    }

    /// <summary>What the window itself shows of a changed document; each feature follows the change in its own view (#648).</summary>
    private void RefreshSession()
    {
        UpdateFileCommands();
        _recovery?.Schedule();
        PositionIndicator.Queue();
    }

    private string? FileCommandUnavailable( string id ) => FileRules.Unavailable( id, _fileWrites.Active, Session, _analysis.Validation );

    private ImmutableArray<string> _sessionCommands = [];

    private void RegisterSessionCommands()
    {
        RegisterProjectCommands();
        RegisterDraftActions();
        RegisterWorkspaceActivation();
        RegisterMetadataCommands();
        ProblemNavigation.RegisterAudit( _commandRouter, _sourceEdits.RunAsync, RevisionUnavailable );
    }

    /// <summary>
    /// The floating windows wait while the workspace does. What is typed into one of them would miss the save that is running, and the next save
    /// joins that one. The control that had the keyboard there has it again afterwards (#63).
    /// </summary>
    private void UpdateFloatingInput()
    {
        var waiting = FileWriteInProgress || _inputGate.IsLocked;
        if ( waiting )
        {
            _keyboardBeside ??= App.KeyboardBeside( this );
        }

        foreach ( var window in ( ToolDock?.PaneIds ?? [] ).Select( id => ToolDock!.FloatingWindow( id ) ).Append( FloatingDocumentWindow ) )
        {
            window?.IsEnabled = !waiting;
        }

        if ( waiting || _keyboardBeside is not { } control )
            return;
        _keyboardBeside = null;
        App.ReturnKeyboard( control );
    }

    private void UpdateFileCommands()
    {
        UpdateFloatingInput();
        Views.UpdateHeaders( Session, PdfFocused );
        TabActions.UpdateDocumentTabStates();
        UpdateZoomStatus();
        UpdateHistoryCommands();
        UpdateCommandAvailability( StyleCommands.LibraryCommands );
        UpdateContentCommands();
        UpdateCommandAvailability( _sessionCommands );
        ValidationReportCommands.Refresh( Commands, ReportUnavailable(), _fileWrites.FailureFor( FileWrite.Report ) );
        WriteStatus.Refresh( Session, _liveProjectPath is not null, SaveLabel, Announcer );
    }

    private FileWriteStatus WriteStatus => field ??= new( _fileWrites, Commands, FileCommandUnavailable );

    private string?[] ProtectedFileInputs() => [
        Session.Project.Before?.SourcePath, Session.Project.After?.SourcePath, PdfPages.Scan.SourcePath,
        _liveProjectPath, Session.Project.CompatibilitySourcePath
    ];

    /// <summary>Returns focus to the editor that was active before the write, unless a floating window has it, and performs a close that waited for it.</summary>
    private void ResumeAfterFileWrite()
    {
        if ( !_closed && !State.PdfFocused && App.KeyboardBeside( this ) is null && ActiveCode is { } editor )
        {
            editor.TextArea.Focus();
        }

        ProjectReader.ResumeClose();
    }

    internal Task ExportRevisionToAsync( string path )
        => Writes.ExportRevisionAsync(
            ( book, protectedPaths ) => EpubExport.ValidateDestination( book, path, protectedPaths ),
            ( book, protectedPaths ) => Storage.WriteRevisionAsync( book, path, protectedPaths ) );

    internal Task SaveProjectToAsync( string path ) => Writes.SaveProjectToAsync( path );

    private ProjectWrites Writes => field ??= new( new ProjectWriteHost( this ), _fileWrites, FileRules );

    private sealed class ProjectWriteHost( StudioWindow window ) : FeatureHost( window ), IProjectWriteHost
    {
        public ValidationCheck Validation => Window._analysis.Validation;

        public string?[] ProtectedFileInputs() => Window.ProtectedFileInputs();

        public Task SaveAsync( ReviewProject project, string path ) => Window.Storage.SaveProjectAsync( project, path );

        public void RememberProject( string path )
        {
            Window._liveProjectPath = path;
            Window._runtime.RecentFiles.Remember( RecentFileKind.Project, path );
        }

        public Task ClearRecoveryAsync() => Window._recovery?.ClearAfterSaveAsync() ?? Task.CompletedTask;

        public void ReportSave( bool current )
        {
            Window.SaveLabel.Text = current ? ShellText.Saved : ShellText.Unsaved;
            Window.GlobalStatus.Text = current ? ShellText.ProjectSaved : UiText.ProjectSnapshotSavedNewerChangesRemainUnsaved;
            Window.Announcer.Announce( AnnouncementTopic.Save, Window.GlobalStatus.Text );
        }

        public void ReportExport( string message ) => Window.GlobalStatus.Text = message;

        public IDisposable SuspendInput()
        {
            Window.CancelSynchronization();
            if ( !Window.PositionStatusTask.IsCompleted )
            {
                Window.PositionIndicator.Defer();
            }

            return Window._inputGate.Lock( Window.DocumentHost, Window.LeftHost, Window.InspectorHost );
        }

        public void ResumeInput( bool restoreFocus )
        {
            if ( restoreFocus )
            {
                Window.ResumeAfterFileWrite();
            }

            Window.PositionIndicator.Resume();
        }
    }

    private ProjectInputs<PdfSourceInfo> ProjectReader => field ??= new( new ProjectInputHost( this ), _fileWrites );

    private sealed class ProjectInputHost( StudioWindow window, RecentWorkspaceFile? relocated = null ) : FeatureHost( window ), IProjectInputHost<PdfSourceInfo>
    {
        public void ScheduleClose( Func<bool> stillCurrent ) => Dispatcher.UIThread.Post( () =>
        {
            if ( stillCurrent() )
            {
                Window.Close();
            }
        } );

        public Task<( ReviewProject Project, PdfSourceInfo? Pdf )> ReadProjectAsync( string path, string? scan, CancellationToken ct ) =>
            Window._files.ReadProjectAsync( path, scan, ct );

        public Task<ConfirmationChoice> UnsavedProjectAsync() => Window.Choices.UnsavedProjectAsync( Window );

        public Task<ConfirmationChoice> ConfirmPdfAsync() => Window.Choices.ReplacePdfAsync( Window );

        public Task SaveAsync() => Window.SaveLiveAsync();

        public Task PresentProjectAsync( ReviewProject project, string path, PdfSourceInfo? pdf, Action finish ) =>
            Window.PresentWorkspaceAsync( () => Window.AdoptProject( project, path ), () => Window.ShowProjectAsync( pdf ), finish );

        public Task LoadBookAsync( BookSide side, Book book ) => Window.LoadBookAsync( side, book );

        public Task LoadPdfAsync( ImmutableArray<byte> bytes, string name, string? path, PdfSourceInfo prepared ) =>
            Window.PdfPages.OpenAsync( bytes, name, path, prepared );

        public void RestoreProjectPath( string? path ) => Window._liveProjectPath = path;

        public void UpdateFileCommands() => Window.UpdateFileCommands();

        public void Remember( RecentFileKind kind, string path ) => Window._runtime.RecentFiles.Remember( kind, path, relocated );

        public void Status( string message ) => Window.GlobalStatus.Text = message;
    }

    internal Task LoadProjectLiveAsync( string path, bool confirmReplacement = false )
        => OpenPathAsync( new( RecentFileKind.Project, path ), confirmReplacement );

    /// <summary>
    /// Retires the current views, makes another workspace current and shows it with its saved mode, docking, ribbon, PDF focus,
    /// tool layout and reading positions. Opening a project and handing a workspace to a window in another interface language
    /// share it; <paramref name="finish"/> runs while the restored tool layout is still being applied.
    /// </summary>
    private async Task PresentWorkspaceAsync( Action adopt, Func<Task> show, Action finish )
    {
        // The lease also covers failure before the Shell has restored input and focus.
        using var inputs = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
        RetireLiveWorkspace();
        using ( _restoringToolLayout.Enter() )
        {
            adopt();
            await Arrangement.PresentAsync( show, inputs.Dispose, finish );
        }
    }

    /// <summary>Discards the views, reveal reads, PDF data and style selection of the workspace being replaced.</summary>
    private void RetireLiveWorkspace()
    {
        CleanupLiveViews();
        Positions.ClearReveals();
        PdfPages.Clear();
        PdfPages.Scan.SourcePath = null;
        StyleInspector.StyleSelection = null;
    }

    /// <summary>Makes the opened project's workspace and a new session current; a compatibility copy keeps no save path.</summary>
    private void AdoptProject( ReviewProject project, string? path )
    {
        State = project.Workspace;
        Session = new EditingSession( project );
        _liveProjectPath = project.RequiresCompatibilityCopy ? null : path;
        ObserveFileSession();
        ReviewActions.ForgetSelection();
    }

    /// <summary>Shows the project with its prepared scan, keeping the saved PDF mapping, or refreshes it without a scan.</summary>
    private Task ShowProjectAsync( PdfSourceInfo? pdf ) => pdf is null
        ? RefreshAfterStructureChangeAsync()
        : PdfPages.RestoreAsync( prepared: pdf );

    private void FocusActiveCode()
    {
        if ( ActiveCode is not { } editor )
            return;
        Activate();
        editor.TextArea.Focus();
    }

    internal Task OpenBookFromPathAsync( BookSide side, string path )
        => OpenPathAsync( new( side == BookSide.Original ? RecentFileKind.Original : RecentFileKind.Revision, path ), true );

    internal Task OpenPdfFromPathAsync( string path ) => OpenPathAsync( new( RecentFileKind.Pdf, path ), true );

    // Samples have no writable source path and use the same replacement checks as a picked document.
    private Task OpenSampleAsync( string name ) => ReplaceInputAsync( request =>
    {
        if ( name == "source.pdf" )
        {
            return ProjectReader.OpenPdfAsync( async token =>
            {
                await using var stream = new MemoryStream( BundledAssets.Sample( name ), writable: false );
                return await _files.Scans.ReadAsync( stream, token );
            },
                name,
                null,
                request );
        }

        var side = name == "revision.epub" ? BookSide.Revision : BookSide.Original;
        return ProjectReader.OpenBookAsync( side, token => Book.LoadBytesAsync( name, BundledAssets.Sample( name ), ct: token ), null, request );
    } );

    private Task OpenRecentAsync( RecentWorkspaceFile entry ) => OpenPathAsync( entry, true, offerRelocation: true, preview: true );

    private Task OpenPathAsync( RecentWorkspaceFile entry, bool confirmReplacement, bool offerRelocation = false, bool preview = false ) => ReplaceInputAsync( async request =>
    {
        var path = entry.Path;
        var reader = ProjectReader;
        // Phone paths can stand for security-scoped documents. Refresh them before trying to read the file (#575).
        await Storage.RefreshAsync( StorageProvider, path );
        if ( offerRelocation && OperatingSystem.IsWindows() && !await Task.Run( () => File.Exists( entry.Path ), request.Token ) )
        {
            if ( !request.IsCurrent || await LocateRecentAsync( entry ) is not { } replacement )
                return;
            path = replacement;
            // Only the successful input callback may change the history. A rejected draft replacement keeps the old path.
            reader = new( new ProjectInputHost( this, entry ), _fileWrites );
        }

        if ( !request.IsCurrent )
            return;
        switch ( entry.Kind )
        {
            case RecentFileKind.Project:
                await reader.LoadProjectAsync( path, confirmReplacement, request );
                break;
            case RecentFileKind.Pdf:
                await reader.OpenPdfAsync( token => _files.Scans.ReadAsync( path, token ), Path.GetFileName( path ), path, request,
                    preview ? bytes => PreviewScanAsync( path, bytes, request ) : null );
                break;
            case RecentFileKind.Original:
            case RecentFileKind.Revision:
                var side = entry.Kind == RecentFileKind.Original ? BookSide.Original : BookSide.Revision;
                await reader.OpenBookAsync( side, token => WorkspaceFiles.ReadBookAsync( path, token ), path, request,
                    preview && side == BookSide.Original ? book => PreviewOriginalAsync( path, book ) : null );
                break;
            default:
                throw new ArgumentOutOfRangeException( nameof( entry ) );
        }
    } );

    private Task<string?> LocateRecentAsync( RecentWorkspaceFile entry ) =>
        PickLiveAsync( UiText.Format( ShellText.LocateMissingFile, Path.GetFileName( entry.Path ) ),
            entry.Kind switch
            {
                RecentFileKind.Project => [ FilePatterns.Project ],
                RecentFileKind.Pdf => [ FilePatterns.Pdf ],
                RecentFileKind.Original => FilePatterns.OriginalBook,
                RecentFileKind.Revision => [ FilePatterns.Epub ],
                _ => throw new ArgumentOutOfRangeException( nameof( entry ) )
            } );

    private FileBlockNavigator FileBlocks => field ??= new( new ProblemNavigationHost( this ) );

    private string? BlockingFileIssue() => FileRules.BlockingIssue( _fileWrites.Active, Session, _analysis.Validation );

    private Task ShowFileBlockAsync( string reason ) =>
        FileBlocks.ShowAsync( reason, !_commandRouter.IsExecuting || _commandRouter.CurrentId == "show-blocking-error" );

    private string? ReportUnavailable() => FileRules.ReportUnavailable( _fileWrites.Active, _analysis.Validation );

    private ValidationReports Reports => field ??= new( _analysis, () => _closed ? null : Session );

    private ValidationReportOutput ReportOutput => field ??= new(
        typeof( App ).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? typeof( App ).Assembly.GetName().Version?.ToString() ?? "unknown",
        () => _closed || WorkspaceSession is null ? ShellText.WorkspaceNotIncluded : ReportUnavailable(),
        extension => SaveLivePathAsync( FilePatterns.ReportFileName( extension ), FilePatterns.Report( extension ) ),
        ProtectedFileInputs,
        write => Writes.WriteFileAsync( FileWrite.Report, write ),
        ( report, path, inputs ) => Storage.WriteReportAsync( report, path, inputs ),
        message => GlobalStatus.Text = message );

    internal ValidationReportDocument CreateValidationReport() => Reports.Create( Session, ReportOutput.ApplicationVersion );

    internal Task ExportValidationReportToAsync( string path ) => Reports.ExportAsync( path, ReportOutput );

    private async Task PickAndOpenAsync( string title, string[] patterns, Func<string, Task> open )
    {
        if ( await PickLiveAsync( title, patterns ) is { } path )
        {
            await open( path );
        }
    }

    /// <summary>Asks for the book of one source and opens it; cancelling the choice changes nothing.</summary>
    private Task ChooseBookSourceAsync( BookSide side )
    {
        var title = side == BookSide.Revision ? ShellText.OpenEpub : ShellText.OpenOriginalBook;
        var patterns = side == BookSide.Original ? FilePatterns.OriginalBook : [ FilePatterns.Epub ];
        return OperatingSystem.IsBrowser()
            ? OpenBrowserBookAsync( side, title, patterns )
            : PickAndOpenAsync( title, patterns, path => side == BookSide.Original
                ? OpenPathAsync( new( RecentFileKind.Original, path ), true, preview: true )
                : OpenBookFromPathAsync( side, path ) );
    }

    // #733. A picker may outlive the selected file. Never switch its output to a different draft.
    private async Task ExportXhtmlAsync()
    {
        var session = Session;
        if ( session.ActiveBuffer is not { Side: BookSide.Revision, Error: null } buffer || session.Project.After?.FindDocument( buffer.Path ) is null )
            return;
        var version = buffer.Revision;
        var name = Path.ChangeExtension( Path.GetFileName( buffer.Path ), EpubFormat.XhtmlExtension );
        var destination = await SaveLivePathAsync( name, FilePatterns.Xhtml );
        if ( destination is null || !ProjectReader.ReplacementSessionCurrent( session ) || !ReferenceEquals( session.ActiveBuffer, buffer ) || version != buffer.Revision )
            return;
        var source = buffer.Draft;
        var inputs = ProtectedFileInputs();
        await Writes.WriteFileAsync( FileWrite.Xhtml,
            async () =>
        {
            await Storage.WriteXhtmlAsync( source, destination, inputs );
            if ( !_closed && ReferenceEquals( Session, session ) )
            {
                GlobalStatus.Text = ShellText.XhtmlExported;
            }
        } );
    }

    private void RegisterFileCommands()
    {
        ProjectFileCommands files = new( () => _closed ? null : WorkspaceSession, _fileWrites, () => _analysis.Validation, FileRules );
        files.Register( _commandRouter, new( ChooseBookSourceAsync, RemoveBookAsync, ChoosePdfAsync, ChooseProjectAsync,
            SaveLiveAsync, ExportLiveAsync, ExportXhtmlAsync, AttachPublishing(), ShowFileBlockAsync, status => GlobalStatus.Text = status ) );
        Reports.Register( _commandRouter, ReportOutput );
    }

    private Task ChoosePdfAsync() => OperatingSystem.IsBrowser()
        ? OpenBrowserPdfAsync()
        : PickAndOpenAsync( UiText.OriginalPDF, [ FilePatterns.Pdf ], path => OpenPathAsync( new( RecentFileKind.Pdf, path ), true, preview: true ) );

    private Task ChooseProjectAsync() => PickAndOpenAsync( ShellText.OpenProject, [ FilePatterns.Project ], path => LoadProjectLiveAsync( path, confirmReplacement: true ) );
}
