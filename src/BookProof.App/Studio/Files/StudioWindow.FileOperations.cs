using System.Diagnostics;
using System.Reflection;
using Avalonia.Automation;
using Avalonia.Threading;
using Vipl.BookProof.Modules;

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

    private IDisposable? _fileSessionChanges;
    private SessionScope<EditingSession>? _sessionScope;
    private readonly InputGate _inputGate = new();

    private readonly FileWriteState _fileWrites = new();
    private bool _closed, _closeAfterWrite;

    private bool FileWriteInProgress => _fileWrites.InProgress;

    /// <summary>
    /// Give registered modules a fresh scope for this view of the session (#648). Window-owned operations
    /// still reset here or in <see cref="RetireLiveWorkspace"/> under the TD-81 lifecycle check (#634).
    /// </summary>
    private void ObserveFileSession()
    {
        StopObservingFileSession();
        _sessionScope = _runtime.OpenSession( Session );
        _fileSessionChanges = Session.ObserveChanges( DispatchSessionChange, OnFileSessionChanged );
        ObserveDraftStyles();
        _fileWrites.ClearFailures();
        _analysis.Clear();
        ObserveDraftReview();
        StopLiveProofing();
        CancelSourceWork();
        ResetFindForSession();
        ResetAutomationPanel();
        DisposeSynchronization();
        ClearResourceInspection();
    }

    private void StopObservingFileSession()
    {
        _fileSessionChanges?.Dispose();
        _fileSessionChanges = null;
        _sessionScope?.Dispose();
        _sessionScope = null;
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

    private void OnFileSessionChanged( EditingSession session, SessionChangedEventArgs change )
    {
        if ( _closed || !ReferenceEquals( Session, session ) || _sessionScope is not { } scope )
            return;
        // A queued edit can arrive after a newer edit or a save at the same version.
        if ( !IsCurrent() )
            return;
        scope.OnChanged();
        // A participant may have replaced the view or published a newer change inline.
        if ( !ReferenceEquals( scope, _sessionScope ) || !IsCurrent() )
            return;
        CancelSynchronization();
        UpdateSelectedChangeDetails();
        UpdateComparisonFreshness();
        UpdateValidationStatus();
        UpdateFileCommands();
        ScheduleRecovery();
        QueuePositionStatus();
        QueueLiveProofing();
        QueuePrintPreview();
        if ( ToolPaneSelected( "find" ) )
        {
            QueueFind( true );
        }
        return;

        bool IsCurrent() => change.Version == session.ChangeVersion && change.Dirty == session.Dirty;
    }

    private string? FileCommandUnavailable( string id ) => FileCommandRules.Unavailable( id, _fileWrites.Active, Session, _analysis.Validation );

    private ImmutableArray<string> _sessionCommands = [];

    private void RegisterSessionCommands()
    {
        RegisterProjectCommands();
        RegisterDraftActions();
        RegisterWorkspaceActivation();
        RegisterMetadataCommands();
        _commandRouter.Register( "accessibility-audit", AuditAccessibilityAsync, RevisionUnavailable );
    }

    private void UpdateFileCommands()
    {
        if ( ToolDock is not null )
        {
            foreach ( var id in ToolDock.PaneIds )
            {
                if ( ToolDock.FloatingWindow( id ) is { } window )
                {
                    window.IsEnabled = !FileWriteInProgress && !_inputGate.IsLocked;
                }
            }
        }

        Views.UpdateHeaders( Session, PdfFocused );
        UpdateDocumentTabStates();
        UpdateZoomStatus();
        UpdateHistoryCommands();
        UpdateCommandAvailability( _styleManagementCommands );
        UpdateContentCommands();
        UpdateCommandAvailability( _sessionCommands );
        UpdateReportCommand();
        var saveFailure = _fileWrites.FailureFor( FileWrite.Project );
        var dirty = Session.Dirty || Session.HasDrafts;
        var compatibilityCopy = Session.Project.RequiresCompatibilityCopy;
        SaveLabel.Text = _fileWrites.Active == FileWrite.Project ? UiText.Saving : saveFailure is not null ? UiText.SaveFailed
            : dirty ? UiText.Unsaved : compatibilityCopy && _liveProjectPath is null ? UiText.CompatibilityCopy : UiText.Saved;
        SaveLabel.Classes.Set( StudioClasses.FileError, saveFailure is not null );
        if ( saveFailure is not null )
        {
            Announcer.Announce( AnnouncementTopic.Save, UiText.SaveFailed );
        }

        var changes = Session.CaptureChanges();
        var saveHelp = saveFailure ?? ( compatibilityCopy ? string.Join( " ", Session.Project.LoadWarnings )
            : changes.Drafts.Length > 0 ? UiText.Format( UiText.ProjectHasPendingDraftsHelp, changes.Drafts.Length, changes.InvalidDrafts )
            : dirty ? UiText.ProjectUnsavedHelp : UiText.ProjectSavedHelp );
        ToolTip.SetTip( SaveLabel, saveHelp );
        AutomationProperties.SetHelpText( SaveLabel, saveHelp );
        UpdateWriteButtons( "save", FileWrite.Project,
            UiText.Save, UiText.Saving, UiText.RetryProjectSave,
            compatibilityCopy ? UiText.CompatibilitySaveHelp : UiText.ProjectSaveHelp );
        UpdateWriteButtons( "export", FileWrite.Revision, UiText.ExportEPUB, UiText.ExportingEPUB, UiText.RetryEpubExport, UiText.EpubExportHelp );
    }

    private void UpdateWriteButtons( string id, FileWrite kind, string ready, string writing, string retry, string instructions )
    {
        var reason = FileCommandUnavailable( id );
        var error = _fileWrites.FailureFor( kind );
        var busy = _fileWrites.Active == kind;
        var label = busy ? writing : error is not null ? retry : ready;
        var help = reason ?? ( error is not null ? UiText.Format( UiText.FileWriteRetryHelp, error ) : instructions );
        var name = kind == FileWrite.Project ? UiText.Format( UiText.ProjectSaveCommandName, label ) : label;
        foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
        {
            control.IsEnabled = reason is null;
            control.Classes.Set( StudioClasses.FileError, error is not null && !busy );
            Describe( control, name, help );
            var caption = ( control as Button )?.Content switch
            {
                TextBlock text => text,
                StackPanel row => row.Children.OfType<TextBlock>().LastOrDefault(),
                // A menu row keeps its icon and name beside the shortcut.
                Grid row => row.Children.OfType<StackPanel>().FirstOrDefault()?.Children.OfType<TextBlock>().LastOrDefault(),
                _ => null
            };
            caption?.Text = label;
        }
    }

    private string?[] ProtectedFileInputs() => [
        Session.Project.Before?.SourcePath, Session.Project.After?.SourcePath, _scan.SourcePath,
        _liveProjectPath, Session.Project.CompatibilitySourcePath
    ];

    /// <summary>Returns focus to the editor that was active before the write and performs a close that waited for it.</summary>
    private void ResumeAfterFileWrite()
    {
        if ( !_closed && State is { PdfFocused: false, Editor: EditorView.Code or EditorView.Split, ActivePath: { } path } && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var editor ) )
        {
            editor.TextArea.Focus();
        }

        if ( !_closeAfterWrite || _closed )
            return;
        _closeAfterWrite = false;
        Dispatcher.UIThread.Post( Close );
    }

    internal Task ExportRevisionToAsync( string path )
        => ExportRevisionAsync(
            ( book, protectedPaths ) => EpubExport.ValidateDestination( book, path, protectedPaths ),
            ( book, protectedPaths ) => Storage.WriteRevisionAsync( book, path, protectedPaths ) );

    private async Task ExportRevisionAsync( Action<Book, string?[]> validateDestination, Func<Book, string?[], Task> export, Func<string?>? completion = null )
    {
        if ( FileWriteInProgress )
        {
            throw new BookOperationRefusedException( UiText.WaitForTheCurrentFileWriteBeforeExporting );
        }

        await WriteFileAsync( FileWrite.Revision,
            async () =>
            {
                var book = Session.Project.After ?? throw new BookOperationRefusedException( UiText.OpenARevisionEPUBFirst );
                var protectedPaths = ProtectedFileInputs();
                validateDestination( book, protectedPaths );
                await Session.ApplyDraftsAsync();
                book = Session.Project.After!;
                await RefreshAfterStructureChangeAsync();
                var check = _analysis.Validation;
                if ( check.Failure is not null )
                {
                    throw new BookOperationRefusedException( UiText.Format( UiText.ValidationFailedError, check.Failure ) );
                }

                if ( check.BlocksExport( Session.Project.Profile ) )
                {
                    throw new BookOperationRefusedException( UiText.ExportBlockedResolveValidationErrorsOrExplicitlyChangeThe );
                }

                var version = Session.ChangeVersion;
                await export( book, protectedPaths );
                GlobalStatus.Text = version == Session.ChangeVersion
                    ? completion?.Invoke() ?? UiText.ReviewedEPUBExportedProjectSaveIsSeparate
                    : UiText.ReviewedEPUBSnapshotExportedNewerChangesRemainUnsaved;
            } );
    }

    internal async Task SaveProjectToAsync( string path )
    {
        switch ( _fileWrites.Active )
        {
            case null:
                // No other file write is running, so the save starts now.
                break;
            case FileWrite.Project:
                await ( _fileWrites.Pending ?? Task.CompletedTask );
                return;
            case FileWrite.Revision:
                throw new BookOperationRefusedException( UiText.WaitForTheEPUBExportBeforeSavingAProject );
            case FileWrite.Report:
                throw new BookOperationRefusedException( UiText.WaitForTheReportExportBeforeSavingAProject );
            case FileWrite.ProofingDictionary:
                throw new BookOperationRefusedException( UiText.WaitForTheCurrentFileWriteToFinish );
            case FileWrite.StyleLibrary:
                throw new BookOperationRefusedException( UiText.WaitForTheStyleLibraryExportToFinish );
            default:
                // Every file write kind is listed above.
                throw new UnreachableException();
        }

        Session.Project.ValidateSaveDestination( path );
        CaptureWorkspaceReading();
        var session = Session;
        await WriteFileAsync( FileWrite.Project,
            async () =>
            {
                await session.ApplyDraftsAsync();
                var version = session.ChangeVersion;
                await Storage.SaveProjectAsync( session.Project, path );
                var current = ReferenceEquals( Session, session ) && session.MarkSaved( version );
                if ( ReferenceEquals( Session, session ) )
                {
                    _liveProjectPath = path;
                    _runtime.RecentFiles.Remember( RecentFileKind.Project, path );
                }

                if ( current )
                {
                    await ClearRecoveryAfterSaveAsync();
                }

                if ( _closed )
                    return;
                await RefreshAfterStructureChangeAsync();
                SaveLabel.Text = current ? UiText.Saved : UiText.Unsaved;
                GlobalStatus.Text = current ? UiText.ProjectSaved : UiText.ProjectSnapshotSavedNewerChangesRemainUnsaved;
                Announcer.Announce( AnnouncementTopic.Save, GlobalStatus.Text );
            } );
    }

    private Task WriteFileAsync( FileWrite kind, Func<Task> write ) => _fileWrites.Begin( kind, () => CompleteFileWriteAsync( kind, write ) );

    private async Task CompleteFileWriteAsync( FileWrite kind, Func<Task> write )
    {
        IDisposable? inputs = null;
        try
        {
            CancelSynchronization();
            if ( !PositionStatusTask.IsCompleted )
            {
                DeferPositionStatus();
            }

            inputs = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
            await write();
        }
        catch ( OperationCanceledException )
        {
            throw;
        }
        catch ( Exception error ) when ( kind != FileWrite.Project || !_closed )
        {
            _fileWrites.RecordFailure( kind, error.Message );
            if ( kind == FileWrite.Project )
            {
                await RefreshAfterStructureChangeAsync();
            }
            var message = kind switch
            {
                FileWrite.Project => UiText.ProjectSaveFailedMessage,
                FileWrite.Revision => UiText.EPUBExportFailedMessage,
                FileWrite.StyleLibrary => UiText.StyleLibraryExportFailedMessage,
                FileWrite.ProofingDictionary => UiText.ProofingDictionaryExportFailed,
                _ => UiText.ReportExportFailedMessage
            };
            ShowOperationFailure( error, kind == FileWrite.Project ? UiText.Save : UiText.ExportEPUB, message );
            throw;
        }
        finally
        {
            using ( inputs )
            {
                _fileWrites.End();
            }

            if ( inputs is not null )
            {
                ResumeAfterFileWrite();
            }

            ResumePositionStatus();
        }
    }

    internal Task LoadProjectLiveAsync( string path, bool confirmReplacement = false )
        => ReplaceInputAsync( request => LoadProjectAsync( path, confirmReplacement, request ) );

    /// <summary>Opens a project, or a recovery version as unsaved work, and reports whether it became the current workspace.</summary>
    private async Task<bool> LoadProjectAsync( string path, bool confirmReplacement, LatestOperation.Ticket request, RecoveryRestore? recovery = null )
    {
        if ( FileWriteInProgress )
        {
            throw new BookOperationRefusedException( UiText.WaitForTheFileWriteBeforeOpeningAnotherProject );
        }

        var currentSession = Session;
        var ( project, pdf ) = await _files.ReadProjectAsync( path, request.Token );
        if ( !request.IsCurrent || !ReplacementSessionCurrent( currentSession ) )
            return false;
        if ( confirmReplacement && !await ConfirmLiveReplacementAsync() || !request.IsCurrent || !ReplacementSessionCurrent( currentSession ) )
            return false;

        await PresentWorkspaceAsync( () => AdoptProject( project, path ),
            () => ShowProjectAsync( project, pdf ),
            () =>
            {
                if ( recovery is null )
                {
                    Session.MarkSaved();
                }
                else
                {
                    RestoreRecoveredDrafts( recovery );
                }

                UpdateFileCommands();
                if ( project.LoadWarnings.Count > 0 )
                {
                    GlobalStatus.Text = string.Join( " ", project.LoadWarnings );
                }
            } );
        if ( recovery is null )
        {
            _runtime.RecentFiles.Remember( RecentFileKind.Project, path );
        }
        return true;
    }

    /// <summary>
    /// Retires the current views, makes another workspace current and shows it with its saved mode, docking, ribbon, PDF focus,
    /// tool layout and reading positions. Opening a project and handing a workspace to a window in another interface language
    /// share it; <paramref name="finish"/> runs while the restored tool layout is still being applied.
    /// </summary>
    private async Task PresentWorkspaceAsync( Action adopt, Func<Task> show, Action finish )
    {
        // The inputs open before the focus moves into the restored workspace; the finally block covers a failure before that.
        var inputs = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
        try
        {
            RetireLiveWorkspace();
            using ( _restoringToolLayout.Enter() )
            {
                adopt();
                var savedTools = State.ToolLayout;
                var savedDocking = State.Docking;
                var ribbon = State.RibbonTab;
                var collapsed = State.RibbonCollapsed;
                var pdfFocus = State.PdfFocused;
                var follow = State.FollowPdf;
                State.FollowPdf = false;
                SetWorkMode( State.Mode );
                RestoreToolDockState( savedDocking );
                await show();
                State.FollowPdf = follow;
                UpdateLivePdfControls();
                State.PdfFocused = pdfFocus;
                if ( pdfFocus )
                {
                    ActivatePdfSource();
                }

                SelectRibbonTab( ribbon );
                SetRibbonCollapsed( collapsed );
                ApplyToolLayout( savedTools );
                ToolDock?.RestoreProjectSelections( savedDocking );
                RestoreDockReading();
                inputs.Dispose();
                if ( !pdfFocus )
                {
                    FocusActiveCode();
                }

                finish();
            }
        }
        finally
        {
            inputs.Dispose();
        }
    }

    /// <summary>Discards the views, reveal reads, PDF data and style selection of the workspace being replaced.</summary>
    private void RetireLiveWorkspace()
    {
        CleanupLiveViews();
        _bookRevealReads.Clear();
        ClearLivePdfData();
        StyleSelection = null;
        _scan.SourcePath = null;
    }

    /// <summary>Makes the opened project's workspace and a new session current; a compatibility copy keeps no save path.</summary>
    private void AdoptProject( ReviewProject project, string? path )
    {
        State = project.Workspace;
        Session = new EditingSession( project );
        _liveProjectPath = project.RequiresCompatibilityCopy ? null : path;
        ObserveFileSession();
        _liveChange = null;
    }

    /// <summary>Shows the project with its prepared scan, keeping the saved PDF mapping, or refreshes it without a scan.</summary>
    private Task ShowProjectAsync( ReviewProject project, PdfSourceInfo? pdf ) => pdf is null
        ? RefreshAfterStructureChangeAsync()
        : LoadLivePdfContentAsync( project.PdfContent, project.PdfName ?? "source.pdf", preserveMapping: true, markDirty: false, prepared: pdf );

    private void FocusActiveCode()
    {
        if ( State.ActivePath is not { } active || !Views[ State.ActiveSide ].Editors.TryGetValue( active, out var editor ) )
            return;
        Activate();
        editor.TextArea.Focus();
    }

    private bool ReplacementSessionCurrent( EditingSession session )
    {
        if ( !_closed && !FileWriteInProgress && ReferenceEquals( session, Session ) )
            return true;
        GlobalStatus.Text = UiText.InputOpeningCanceledBecauseTheCurrentSessionChangedOr;
        return false;
    }

    internal Task OpenBookFromPathAsync( BookSide side, string path )
        => ReplaceInputAsync( request => OpenBookAsync( side, token => WorkspaceFiles.ReadBookAsync( path, token ), path, request ) );

    private async Task OpenBookAsync( BookSide side, Func<CancellationToken, Task<Book>> read, string? path, LatestOperation.Ticket request )
    {
        if ( FileWriteInProgress )
            return;
        var session = Session;
        var candidate = await read( request.Token );
        if ( !request.IsCurrent )
            return;
        if ( side == BookSide.Revision && !candidate.IsEpub )
        {
            throw new InvalidDataException( UiText.TheRevisionMustBeAnEPUBTheCurrentSession );
        }

        if ( !ReplacementSessionCurrent( session ) )
            return;
        if ( !session.CanAttachWithoutReplacement( side ) && !await ConfirmLiveReplacementAsync() )
            return;
        if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) )
            return;
        await LoadBookAsync( side, candidate );
        if ( path is not null )
        {
            _runtime.RecentFiles.Remember( side == BookSide.Revision ? RecentFileKind.Revision : RecentFileKind.Original, path );
        }
    }

    internal Task OpenPdfFromPathAsync( string path )
        => ReplaceInputAsync( request => OpenPdfAsync( token => _files.ReadPdfAsync( path, token ), Path.GetFileName( path ), path, request ) );

    private async Task OpenPdfAsync( Func<CancellationToken, Task<( ImmutableArray<byte> Content, PdfSourceInfo Pdf )>> read, string name, string? path,
        LatestOperation.Ticket request )
    {
        if ( FileWriteInProgress )
            return;
        var session = Session;
        var ( bytes, prepared ) = await read( request.Token );
        if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) )
            return;
        if ( !session.Project.PdfContent.IsDefault && ( session.Dirty || session.HasDrafts ) )
        {
            var version = session.ChangeVersion;
            var choice = await Choices.ReplacePdfAsync( this );
            if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
            {
                GlobalStatus.Text = UiText.ProjectChangedWhileConfirmingPDFReplacementOpenAgain;
                return;
            }
            if ( choice == ConfirmationChoice.Save )
            {
                await SaveLiveAsync();
                if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) || session.Dirty || session.HasDrafts )
                    return;
            }
            else if ( choice != ConfirmationChoice.Replace )
                return;
        }
        if ( request.IsCurrent && ReplacementSessionCurrent( session ) )
        {
            await LoadLivePdfContentAsync( bytes, name, sourcePath: path, prepared: prepared );
            if ( path is not null )
            {
                _runtime.RecentFiles.Remember( RecentFileKind.Pdf, path );
            }
        }
    }

    private readonly SuppressionScope _openingFileBlock = new();

    internal Task FileBlockNavigationTask { get; private set; } = Task.CompletedTask;

    private string? BlockingFileIssue() => FileCommandRules.BlockingIssue( _fileWrites.Active, Session, _analysis.Validation );

    private Task ShowFileBlockAsync( string reason ) => FileBlockNavigationTask = ShowFileBlockCoreAsync( reason );

    private async Task ShowFileBlockCoreAsync( string reason )
    {
        GlobalStatus.Text = reason;
        if ( _openingFileBlock.Suppressed || CommandExecuting && _commandRouter.CurrentId != "show-blocking-error" || _closed || FileWriteInProgress )
            return;
        var opening = _openingFileBlock.Enter();
        var session = Session;
        try
        {
            var invalid = Session.Buffers.FirstOrDefault( buffer => buffer is { Modified: true, Diagnostic: not null } );
            await FocusToolAsync( WorkspaceDockingState.ValidationPane );
            if ( invalid?.Diagnostic is { } diagnostic )
            {
                var source = invalid.Draft;
                DiagnosticNavigationTask = NavigateSourceDiagnosticAsync( new( invalid, source, diagnostic, true ) );
                await DiagnosticNavigationTask;
                if ( ReferenceEquals( session, Session ) && invalid.Draft == source && invalid.Diagnostic == diagnostic )
                {
                    GlobalStatus.Text = UiText.Format( UiText.NoFilesWereWrittenAllDraftsRemainPending, reason, GlobalStatus.Text );
                }
                else
                {
                    GlobalStatus.Text = UiText.TheDraftChangedWhileOpeningItsErrorRetrySave;
                }
            }
            else if ( _analysis.Validation.FirstError is { } problem )
            {
                _problems.SelectError( problem );
                if ( problem.Source is not null )
                {
                    ProblemNavigationTask = NavigateProblemAsync( problem );
                    await ProblemNavigationTask;
                    GlobalStatus.Text = UiText.Format( UiText.NoFilesWereWritten, reason, GlobalStatus.Text );
                }
                else
                {
                    GlobalStatus.Text = UiText.Format( UiText.ReviewTheSelectedBookWideValidationProblemNoFiles, reason );
                }
            }
            else
            {
                GlobalStatus.Text = reason;
            }
        }
        catch ( Exception ex )
        {
            ShowOperationFailure( ex, UiText.Validation, UiText.CouldNotOpenValidationProblemMessage );
        }
        finally
        {
            opening.Dispose();
        }
    }

    private string? ReportUnavailable() => FileCommandRules.ReportUnavailable( _fileWrites.Active, _analysis.Validation );

    internal ValidationReportDocument CreateValidationReport()
    {
        if ( _analysis.Validation.Report is null )
        {
            throw new BookOperationRefusedException( UiText.NoValidationSnapshotIsAvailableRunValidationFirst );
        }

        var version = typeof( App ).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? typeof( App ).Assembly.GetName().Version?.ToString() ?? "unknown";
        var state = _analysis.StateFor( Session );
        return _analysis.Validation.Report.Export( version, Session.ChangeVersion, state.ContentChanged, state.ProfileChanged, Session.Buffers );
    }

    private async Task ExportValidationReportAsync( string id )
    {
        if ( Refused( ReportUnavailable() ) )
            return;
        var session = Session;
        var ( original, revision ) = ( session.Project.Before, session.Project.After );
        var report = _analysis.Validation.Report;
        var extension = id switch
        {
            "report-html" => ValidationReportExport.HtmlExtension,
            "report-text" => ValidationReportExport.TextExtension,
            _ => ValidationReportExport.FileExtension
        };
        var path = await SaveLivePathAsync( FilePatterns.ReportFileName( extension ), FilePatterns.Report( extension ) );
        if ( path is null || _closed )
            return;
        if ( !ReferenceEquals( session, Session ) || !ReferenceEquals( original, session.Project.Before ) ||
             !ReferenceEquals( revision, session.Project.After ) || !ReferenceEquals( report, _analysis.Validation.Report ) )
        {
            GlobalStatus.Text = UiText.ValidationReportSourceChanged;
            return;
        }
        await ExportValidationReportToAsync( path );
    }

    internal async Task ExportValidationReportToAsync( string path )
    {
        if ( ReportUnavailable() is { } reason )
        {
            throw new BookOperationRefusedException( reason );
        }

        var report = CreateValidationReport();
        var inputs = ProtectedFileInputs();
        ValidationReportExport.ValidateDestination( path, inputs );
        await WriteFileAsync( FileWrite.Report,
            async () =>
            {
                await Storage.WriteReportAsync( report, path, inputs );
                GlobalStatus.Text = Path.GetExtension( path ).ToLowerInvariant() switch
                {
                    ValidationReportExport.HtmlExtension => UiText.ValidationHtmlReportExported,
                    ValidationReportExport.TextExtension => UiText.ValidationTextReportExported,
                    _ => UiText.Format( UiText.ValidationJSONReportExportedCapturedProjectVersion, report.Scope, report.CapturedProjectVersion,
                        report.AtExport.HasUnvalidatedDrafts ? UiText.ReportExcludedDraftsSuffix : "",
                        report.AtExport.CommittedResultsStale ? UiText.ReportStaleResultsSuffix : "" )
                };
            } );
    }

    private void UpdateReportCommand()
    {
        var reason = ReportUnavailable();
        var failure = _fileWrites.FailureFor( FileWrite.Report );
        var help = reason ?? ( failure is null ? UiText.ReportExportHelp : UiText.Format( UiText.ReportExportRetryHelp, failure ) );
        foreach ( var ( id, title ) in new[]
        {
            ( "report", UiText.ExportValidationJSONReport ), ( "report-html", UiText.ExportValidationHtmlReport ), ( "report-text", UiText.ExportValidationTextReport )
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = reason is null;
                control.Classes.Set( StudioClasses.FileError, failure is not null );
                Describe( control, title, help );
            }
        }
    }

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
        var title = side == BookSide.Revision ? UiText.OpenEpub : UiText.OpenOriginalBook;
        var patterns = side == BookSide.Original ? FilePatterns.OriginalBook : [ FilePatterns.Epub ];
        return OperatingSystem.IsBrowser()
            ? OpenBrowserBookAsync( side, title, patterns )
            : PickAndOpenAsync( title, patterns, path => OpenBookFromPathAsync( side, path ) );
    }

    private void RegisterFileCommands()
    {
        _commandRouter.Register( "show-blocking-error",
            async () =>
        {
            if ( BlockingFileIssue() is { } block )
            {
                await ShowFileBlockAsync( block );
            }
            else
            {
                GlobalStatus.Text = UiText.NoBlockingSourceOrValidationErrorIsAvailable;
            }
        },
            () => BlockingFileIssue() is null ? UiText.NoBlockingSourceOrValidationErrorIsAvailable : null );
        _commandRouter.Register( [ "remove-original-source", "remove-revision-source" ],
            id => RemoveBookAsync( RemovedSide( id ) ), id => BookRemovalUnavailable( RemovedSide( id ) ) );
        _commandRouter.Register( [ "open-original", "open-revision" ],
            id => ChooseBookSourceAsync( id == "open-original" ? BookSide.Original : BookSide.Revision ) );
        _commandRouter.Register( "open-pdf", () => OperatingSystem.IsBrowser()
            ? OpenBrowserPdfAsync()
            : PickAndOpenAsync( UiText.OriginalPDF, [ FilePatterns.Pdf ], OpenPdfFromPathAsync ) );
        _commandRouter.Register( "save", SaveLiveAsync, () => FileCommandUnavailable( "save" ) );
        _commandRouter.Register( "export", ExportLiveAsync, () => FileCommandUnavailable( "export" ) );
        _commandRouter.Register( PublicationReadinessCommand, ShowPublicationReadinessAsync );
        _commandRouter.Register( "open-project", () => PickAndOpenAsync( UiText.OpenProject, [ FilePatterns.Project ],
            path => LoadProjectLiveAsync( path, confirmReplacement: true ) ) );
        _commandRouter.Register( [ "report", "report-html", "report-text" ], ExportValidationReportAsync, _ => ReportUnavailable() );
    }

    private string? BookRemovalUnavailable( BookSide side ) => Session.BookFor( side ) is null ? UiText.NoBookSelected
        : FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish
        : side == BookSide.Original && Session.Buffers.Any( buffer => buffer.Side == side && buffer.Modified ) ? UiText.ApplyOrDiscardTheBookDraftsBeforeRemovingIt : null;

    private static BookSide RemovedSide( string id ) => id == "remove-original-source" ? BookSide.Original : BookSide.Revision;
}
