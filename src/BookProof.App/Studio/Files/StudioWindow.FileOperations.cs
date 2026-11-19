using System.Reflection;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _inputReplacement = new();

    private Task ReplaceInputAsync( Func<LatestOperation.Ticket, Task> replace )
        => _closed ? Task.CompletedTask : _inputReplacement.RunAsync( replace );

    private EditingSession? _observedSession;
    private readonly InputGate _inputGate = new();

    private enum FileWrite
    {
        Project, Revision, Report
    }

    private readonly Dictionary<FileWrite, string> _writeFailures = [];
    private FileWrite? _activeWrite;
    private Task? _pendingWrite;
    private bool _closed, _closeAfterWrite;

    private bool FileWriteInProgress => _activeWrite is not null;

    internal Func<Book, string, IEnumerable<string?>, Task>? RevisionExportOverride;

    private void ObserveFileSession()
    {
        if ( _observedSession is not null )
        {
            _observedSession.Changed -= OnFileSessionChanged;
        }

        _observedSession = Session;
        Session.Changed += OnFileSessionChanged;
        _writeFailures.Clear();
        _analysis.Clear();
        CancelSourceNavigation();
        CancelFind();
        _findContext = null;
        _search.Current = null;
        DisposeSynchronization();
        _findPanel.ShowResults( [], UiText.SelectASearchTargetAndEnterText );
        FindTask = Task.CompletedTask;
    }

    private void OnFileSessionChanged( object? sender, EventArgs args )
    {
        if ( _closed )
            return;
        void Update()
        {
            CancelSynchronization();
            UpdateSelectedChangeDetails();
            UpdateComparisonFreshness();
            UpdateValidationStatus();
            UpdateFileCommands();
            QueuePositionStatus();
            if ( ToolPaneSelected( "find" ) )
            {
                QueueFind( true );
            }
        }
        if ( Avalonia.Threading.Dispatcher.UIThread.CheckAccess() )
        {
            Update();
        }
        else
        {
            Avalonia.Threading.Dispatcher.UIThread.Post( () =>
            {
                if ( !_closed )
                {
                    Update();
                }
            } );
        }
    }

    private string? FileCommandUnavailable( string id )
    {
        var writing = _activeWrite switch
        {
            FileWrite.Project => UiText.WaitForTheProjectSaveToFinish,
            FileWrite.Revision => UiText.WaitForTheEPUBExportToFinish,
            FileWrite.Report => UiText.WaitForTheReportExportToFinish,
            _ => null
        };
        if ( writing is not null )
            return writing;
        if ( id == "export" && Session.Project.After is not { IsEpub: true } )
            return UiText.OpenARevisionEPUBFirst;
        if ( id == "save" && Session.Project.Before is null && Session.Project.After is null && Session.Project.PdfContent.IsDefault )
            return UiText.OpenABookOrSourcePDFBeforeSavingA;
        if ( Session.Buffers.FirstOrDefault( b => b.Modified && b.Error is not null ) is { } invalid )
            return UiText.Format( UiText.FixOrDiscardTheInvalidDraftInBefore, invalid.Path, id == "save" ? UiText.BeforeSavingFragment : UiText.BeforeExportingFragment );
        if ( id == "export" && !Session.HasDrafts && _analysis.Validation.Failure is not null )
            return UiText.Format( UiText.ValidationExportRetryRequired, _analysis.Validation.Failure );
        if ( id == "export" && !Session.HasDrafts && _analysis.Validation.BlocksExport( Session.Project.Profile ) )
            return UiText.ValidationExportBlocked;
        return null;
    }

    private void UpdateFileCommands()
    {
        if ( Mockup || Session is null )
            return;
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

        Views.UpdateHeaders( Session, _pdfFocused );
        UpdateDocumentTabStates();
        UpdateZoomStatus();
        UpdateHistoryCommands();
        UpdateReportCommand();
        var saveFailure = _writeFailures.GetValueOrDefault( FileWrite.Project );
        var dirty = Session.Dirty || Session.HasDrafts;
        var compatibilityCopy = Session.Project.RequiresCompatibilityCopy;
        SaveLabel.Text = _activeWrite == FileWrite.Project ? UiText.Saving : saveFailure is not null ? UiText.SaveFailed
            : dirty ? UiText.Unsaved : compatibilityCopy && _liveProjectPath is null ? UiText.CompatibilityCopy : UiText.Saved;
        SaveLabel.Classes.Set( "studio-file-error", saveFailure is not null );
        ToolTip.SetTip( SaveLabel, saveFailure ?? ( compatibilityCopy ? string.Join( " ", Session.Project.LoadWarnings )
            : dirty ? UiText.ProjectUnsavedHelp : UiText.ProjectSavedHelp ) );
        UpdateWriteButtons( "save", FileWrite.Project,
            UiText.Save, UiText.Saving, UiText.RetryProjectSave,
            compatibilityCopy ? UiText.CompatibilitySaveHelp : UiText.ProjectSaveHelp );
        UpdateWriteButtons( "export", FileWrite.Revision, UiText.ExportEPUB, UiText.ExportingEPUB, UiText.RetryEpubExport, UiText.EpubExportHelp );
    }

    private void UpdateWriteButtons( string id, FileWrite kind, string ready, string writing, string retry, string instructions )
    {
        var reason = FileCommandUnavailable( id );
        var error = _writeFailures.GetValueOrDefault( kind );
        var busy = _activeWrite == kind;
        var label = busy ? writing : error is not null ? retry : ready;
        var help = reason ?? ( error is not null ? UiText.Format( UiText.FileWriteRetryHelp, error ) : instructions );
        var name = kind == FileWrite.Project ? UiText.Format( UiText.ProjectSaveCommandName, label ) : label;
        foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
        {
            control.IsEnabled = reason is null;
            control.Classes.Set( "studio-file-error", error is not null && !busy );
            Describe( control, name, help );
            var caption = ( control as Button )?.Content switch
            {
                TextBlock text => text,
                StackPanel row => row.Children.OfType<TextBlock>().LastOrDefault(),
                _ => null
            };
            if ( caption is not null )
            {
                caption.Text = label;
            }
        }
    }

    private string?[] ProtectedFileInputs() => [
        Session.Project.Before?.SourcePath, Session.Project.After?.SourcePath, _livePdfSourcePath,
        _liveProjectPath, Session.Project.CompatibilitySourcePath
    ];

    private void RestoreFileInputs( IDisposable inputs )
    {
        inputs.Dispose();
        if ( !_closed && !State.PdfFocused && ( State.Editor is EditorView.Code or EditorView.Split ) && State.ActivePath is { } path && Views[ State.ActiveSide ].Editors.TryGetValue( path, out var editor ) )
        {
            editor.TextArea.Focus();
        }

        if ( _closeAfterWrite && !_closed )
        {
            _closeAfterWrite = false;
            Avalonia.Threading.Dispatcher.UIThread.Post( Close );
        }
    }

    internal async Task ExportRevisionToAsync( string path )
    {
        if ( FileWriteInProgress )
        {
            throw new InvalidOperationException( UiText.WaitForTheCurrentFileWriteBeforeExporting );
        }

        await WriteFileAsync( FileWrite.Revision,
            async () =>
        {
            var book = Session.Project.After ?? throw new InvalidOperationException( UiText.OpenARevisionEPUBFirst );
            var protectedPaths = ProtectedFileInputs();
            EpubExport.ValidateDestination( book, path, protectedPaths );
            await Session.ApplyDraftsAsync();
            book = Session.Project.After!;
            await RefreshLiveAsync();
            var check = _analysis.Validation;
            if ( check.Failure is not null )
            {
                throw new InvalidOperationException( UiText.Format( UiText.ValidationFailedError, check.Failure ) );
            }

            if ( check.BlocksExport( Session.Project.Profile ) )
            {
                throw new InvalidOperationException( UiText.ExportBlockedResolveValidationErrorsOrExplicitlyChangeThe );
            }

            var version = Session.ChangeVersion;
            await ( RevisionExportOverride?.Invoke( book, path, protectedPaths ) ?? EpubExport.WriteCopyAsync( book, path, protectedPaths ) );
            GlobalStatus.Text = version == Session.ChangeVersion ? UiText.ReviewedEPUBExportedProjectSaveIsSeparate : UiText.ReviewedEPUBSnapshotExportedNewerChangesRemainUnsaved;
        } );
    }

    internal Func<ReviewProject, string, Task>? ProjectSaveOverride;

    internal async Task SaveProjectToAsync( string path )
    {
        switch ( _activeWrite )
        {
            case FileWrite.Project:
                await ( _pendingWrite ?? Task.CompletedTask );
                return;
            case FileWrite.Revision:
                throw new InvalidOperationException( UiText.WaitForTheEPUBExportBeforeSavingAProject );
            case FileWrite.Report:
                throw new InvalidOperationException( UiText.WaitForTheReportExportBeforeSavingAProject );
        }

        Session.Project.ValidateSaveDestination( path );
        CaptureWorkspaceReading();
        var session = Session;
        await WriteFileAsync( FileWrite.Project,
            async () =>
        {
            await session.ApplyDraftsAsync();
            var version = session.ChangeVersion;
            await ( ProjectSaveOverride?.Invoke( session.Project, path ) ?? session.Project.SaveAsync( path ) );
            var current = ReferenceEquals( Session, session ) && session.MarkSaved( version );
            if ( ReferenceEquals( Session, session ) )
            {
                _liveProjectPath = path;
            }

            if ( _closed )
                return;
            await RefreshLiveAsync();
            SaveLabel.Text = current ? UiText.Saved : UiText.Unsaved;
            GlobalStatus.Text = current ? UiText.ProjectSaved : UiText.ProjectSnapshotSavedNewerChangesRemainUnsaved;
        } );
    }

    private Task WriteFileAsync( FileWrite kind, Func<Task> write )
    {
        var started = new TaskCompletionSource<Task>( TaskCreationOptions.RunContinuationsAsynchronously );
        var completion = _pendingWrite = started.Task.Unwrap();
        _activeWrite = kind;
        _writeFailures.Remove( kind );
        started.SetResult( CompleteFileWriteAsync( kind, write ) );
        return completion;
    }

    private async Task CompleteFileWriteAsync( FileWrite kind, Func<Task> write )
    {
        IDisposable? inputs = null;
        try
        {
            CancelSynchronization();
            inputs = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
            await write();
        }
        catch ( Exception error ) when ( kind != FileWrite.Project || !_closed )
        {
            _writeFailures[ kind ] = error.Message;
            if ( kind == FileWrite.Project )
            {
                await RefreshLiveAsync();
            }
            var message = kind switch
            {
                FileWrite.Project => UiText.ProjectSaveFailedMessage,
                FileWrite.Revision => UiText.EPUBExportFailedMessage,
                _ => UiText.ReportExportFailedMessage
            };
            GlobalStatus.Text = UiText.Format( message, error.Message );
            throw;
        }
        finally
        {
            _activeWrite = null;
            _pendingWrite = null;
            if ( inputs is not null )
            {
                RestoreFileInputs( inputs );
            }
        }
    }

    internal Task LoadProjectLiveAsync( string path, bool confirmReplacement = false )
        => ReplaceInputAsync( request => LoadProjectAsync( path, confirmReplacement, request ) );

    private async Task LoadProjectAsync( string path, bool confirmReplacement, LatestOperation.Ticket request )
    {
        if ( FileWriteInProgress )
        {
            throw new InvalidOperationException( UiText.WaitForTheFileWriteBeforeOpeningAnotherProject );
        }

        var currentSession = Session;
        var ( project, pdf ) = await _files.ReadProjectAsync( path, request.Token );
        if ( !request.IsCurrent || !ReplacementSessionCurrent( currentSession ) )
            return;
        if ( confirmReplacement && !await ConfirmLiveReplacementAsync() || !request.IsCurrent || !ReplacementSessionCurrent( currentSession ) )
            return;

        using var inputs = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
        CleanupLiveViews();
        _bookRevealReads.Clear();
        ClearLivePdfData();
        StyleSelection = null;
        _livePdfSourcePath = null;
        var savedTools = project.Workspace.ToolLayout;
        var savedDocking = project.Workspace.Docking;
        _restoringToolLayout = true;
        try
        {
            State = project.Workspace;
            Session = new EditingSession( project );
            _liveProjectPath = project.RequiresCompatibilityCopy ? null : path;
            ObserveFileSession();
            _liveChange = null;
            var ribbon = State.RibbonTab;
            var collapsed = State.RibbonCollapsed;
            var pdfFocus = State.PdfFocused;
            var follow = State.FollowPdf;
            State.FollowPdf = false;
            SetWorkMode( State.Mode );
            RestoreToolDockState( savedDocking );
            if ( pdf is not null )
            {
                await LoadLivePdfContentAsync( project.PdfContent, project.PdfName ?? "source.pdf", preserveMapping: true, markDirty: false, prepared: pdf );
            }
            else
            {
                await RefreshLiveAsync();
            }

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
            if ( !pdfFocus && State.ActivePath is { } active && Views[ State.ActiveSide ].Editors.TryGetValue( active, out var editor ) )
            {
                Activate();
                editor.TextArea.Focus();
            }
            Session.MarkSaved();
            UpdateFileCommands();
            if ( project.LoadWarnings.Count > 0 )
            {
                GlobalStatus.Text = string.Join( " ", project.LoadWarnings );
            }
        }
        finally
        {
            _restoringToolLayout = false;
        }
    }

    internal Func<string, string[], Task<string?>>? OpenPathOverride;
    internal Func<string, string, Task<string?>>? SavePathOverride;
    internal Func<Task<ConfirmationChoice>>? PdfReplacementChoiceOverride;

    private bool ReplacementSessionCurrent( EditingSession session )
    {
        if ( !_closed && !FileWriteInProgress && ReferenceEquals( session, Session ) )
            return true;
        GlobalStatus.Text = UiText.InputOpeningCanceledBecauseTheCurrentSessionChangedOr;
        return false;
    }

    internal Task OpenBookFromPathAsync( BookSide side, string path )
        => ReplaceInputAsync( request => OpenBookAsync( side, path, request ) );

    private async Task OpenBookAsync( BookSide side, string path, LatestOperation.Ticket request )
    {
        if ( FileWriteInProgress )
            return;
        var session = Session;
        var candidate = await _files.ReadBookAsync( path, request.Token );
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
    }

    internal Task OpenPdfFromPathAsync( string path )
        => ReplaceInputAsync( request => OpenPdfAsync( path, request ) );

    private async Task OpenPdfAsync( string path, LatestOperation.Ticket request )
    {
        if ( FileWriteInProgress )
            return;
        var session = Session;
        var ( bytes, prepared ) = await _files.ReadPdfAsync( path, request.Token );
        if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) )
            return;
        if ( !session.Project.PdfContent.IsDefault && ( session.Dirty || session.HasDrafts ) )
        {
            var version = session.ChangeVersion;
            var choice = PdfReplacementChoiceOverride is not null ? await PdfReplacementChoiceOverride() : await ShowPdfReplacementDialogAsync();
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
            await LoadLivePdfContentAsync( bytes, Path.GetFileName( path ), sourcePath: path, prepared: prepared );
        }
    }

    private Task<ConfirmationChoice> ShowPdfReplacementDialogAsync() =>
        new ConfirmationDialog( "StudioReplacePdfDialog", "studio-replace-pdf-dialog", UiText.ReplaceSourcePDF,
            UiText.SaveTheCurrentProjectBeforeReplacingThePDFReplace,
            ( UiText.SaveProject, ConfirmationChoice.Save ), ( UiText.ReplacePdfWithoutSaving, ConfirmationChoice.Replace ) ).ShowDialog<ConfirmationChoice>( this );

    private bool _openingFileBlock;

    internal Task FileBlockNavigationTask { get; private set; } = Task.CompletedTask;

    private string? BlockingFileIssue() => Session.Buffers.Any( buffer => buffer.Modified && buffer.Diagnostic is not null ) ? FileCommandUnavailable( "save" ) :
        Session.Project.After is not null && !Session.HasDrafts && _analysis.Validation.BlocksExport( Session.Project.Profile ) ? FileCommandUnavailable( "export" ) : null;

    private Task ShowFileBlockAsync( string reason ) => FileBlockNavigationTask = ShowFileBlockCoreAsync( reason );

    private async Task ShowFileBlockCoreAsync( string reason )
    {
        GlobalStatus.Text = reason;
        if ( _openingFileBlock || _executing && _commandRouter.CurrentId != "show-blocking-error" || _closed || FileWriteInProgress )
            return;
        _openingFileBlock = true;
        var session = Session;
        try
        {
            var invalid = Session.Buffers.FirstOrDefault( buffer => buffer.Modified && buffer.Diagnostic is not null );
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
            GlobalStatus.Text = UiText.Format( UiText.CouldNotOpenTheBlockingError, reason, ex.Message );
        }
        finally
        {
            _openingFileBlock = false;
        }
    }

    internal Func<Task<string?>>? ReportPathOverride;
    internal Func<ValidationReportDocument, string, IEnumerable<string?>, Task>? ReportWriteOverride;

    private string? ReportUnavailable() => FileWriteInProgress ? UiText.WaitForTheCurrentFileWriteToFinish : _analysis.Validation.Report is null ? UiText.OpenARevisionAndRunValidationBeforeExportingIts : null;

    internal ValidationReportDocument CreateValidationReport()
    {
        if ( _analysis.Validation.Report is null )
        {
            throw new InvalidOperationException( UiText.NoValidationSnapshotIsAvailableRunValidationFirst );
        }

        var version = typeof( App ).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? typeof( App ).Assembly.GetName().Version?.ToString() ?? "unknown";
        var state = _analysis.StateFor( Session );
        return _analysis.Validation.Report.Export( version, Session.ChangeVersion, state.ContentChanged, state.ProfileChanged, Session.Buffers );
    }

    private async Task ExportValidationReportAsync()
    {
        if ( ReportUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }
        var path = ReportPathOverride is not null ? await ReportPathOverride() : await SaveLivePathAsync( FilePatterns.ReportFileName, FilePatterns.Report );
        if ( path is not null )
        {
            await ExportValidationReportToAsync( path );
        }
    }

    internal async Task ExportValidationReportToAsync( string path )
    {
        if ( ReportUnavailable() is { } reason )
        {
            throw new InvalidOperationException( reason );
        }

        var report = CreateValidationReport();
        var inputs = ProtectedFileInputs();
        ValidationReportExport.ValidateDestination( path, inputs );
        await WriteFileAsync( FileWrite.Report,
            async () =>
        {
            await ( ReportWriteOverride?.Invoke( report, path, inputs ) ?? ValidationReportExport.WriteAsync( report, path, inputs ) );
            GlobalStatus.Text = UiText.Format( UiText.ValidationJSONReportExportedCapturedProjectVersion, report.Scope, report.CapturedProjectVersion,
                report.AtExport.HasUnvalidatedDrafts ? UiText.ReportExcludedDraftsSuffix : "",
                report.AtExport.CommittedResultsStale ? UiText.ReportStaleResultsSuffix : "" );
        } );
    }

    private void UpdateReportCommand()
    {
        var reason = ReportUnavailable();
        var failure = _writeFailures.GetValueOrDefault( FileWrite.Report );
        var help = reason ?? ( failure is null ? UiText.ReportExportHelp : UiText.Format( UiText.ReportExportRetryHelp, failure ) );
        foreach ( var control in Commands.GetValueOrDefault( "report" ) ?? [] )
        {
            control.IsEnabled = reason is null;
            control.Classes.Set( "studio-file-error", failure is not null );
            Describe( control, UiText.ExportValidationJSONReport, help );
        }
    }

    private async Task PickAndOpenAsync( string title, string[] patterns, Func<string, Task> open )
    {
        if ( await PickLiveAsync( title, patterns ) is { } path )
        {
            await open( path );
        }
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
        _commandRouter.Register( [ "open-original", "open-revision" ],
            id =>
        {
            var side = id == "open-original" ? BookSide.Original : BookSide.Revision;
            var title = side == BookSide.Revision ? UiText.OpenEpub : UiText.OpenOriginalBook;
            return PickAndOpenAsync( title,
                side == BookSide.Original ? FilePatterns.OriginalBook : [ FilePatterns.Epub ],
                path => OpenBookFromPathAsync( side, path ) );
        } );
        _commandRouter.Register( "open-pdf", () => PickAndOpenAsync( UiText.OriginalPDF, [ FilePatterns.Pdf ], OpenPdfFromPathAsync ) );
        _commandRouter.Register( "save", () => SaveLiveAsync(), () => FileCommandUnavailable( "save" ) );
        _commandRouter.Register( "export", () => ExportLiveAsync(), () => FileCommandUnavailable( "export" ) );
        _commandRouter.Register( "open-project", () => PickAndOpenAsync( UiText.OpenProject, [ FilePatterns.Project ],
            path => LoadProjectLiveAsync( path, confirmReplacement: true ) ) );
        _commandRouter.Register( "report", ExportValidationReportAsync, ReportUnavailable );
    }
}
