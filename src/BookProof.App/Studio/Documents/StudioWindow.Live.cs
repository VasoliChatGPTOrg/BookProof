using Avalonia.Layout;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal EditingSession Session;

    private Comparison? LiveComparison => _analysis.Comparison;

    private TextChange? _liveChange;
    private IReadOnlyList<PageMarker> _liveBaselinePages = [];
    private readonly SuppressionScope _rendering = new();
    internal readonly DocumentViews Views = new();

    internal Task PreviewUpdateTask => SplitView.PreviewUpdateTask;

    private TextBox? _activeText;

    private BookSources Sources => field ??= new( () => _closed ? null : Session, _fileWrites,
        CaptureWorkspaceReading, () => _inputGate.Lock( DocumentHost, LeftHost, InspectorHost ), PresentBookAsync );

    internal Task LoadBookAsync( BookSide side, Book book ) => Sources.LoadAsync( side, book );

    private async Task RemoveBookAsync( BookSide side )
    {
        if ( await Sources.RemoveAsync( side, ( title, message ) => Choices.RemoveSourceAsync( this, title, message ) ) is { } status )
        {
            GlobalStatus.Text = status;
        }
    }

    private Task PresentBookAsync( BookSide side )
    {
        Positions.EndReveal( side );
        PdfFocused = false;
        if ( side == BookSide.Revision && Session.Project.After is not null )
        {
            SelectSideForRebuild( side );
        }

        SetWorkMode( State.Mode );
        return RefreshAfterStructureChangeAsync();
    }

    // Session: kept, the replacement shows its workspace through RefreshAfterStructureChangeAsync on this slot, which supersedes an earlier refresh or validation.
    private readonly LatestOperation _reviewRefresh = new();

    /// <summary>
    /// Rebuilds the workspace after a change to the book's structure, content or files, the default reaction to an edit (TD-86,
    /// #639). The reading position of every pane is captured first and restored after the rebuild, as AGENTS.md requires, and
    /// the rebuild cancels a source-changing command workflow that is still running. A newer refresh supersedes this one.
    /// </summary>
    private Task RefreshAfterStructureChangeAsync() => RefreshLiveAsync( captureLocations: true );

    /// <summary>
    /// Rebuilds the workspace after an edit the panes already show, such as a draft typed in Code or Design, without
    /// capturing reading positions again, so the position the editing pane holds now is not replaced by an earlier capture
    /// (TD-86, #639). Like any refresh, it cancels a running source-changing command workflow and is superseded by a newer one.
    /// </summary>
    private Task RefreshAfterDraftEditAsync() => RefreshLiveAsync( captureLocations: false );

    /// <summary>The refresh both intents share; callers name their intent with the members above (tests/ci/test_refresh_intent.py).</summary>
    internal Task RefreshLiveAsync( bool captureLocations = true )
        => _closed ? Task.CompletedTask : _reviewRefresh.RunAsync( async work =>
        {
            using var report = Work.Begin( WorkKind.Refreshing, UiText.WorkRefreshing, _reviewRefresh.Cancel );
            await RefreshWorkspaceAsync( captureLocations, work );
        } );

    private async Task RefreshWorkspaceAsync( bool captureLocations, LatestOperation.Ticket work )
    {
        PositionIndicator.Cancel();
        CancelSynchronization();
        var session = Session;
        var previousComparison = LiveComparison;
        var previousChange = _liveChange;
        var previousOriginal = _analysis.ComparedOriginal;
        if ( !await Findings.PrepareValidationAsync( _analysis, session, false, work.Token ) || !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) )
            return;
        _analysis.ReconcileReviewDecisions( session );
        if ( captureLocations )
        {
            CaptureWorkspaceReading();
        }

        using ( var restoring = _restoringLocations.Enter() )
        {
            using ( _rendering.Enter() )
            {
                RebuildWorkspace( previousComparison, previousChange, previousOriginal );
            }
            RestoreRefreshedReading( restoring );
        }
        PositionIndicator.Queue();
        await FollowLivePdfAsync();
    }

    /// <summary>Rebuilds panes, changes, explorer, tabs, status and commands for the prepared comparison.</summary>
    private void RebuildWorkspace( Comparison? previousComparison, TextChange? previousChange, Book? previousOriginal )
    {
        UpdateWorkModeControls();
        CleanupLiveViews();
        var triple = State is { ThreeWay: true, Mode: WorkMode.Compare };
        PdfFocused &= triple;
        ApplyResponsiveWorkspace();
        if ( !triple )
        {
            ReleaseLivePdfControls();
        }

        var after = Session.Project.After;
        var before = Session.Project.Before;
        ProjectLabel.Text = after?.Title ?? before?.Title ?? UiText.StartOpenBook;
        _liveBaselinePages = _analysis.OriginalPages;
        var selectionLost = RetainSelectedChange( previousComparison, previousChange, previousOriginal, before );
        FilterLiveChanges( !selectionLost );
        UpdateCompareScopeControls();
        RenderValidationState();
        RefreshBookExplorer();
        ReconcileActiveDocument( before, after );
        UpdateActiveDocumentTabs();
        var panes = WorkspacePanes( triple, after is not null );
        EditorHost.Content = panes.Count == 0 ? EmptyWorkspace() : ComparisonColumns( panes );
        UpdateDocumentStatus();
        UpdateLiveCorrection();
        UpdateEditorContext();
        UpdateStyleCatalog();
        GlobalStatus.Text = RefreshStatus( selectionLost, after );
        UpdateLivePdfControls();
        UpdateFileCommands();
        Panes.AttachLiveBooks( before, after );
    }

    /// <summary>Forgets the PDF pane controls of a layout without the scan column.</summary>
    private void ReleaseLivePdfControls() => PdfPages.Detach();

    /// <summary>Keeps the selected change in the new comparison; true when an unchanged comparison lost its unique original.</summary>
    private bool RetainSelectedChange( Comparison? previousComparison, TextChange? previousChange, Book? previousOriginal, Book? before )
    {
        _liveChange = LiveComparison is null ? null
            : previousComparison is not null ? ComparisonEngine.RetainSelection( previousComparison, previousChange, LiveComparison )
            : LiveComparison.Changes is [ var first, .. ] ? first : null;
        return previousChange is not null && _liveChange is null && previousComparison?.Options == Session.Project.Options && ReferenceEquals( previousOriginal, before );
    }

    private string RefreshStatus( bool selectionLost, Book? after ) => selectionLost ? UiText.TheSelectedChangeNoLongerHasAUniqueOriginal
        : State.Mode == WorkMode.Edit ? after is null ? ShellText.LocalProcessing : UiText.EditingEpubLocalProcessing
        : UiText.Format( UiText.ChangesLocalProcessing, LiveComparison?.Changes.Count ?? 0 );

    /// <summary>Restores reading positions, ends the <paramref name="restoring"/> scope the rebuild began, then restores linked selections.</summary>
    private void RestoreRefreshedReading( IDisposable restoring )
    {
        try
        {
            RestoreWorkspaceReading();
        }
        finally
        {
            restoring.Dispose();
            _focusRestoredDocument = false;
        }
        foreach ( var buffer in Session.Buffers )
        {
            Linked.RestoreLinkedSelection( buffer );
        }
    }

    /// <summary>The PDF in three-way Compare, then each book side the mode shows; Edit shows only an open revision.</summary>
    private List<Control> WorkspacePanes( bool triple, bool hasRevision )
    {
        var panes = new List<Control>();
        if ( triple )
        {
            panes.Add( PdfPages.LivePdfPane() );
        }
        panes.AddRange( DocumentPanes.VisibleSides( State, hasRevision ).Select( Panes.LivePane ) );

        // The Print workspace shows the print of the revision beside it.
        _printPreviewPaneShown = PrintPreviewOffered && panes.Count == 1;
        if ( _printPreviewPaneShown )
        {
            panes.Add( PrintPreviewPane() );
        }
        else
        {
            // Outside the Print workspace nobody looks at the print: work on it stops.
            QueuePrintPreview();
        }

        return panes;
    }

    private StackPanel EmptyWorkspace() => new()
    {
        Classes = { StudioClasses.EmptyWorkspace },
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Children =
        {
            Heading( UiText.EpubEditor ),
            Row( Cmd( "open-revision", ShellText.OpenEpub, "open", true ), OutlineCommand( "open-project", ShellText.OpenProject, "folder" ) )
        }
    };

    private void RebuildBookPane( BookSide side )
    {
        Positions.ForgetPending( side );

        if ( Views[ side ].Host is null )
            return;
        Panes.LivePane( side );
        UpdateLayout();
    }

    private void CleanupLiveViews()
    {
        _syncScroll.StopAll();
        _sourceEdits.Cancel();
        _sourceCompletion.Cancel();
        Positions.ForgetPending();
        Views.Clear();
    }
}
