using Avalonia.Layout;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal EditingSession Session;

    /// <summary>The comparison that the workspace shows, with the drafts of the last typing pause when there are any (#739).</summary>
    private Comparison? LiveComparison => DraftMonitor is { } monitor ? monitor.Comparison : _analysis.Comparison;

    private readonly SuppressionScope _rendering = new();
    internal readonly DocumentViews Views = new();

    private TextBox? _activeText;

    /// <summary>What the status bar says after a document has been shown. It answers no command, so it is not announced.</summary>
    private string? _restingStatus;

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
            ActiveDocument.SelectSideForRebuild( side );
        }

        SetWorkMode( State.Mode );
        return RefreshAfterStructureChangeAsync();
    }

    // Session: kept, the replacement shows its workspace through RefreshAfterStructureChangeAsync on this slot, which supersedes an earlier refresh or validation.
    private readonly LatestOperation _reviewRefresh = new();

    /// <summary>Counts the refreshes, so one that was canceled shows nothing after a newer one.</summary>
    private int _refreshRequests;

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

    private ValidationWorkflow ValidationChecks => field ??= new( Findings, _analysis, _reviewRefresh, () => _closed ? null : Session );

    internal async Task RefreshLiveAsync( bool captureLocations = true )
    {
        if ( _closed )
            return;
        PositionIndicator.Cancel();
        CancelSynchronization();
        var session = Session;
        var request = ++ _refreshRequests;
        var previous = ReviewActions.CaptureSelection();
        bool canceled = false, shown = false;
        await ValidationChecks.RefreshAsync( Report, ShowWorkspace );
        if ( !canceled || shown || _closed || request != _refreshRequests || !ReferenceEquals( session, Session ) )
            return;
        // Cancel ends the wait for the results. The change that asked for the refresh, such as an opened book, is shown without them (#63).
        _analysis.ForgetOtherBooks( session.Project );
        await ShowWorkspace();
        GlobalStatus.Text = UiText.RefreshCanceled;
        return;

        IDisposable Report( Action cancel ) => Work.Begin( WorkKind.Refreshing, UiText.WorkRefreshing, () =>
        {
            canceled = true;
            cancel();
        } );

        Task ShowWorkspace()
        {
            shown = true;
            return RefreshWorkspaceAsync( captureLocations, previous );
        }
    }

    private async Task RefreshWorkspaceAsync( bool captureLocations, ComparisonSelection previous )
    {
        Positions.Rebuild( captureLocations, _rendering, () => RebuildWorkspace( previous ) );
        PositionIndicator.Queue();
        await PdfPages.FollowLivePdfAsync();
    }

    /// <summary>Rebuilds panes, changes, explorer, tabs, status and commands for the prepared comparison.</summary>
    private void RebuildWorkspace( ComparisonSelection previous )
    {
        UpdateWorkModeControls();
        CleanupLiveViews();
        var columns = new DocumentColumns( State, Session.Project.After is not null, PrintPreviewOffered );
        PdfFocused &= columns.Scan;
        ApplyResponsiveWorkspace();
        if ( !columns.Scan )
        {
            PdfPages.Detach();
        }

        var after = Session.Project.After;
        var before = Session.Project.Before;
        ProjectLabel.Text = after?.Title ?? before?.Title ?? UiText.StartOpenBook;
        var selectionLost = ReviewActions.RestoreSelection( previous );
        UpdateCompareScopeControls();
        RenderValidationState();
        RefreshBookExplorer();
        ActiveDocument.Reconcile();
        TabActions.UpdateActiveDocumentTabs();
        EditorHost.Content = columns.Count == 0 ? EmptyWorkspace()
            : Panes.Compose( columns, PdfPages.LivePdfPane, UiText.PDF, PrintPreviewPane, UiText.PrintPreviewCaption, AlignmentMenu.Divider, AlignmentMenu.ClearDividers );
        if ( !columns.Preview )
        {
            QueuePrintPreview();
        }
        UpdateDocumentStatus();
        ReviewActions.ShowSelection();
        UpdateEditorContext();
        UpdateStyleCatalog();
        GlobalStatus.Text = State.Mode == WorkMode.Edit && !selectionLost
            ? after is null ? ShellText.LocalProcessing : ShellText.EditingEpubLocalProcessing
            : ComparisonSelection.Status( selectionLost, LiveComparison );
        _restingStatus = selectionLost ? null : GlobalStatus.Text;
        PdfPages.UpdateLivePdfControls();
        UpdateFileCommands();
        Panes.AttachLiveBooks( before, after );
        ChangeNavigation.MarkSelected();
        DraftMonitor?.Renew();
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
        SplitPresenter.Restore();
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
