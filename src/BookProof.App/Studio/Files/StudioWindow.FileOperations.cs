using System.Reflection;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _inputReplacement = new();

    private Task ReplaceInputAsync( Func<LatestOperation.Ticket, Task> replace )
        => _closed ? Task.CompletedTask : _inputReplacement.RunAsync( replace );

    private EditingSession? _observedSession;
    private readonly InputGate _inputGate = new();
    private string? _saveFailure, _exportFailure;
    private bool _exportingRevision;

    private bool FileWriteInProgress => _savingProject || _exportingRevision || _exportingReport;

    internal Func<Book, string, IEnumerable<string?>, Task>? RevisionExportOverride;

    private void ObserveFileSession()
    {
        if ( _observedSession is not null )
        {
            _observedSession.Changed -= OnFileSessionChanged;
        }

        _observedSession = Session;
        Session.Changed += OnFileSessionChanged;
        _saveFailure = _exportFailure = null;
        _analysis.Clear();
        _reportFailure = null;
        CancelSourceNavigation();
        CancelFind();
        _findContext = null;
        _search.Current = null;
        DisposeSynchronization();
        _findPanel.ShowResults( [], "Select a search target and enter text." );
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
        if ( FileWriteInProgress )
            return _savingProject ? UiText.WaitForTheProjectSaveToFinish : _exportingRevision ? UiText.WaitForTheEPUBExportToFinish : UiText.WaitForTheReportExportToFinish;
        if ( id == "export" && Session.Project.After is not { IsEpub: true } )
            return UiText.OpenARevisionEPUBFirst;
        if ( id == "save" && Session.Project.Before is null && Session.Project.After is null && Session.Project.PdfContent.IsDefault )
            return UiText.OpenABookOrSourcePDFBeforeSavingA;
        if ( Session.Buffers.FirstOrDefault( b => b.Modified && b.Error is not null ) is { } invalid )
            return UiText.Format( UiText.FixOrDiscardTheInvalidDraftInBefore, invalid.Path, ( id == "save" ? "saving." : "exporting." ) );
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

        UpdateBookSourceHeaders();
        UpdateDocumentTabStates();
        UpdateZoomStatus();
        UpdateHistoryCommands();
        UpdateReportCommand();
        SaveLabel.Text = _savingProject ? UiText.Saving : _saveFailure is not null ? UiText.SaveFailed : Session.Dirty || Session.HasDrafts ? UiText.Unsaved : Session.Project.RequiresCompatibilityCopy && _liveProjectPath is null ? UiText.CompatibilityCopy : UiText.Saved;
        SaveLabel.Classes.Set( "studio-file-error", _saveFailure is not null );
        ToolTip.SetTip( SaveLabel, _saveFailure ?? ( Session.Project.RequiresCompatibilityCopy ? string.Join( " ", Session.Project.LoadWarnings ) : Session.Dirty || Session.HasDrafts ? "The project has unsaved changes." : "The project has no pending content changes." ) );
        foreach ( var id in new[] { "save", "export" } )
        {
            var reason = FileCommandUnavailable( id );
            var error = id == "save" ? _saveFailure : _exportFailure;
            var busy = id == "save" ? _savingProject : _exportingRevision;
            var label = busy ? ( id == "save" ? "Saving…" : "Exporting…" ) : error is not null ? ( id == "save" ? "Retry save" : "Retry export" ) : ( id == "save" ? "Save" : "Export EPUB" );
            var help = reason ?? ( error is not null ? "Last attempt failed: " + error + " Retry when ready." : id == "save" ? ( Session.Project.RequiresCompatibilityCopy ? "Save a compatibility copy with a different filename. Original project settings are protected from overwrite." : "Save the portable project, applying valid drafts. Export is a separate action." ) : "Apply valid drafts, validate, and export a separate reviewed EPUB copy. This does not save the project." );
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = reason is null;
                control.Classes.Set( "studio-file-error", error is not null && !busy );
                Describe( control, label + ( id == "save" ? " project" : "" ), help );
                if ( control is Button button )
                {
                    if ( button.Content is TextBlock text )
                    {
                        text.Text = label;
                    }
                    else if ( button.Content is StackPanel row && row.Children.OfType<TextBlock>().LastOrDefault() is { } caption )
                    {
                        caption.Text = label;
                    }
                }
            }
        }
    }

    private string?[] ProtectedFileInputs() => [
        Session.Project.Before?.SourcePath, Session.Project.After?.SourcePath, _livePdfSourcePath,
        _liveProjectPath, Session.Project.CompatibilitySourcePath
    ];

    private IDisposable LockFileInputs()
    {
        CancelSynchronization();
        var lease = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
        UpdateFileCommands();
        return lease;
    }

    private void RestoreFileInputs( IDisposable inputs )
    {
        inputs.Dispose();
        UpdateFileCommands();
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

        _exportingRevision = true;
        _exportFailure = null;
        var inputs = LockFileInputs();
        try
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
            if ( RevisionExportOverride is not null )
            {
                await RevisionExportOverride( book, path, protectedPaths );
            }
            else
            {
                await EpubExport.WriteCopyAsync( book, path, protectedPaths );
            }

            GlobalStatus.Text = version == Session.ChangeVersion ? UiText.ReviewedEPUBExportedProjectSaveIsSeparate : UiText.ReviewedEPUBSnapshotExportedNewerChangesRemainUnsaved;
        }
        catch ( Exception ex )
        {
            _exportFailure = ex.Message;
            GlobalStatus.Text = UiText.Format( UiText.EPUBExportFailedMessage, ex.Message );
            throw;
        }
        finally
        {
            _exportingRevision = false;
            RestoreFileInputs( inputs );
        }
    }

    private bool _savingProject, _closed, _closeAfterWrite;
    private Task? _projectSaveTask;
    internal Func<ReviewProject, string, Task>? ProjectSaveOverride;

    internal async Task SaveProjectToAsync( string path )
    {
        if ( _savingProject )
        {
            if ( _projectSaveTask is not null )
            {
                await _projectSaveTask;
            }

            return;
        }
        if ( _exportingRevision )
        {
            throw new InvalidOperationException( UiText.WaitForTheEPUBExportBeforeSavingAProject );
        }

        if ( _exportingReport )
        {
            throw new InvalidOperationException( UiText.WaitForTheReportExportBeforeSavingAProject );
        }

        Session.Project.ValidateSaveDestination( path );
        CaptureWorkspaceReading();
        _savingProject = true;
        _saveFailure = null;
        var session = Session;
        var inputs = LockFileInputs();
        try
        {
            _projectSaveTask = WriteAsync();
            await _projectSaveTask;
        }
        catch ( Exception ex )
        {
            if ( !_closed )
            {
                _saveFailure = ex.Message;
                await RefreshLiveAsync();
                GlobalStatus.Text = UiText.Format( UiText.ProjectSaveFailedMessage, ex.Message );
            }
            throw;
        }
        finally
        {
            _savingProject = false;
            _projectSaveTask = null;
            RestoreFileInputs( inputs );
        }
        async Task WriteAsync()
        {
            await session.ApplyDraftsAsync();
            var version = session.ChangeVersion;
            if ( ProjectSaveOverride is not null )
            {
                await ProjectSaveOverride( session.Project, path );
            }
            else
            {
                await session.Project.SaveAsync( path );
            }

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
            _analysis.Clear();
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

            Ribbon.SelectedIndex = ribbon;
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
    internal Func<Task<string>>? PdfReplacementChoiceOverride;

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

        if ( !ReplacementSessionCurrent( session ) || !await ConfirmLiveReplacementAsync() || !request.IsCurrent || !ReplacementSessionCurrent( session ) )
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
            if ( choice == "save" )
            {
                await SaveLiveAsync();
                if ( !request.IsCurrent || !ReplacementSessionCurrent( session ) || session.Dirty || session.HasDrafts )
                    return;
            }
            else if ( choice != "replace" )
                return;
        }
        if ( request.IsCurrent && ReplacementSessionCurrent( session ) )
        {
            await LoadLivePdfContentAsync( bytes, Path.GetFileName( path ), sourcePath: path, prepared: prepared );
        }
    }

    private Task<string> ShowPdfReplacementDialogAsync()
    {
        var dialog = new Window
        {
            Name = "StudioReplacePdfDialog",
            Classes = { "studio", "studio-replace-pdf-dialog" },
            Title = UiText.ReplaceSourcePDF,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var panel = new StackPanel
        {
            Margin = new Thickness( 20 ),
            Spacing = 16
        };
        panel.Children.Add( new TextBlock
        {
            Text = UiText.SaveTheCurrentProjectBeforeReplacingThePDFReplace,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        } );
        var choices = Row();
        foreach ( var ( label, value ) in new[]
        {
            ( "Save project", "save" ),
            ( "Replace without saving", "replace" ),
            ( "Cancel", "cancel" )
        } )
        {
            var button = new Button
            {
                Content = label
            };
            button.Click += ( _, _ ) => dialog.Close( value );
            choices.Children.Add( button );
        }
        panel.Children.Add( choices );
        dialog.Content = panel;
        return dialog.ShowDialog<string>( this );
    }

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

    private bool _exportingReport;
    private string? _reportFailure;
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
        var path = ReportPathOverride is not null ? await ReportPathOverride() : await SaveLivePathAsync( "BookProof-validation.json", "*.json" );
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
        _exportingReport = true;
        _reportFailure = null;
        var controls = LockFileInputs();
        try
        {
            if ( ReportWriteOverride is not null )
            {
                await ReportWriteOverride( report, path, inputs );
            }
            else
            {
                await ValidationReportExport.WriteAsync( report, path, inputs );
            }

            GlobalStatus.Text = UiText.Format( UiText.ValidationJSONReportExportedCapturedProjectVersion, report.Scope, report.CapturedProjectVersion, ( report.AtExport.HasUnvalidatedDrafts ? " · drafts excluded" : "" ), ( report.AtExport.CommittedResultsStale ? " · stale committed results identified" : "" ) );
        }
        catch ( Exception ex )
        {
            _reportFailure = ex.Message;
            GlobalStatus.Text = UiText.Format( UiText.ReportExportFailedMessage, ex.Message );
            throw;
        }
        finally
        {
            _exportingReport = false;
            RestoreFileInputs( controls );
        }
    }

    private void UpdateReportCommand()
    {
        var reason = ReportUnavailable();
        var help = reason ?? ( _reportFailure is null ? "Export the captured validation snapshot as JSON; scope, version, locations, stale state and excluded drafts are explicit. This does not apply drafts or save the project." : "Report export failed: " + _reportFailure + " Retry when ready." );
        foreach ( var control in Commands.GetValueOrDefault( "report" ) ?? [] )
        {
            control.IsEnabled = reason is null;
            control.Classes.Set( "studio-file-error", _reportFailure is not null );
            Describe( control, UiText.ExportValidationJSONReport, help );
        }
    }

    private void RegisterFileCommands()
    {
        _commandRouter.Register( "show-blocking-error", async () =>
        {
            if ( BlockingFileIssue() is { } block )
            {
                await ShowFileBlockAsync( block );
            }
            else
            {
                GlobalStatus.Text = UiText.NoBlockingSourceOrValidationErrorIsAvailable;
            }
        } );
        _commandRouter.Register( [ "open-original", "open-revision" ],
            async id =>
        {
            var side = id == "open-original" ? BookSide.Original : BookSide.Revision;
            var input = await PickLiveAsync( side + " book", side == BookSide.Original ? [ "*.epub", "*.html", "*.xhtml" ] : [ "*.epub" ] );
            if ( input is not null )
            {
                await OpenBookFromPathAsync( side, input );
            }
        } );
        _commandRouter.Register( "open-pdf", async () =>
        {
            var pdfPath = await PickLiveAsync( "Original PDF", [ "*.pdf" ] );
            if ( pdfPath is null )
                return;
            await OpenPdfFromPathAsync( pdfPath );
        } );
        _commandRouter.Register( "save", () => SaveLiveAsync() );
        _commandRouter.Register( "export", () => ExportLiveAsync() );
        _commandRouter.Register( "open-project", async () =>
        {
            var path = await PickLiveAsync( "Open project", [ "*.bookproof" ] );
            if ( path is null )
                return;
            await LoadProjectLiveAsync( path, confirmReplacement: true );
        } );
        _commandRouter.Register( "report", () => ExportValidationReportAsync() );
    }
}
