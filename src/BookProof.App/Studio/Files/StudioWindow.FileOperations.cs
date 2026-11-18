using System.Reflection;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const long MaximumPdfInputBytes = 768L * 1024 * 1024;

    private static void ValidatePdfSize( long length )
    {
        if ( length > MaximumPdfInputBytes )
        {
            throw new InvalidDataException( $"PDF exceeds the {MaximumPdfInputBytes / 1024 / 1024} MiB limit." );
        }
    }

    private EditingSession? _observedSession;
    private readonly InputGate _inputGate = new();
    private string? _saveFailure, _exportFailure;
    private bool _exportingRevision, _exportValidationBlocked;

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
        _exportValidationBlocked = false;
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
            return _savingProject ? "Wait for the project save to finish." : _exportingRevision ? "Wait for the EPUB export to finish." : "Wait for the report export to finish.";
        if ( id == "export" && Session.Project.After is not { IsEpub: true } )
            return "Open a revision EPUB first.";
        if ( id == "save" && Session.Project.Before is null && Session.Project.After is null && Session.Project.PdfBytes is null )
            return "Open a book or source PDF before saving a project.";
        if ( Session.Buffers.FirstOrDefault( b => b.Modified && b.Error is not null ) is { } invalid )
            return "Fix or discard the invalid draft in " + invalid.Path + " before " + ( id == "save" ? "saving." : "exporting." );
        if ( id == "export" && !Session.HasDrafts && _analysis.Validation.Failure is not null )
            return "Validation failed. Run Validation after correcting the profile/input: " + _analysis.Validation.Failure;
        if ( id == "export" && !Session.HasDrafts && _exportValidationBlocked && Session.Project.Profile.BlockExportOnErrors )
            return "Export blocked by validation errors. Open Validation to review the committed revision.";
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
        SaveLabel.Text = _savingProject ? "Saving…" : _saveFailure is not null ? "Save failed" : Session.Dirty || Session.HasDrafts ? "● Unsaved" : Session.Project.RequiresCompatibilityCopy && _liveProjectPath is null ? "Compatibility copy" : "✓ Saved";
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
            var protectedPaths = new[]
            {
                Session.Project.Before?.SourcePath,
                book.SourcePath,
                _livePdfSourcePath,
                _liveProjectPath,
                Session.Project.CompatibilitySourcePath
            };
            EpubExport.ValidateDestination( book, path, protectedPaths );
            await Session.ApplyDraftsAsync();
            book = Session.Project.After!;
            await RefreshLiveAsync();
            var check = _analysis.Validation;
            if ( check.Failure is not null )
            {
                throw new InvalidOperationException( "Validation failed: " + check.Failure );
            }

            if ( Session.Project.Profile.BlockExportOnErrors && check.Issues.Any( issue => issue.Severity == "Error" ) )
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

            GlobalStatus.Text = version == Session.ChangeVersion ? "Reviewed EPUB exported · project save is separate" : "Reviewed EPUB snapshot exported; newer changes remain unsaved";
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
            SaveLabel.Text = current ? "✓ Saved" : "● Unsaved";
            GlobalStatus.Text = current ? "Project saved" : "Project snapshot saved; newer changes remain unsaved";
        }
    }

    internal async Task LoadProjectLiveAsync( string path, bool confirmReplacement = false )
    {
        if ( FileWriteInProgress )
        {
            throw new InvalidOperationException( UiText.WaitForTheFileWriteBeforeOpeningAnotherProject );
        }

        var currentSession = Session;
        var project = await ReviewProject.LoadAsync( path );
        if ( project.PdfBytes is { } bytes )
        {
            ValidatePdfSize( bytes.LongLength );

            var count = await Task.Run( () => PDFtoImage.Conversion.GetPageCount( new MemoryStream( bytes ) ) );
            if ( count < 1 )
            {
                throw new InvalidDataException( UiText.PDFHasNoReadablePages );
            }
        }
        if ( !ReplacementSessionCurrent( currentSession ) || confirmReplacement && !await ConfirmLiveReplacementAsync() || !ReplacementSessionCurrent( currentSession ) )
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
            if ( project.PdfBytes is not null )
            {
                await LoadLivePdfAsync( project.PdfBytes, project.PdfName ?? "source.pdf", preserveMapping: true, markDirty: false );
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

    internal async Task OpenBookFromPathAsync( BookSide side, string path )
    {
        if ( FileWriteInProgress )
            return;
        var session = Session;
        var candidate = await Task.Run( () => Book.LoadAsync( path ) );
        if ( side == BookSide.Revision && !candidate.IsEpub )
        {
            throw new InvalidDataException( UiText.TheRevisionMustBeAnEPUBTheCurrentSession );
        }

        if ( !ReplacementSessionCurrent( session ) || !await ConfirmLiveReplacementAsync() || !ReplacementSessionCurrent( session ) )
            return;
        await LoadBookAsync( side, candidate );
    }

    private static async Task<( int Count, string Identity )> PreparePdfAsync( byte[] bytes )
    {
        ValidatePdfSize( bytes.LongLength );

        var prepared = await Task.Run( () =>
        {
            using var stream = new MemoryStream( bytes );
            return ( Count: PDFtoImage.Conversion.GetPageCount( stream ), Identity: Convert.ToHexString( System.Security.Cryptography.SHA256.HashData( bytes ) ) );
        } );
        if ( prepared.Count < 1 )
        {
            throw new InvalidDataException( UiText.PDFHasNoReadablePages );
        }

        return prepared;
    }

    internal async Task OpenPdfFromPathAsync( string path )
    {
        if ( FileWriteInProgress )
            return;
        var session = Session;
        ValidatePdfSize( new FileInfo( path ).Length );

        var bytes = await File.ReadAllBytesAsync( path );
        var prepared = await PreparePdfAsync( bytes );
        if ( !ReplacementSessionCurrent( session ) )
            return;
        if ( session.Project.PdfBytes is not null && ( session.Dirty || session.HasDrafts ) )
        {
            var version = session.ChangeVersion;
            var choice = PdfReplacementChoiceOverride is not null ? await PdfReplacementChoiceOverride() : await ShowPdfReplacementDialogAsync();
            if ( !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
            {
                GlobalStatus.Text = UiText.ProjectChangedWhileConfirmingPDFReplacementOpenAgain;
                return;
            }
            if ( choice == "save" )
            {
                await SaveLiveAsync();
                if ( !ReplacementSessionCurrent( session ) || session.Dirty || session.HasDrafts )
                    return;
            }
            else if ( choice != "replace" )
                return;
        }
        if ( ReplacementSessionCurrent( session ) )
        {
            await LoadLivePdfAsync( bytes, Path.GetFileName( path ), sourcePath: path, prepared: prepared );
        }
    }

    private Task<string> ShowPdfReplacementDialogAsync()
    {
        var dialog = new Window
        {
            Name = "StudioReplacePdfDialog",
            Classes = { "studio" },
            Title = UiText.ReplaceSourcePDF,
            Width = 540,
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
        Session.Project.After is not null && !Session.HasDrafts && ( _analysis.Validation.Failure is not null || _exportValidationBlocked && Session.Project.Profile.BlockExportOnErrors ) ? FileCommandUnavailable( "export" ) : null;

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
            await FocusToolAsync( "focus-validation" );
            if ( invalid?.Diagnostic is { } diagnostic )
            {
                var source = invalid.Draft;
                DiagnosticNavigationTask = NavigateSourceDiagnosticAsync( new( invalid, source, diagnostic, true ) );
                await DiagnosticNavigationTask;
                if ( ReferenceEquals( session, Session ) && invalid.Draft == source && invalid.Diagnostic == diagnostic )
                {
                    GlobalStatus.Text = reason + " " + GlobalStatus.Text + ". No files were written; all drafts remain pending.";
                }
                else
                {
                    GlobalStatus.Text = UiText.TheDraftChangedWhileOpeningItsErrorRetrySave;
                }
            }
            else if ( ( _analysis.Validation.Issues.FirstOrDefault( row => row.Severity == "Error" && row.Source is not null ) ?? _analysis.Validation.Issues.FirstOrDefault( row => row.Severity == "Error" ) ) is { } problem )
            {
                this.FindControl<ComboBox>( "StudioProblemFilter" )!.SelectedIndex = 1;
                this.FindControl<ListBox>( "StudioProblems" )!.SelectedItem = problem;
                if ( problem.Source is not null )
                {
                    ProblemNavigationTask = NavigateProblemAsync( problem );
                    await ProblemNavigationTask;
                    GlobalStatus.Text = reason + " " + GlobalStatus.Text + ". No files were written.";
                }
                else
                {
                    GlobalStatus.Text = reason + " Review the selected book-wide validation problem. No files were written.";
                }
            }
            else
            {
                GlobalStatus.Text = reason;
            }
        }
        catch ( Exception ex )
        {
            GlobalStatus.Text = reason + " Could not open the blocking error: " + ex.Message;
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

    private string? ReportUnavailable() => FileWriteInProgress ? "Wait for the current file write to finish." : _analysis.Validation.Report is null ? "Open a revision and run Validation before exporting its report." : null;

    internal ValidationReportDocument CreateValidationReport()
    {
        if ( _analysis.Validation.Report is null )
        {
            throw new InvalidOperationException( UiText.NoValidationSnapshotIsAvailableRunValidationFirst );
        }

        var version = typeof( App ).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? typeof( App ).Assembly.GetName().Version?.ToString() ?? "unknown";
        return _analysis.Validation.Report.Export( version,
            Session.ChangeVersion,
            !ReferenceEquals( _analysis.Validation.Revision, Session.Project.After ) || !ReferenceEquals( _analysis.Validation.Original, Session.Project.Before ),
            _analysis.Validation.Profile != ValidationProfileKey(),
            Session.Buffers );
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
        var inputs = new[]
        {
            Session.Project.Before?.SourcePath,
            Session.Project.After?.SourcePath,
            _livePdfSourcePath,
            _liveProjectPath,
            Session.Project.CompatibilitySourcePath
        };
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

            GlobalStatus.Text = $"Validation JSON report exported · {report.Scope} · captured project version {report.CapturedProjectVersion}" + ( report.AtExport.HasUnvalidatedDrafts ? " · drafts excluded" : "" ) + ( report.AtExport.CommittedResultsStale ? " · stale committed results identified" : "" );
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
            Describe( control, "Export validation JSON report", help );
        }
    }
}
