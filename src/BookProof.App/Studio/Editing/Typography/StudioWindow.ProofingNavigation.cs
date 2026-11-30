using BookProof.App.Dialogs.Proofing;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private enum ProofingFilter
    {
        All, Spelling, Grammar, Ocr, Typography
    }

    private sealed record ProofingQueue( ProofingScope Request, ProofingSettings Settings, ImmutableArray<ProofingDiagnostic> Findings, bool Live );

    private ( WorkspaceState Workspace, ProofingFilter Filter )? _proofingFilter;
    private ProofingQueue? _proofingQueue;
    private ProofingDiagnostic? _activeProofingIssue;
    private readonly TextBlock _proofingCounter = Text( "", "muted" );

    private static string[] ProofingNavigationCommands => [ "issue-navigation", "proof-issue-previous", "proof-issue-next", "proof-issue-reveal" ];

    private ProofingQueue? CurrentProofingQueue => _proofingQueue is { } queue && CurrentProofingQueueRequest( queue.Request ) ? queue : null;

    private bool CurrentProofingQueueRequest( ProofingScope request ) => !_closed &&
        ReferenceEquals( request.Session, Session ) && ReferenceEquals( request.Book, Session.Project.After ) && request.Version == Session.ChangeVersion;

    private void RegisterProofingNavigation()
    {
        _commandRouter.Register( "issue-navigation", ShowProofingIssuesAsync, ProofingNavigationUnavailable );
        _commandRouter.Register( "proof-issue-previous", () => MoveProofingIssueAsync( - 1 ), ProofingNavigationUnavailable );
        _commandRouter.Register( "proof-issue-reveal", RevealSelectedProofingIssueAsync, IgnoreProofingUnavailable );
        _commandRouter.Register( "proof-issue-next", () => MoveProofingIssueAsync( 1 ), ProofingNavigationUnavailable );
        _commandRouter.Register( [ "proof-filter-all", "proof-filter-spelling", "proof-filter-grammar", "proof-filter-ocr", "proof-filter-typography", "proof-filter-unresolved" ],
            SetProofingFilter, _ => ProofingOptionsUnavailable() );
    }

    private string? ProofingNavigationUnavailable() => ProofingOptionsUnavailable() ??
        ( CurrentProofingQueue is null ? UiText.ProofingQueueRequiresCheck : null );

    private ProofingFilter CurrentProofingFilter => _proofingFilter is { } chosen && ReferenceEquals( chosen.Workspace, State )
        ? chosen.Filter : ProofingFilter.All;

    private void SetProofingFilter( string command )
    {
        var filter = command switch
        {
            "proof-filter-spelling" => ProofingFilter.Spelling,
            "proof-filter-grammar" => ProofingFilter.Grammar,
            "proof-filter-ocr" => ProofingFilter.Ocr,
            "proof-filter-typography" => ProofingFilter.Typography,
            _ => ProofingFilter.All
        };
        _proofingFilter = ( State, filter );
        UpdateProofingCounter();
    }

    private ImmutableArray<ProofingDiagnostic> VisibleProofingIssues()
    {
        if ( CurrentProofingQueue is not { } queue )
            return [];
        ImmutableArray<ProofingDiagnostic> enabled = [ .. queue.Findings.Where( finding =>
            !State.DisabledProofingRules.Any( rule => rule.Blocks( finding ) ) && !ProofingLanguages.Excludes( State.DisabledProofingLanguages, finding ) && !IsKnownProofingTerm( finding ) ) ];
        return CurrentProofingFilter switch
        {
            ProofingFilter.Ocr => [ .. enabled.Where( finding => finding.OcrArtifact is not null ) ],
            ProofingFilter.Typography => [ .. enabled.Where( finding => finding.OcrArtifact is null ) ],
            ProofingFilter.All => enabled,
            _ => []
        };
    }

    private void UpdateProofingCounter()
    {
        var visible = VisibleProofingIssues();
        var index = _activeProofingIssue is { } active ? visible.IndexOf( active ) : - 1;
        _proofingCounter.Text = UiText.Format( UiText.ChangeIndexTotal, index + 1, visible.Length );
        StudioControls.Describe( _proofingCounter, _proofingCounter.Text );
        UpdateLiveProofingStatus( visible.Length );
        _proofingIssuesPanel?.Show( visible, _activeProofingIssue, _proofingCounter.Text );
    }

    private void SetProofingResults( ProofingScope request, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> findings, bool live = false )
    {
        _proofingQueue = new( request, settings, FilterByIgnoreRules( RetainUnsuppressedFindings( request, findings ) ), live );
        _activeProofingIssue = null;
        UpdateContentCommands();
    }

    private async Task ShowProofingIssuesAsync()
    {
        if ( CommandRefused( "issue-navigation" ) || CurrentProofingQueue is not { } queue )
            return;
        var dialog = new ProofingResultsDialog( queue.Request.Label, queue.Settings, VisibleProofingIssues() );
        if ( await dialog.ShowDialog<ProofingDiagnostic?>( this ) is { } finding )
        {
            await RevealProofingIssueAsync( queue, finding );
        }
    }

    private async Task MoveProofingIssueAsync( int direction )
    {
        if ( CommandRefused( direction < 0 ? "proof-issue-previous" : "proof-issue-next" ) || CurrentProofingQueue is not { } queue )
            return;
        var visible = VisibleProofingIssues();
        if ( visible.IsEmpty )
        {
            GlobalStatus.Text = UiText.ProofingFilterEmpty;
            return;
        }
        var index = _activeProofingIssue is { } active ? visible.IndexOf( active ) : - 1;
        var next = index < 0 ? ( direction < 0 ? visible.Length - 1 : 0 ) : ( index + direction + visible.Length ) % visible.Length;
        await RevealProofingIssueAsync( queue, visible[ next ] );
    }

    private void ShowSelectedProofingIssue( ProofingDiagnostic? issue )
    {
        _activeProofingIssue = issue;
        UpdateContentCommands();
    }

    private Task RevealSelectedProofingIssueAsync()
    {
        if ( CommandRefused( "proof-issue-reveal" ) || CurrentProofingQueue is not { } queue || _activeProofingIssue is not { } finding )
            return Task.CompletedTask;
        return RevealProofingIssueAsync( queue, finding );
    }

    private async Task RevealProofingIssueAsync( ProofingQueue queue, ProofingDiagnostic finding )
    {
        if ( !ReferenceEquals( queue, CurrentProofingQueue ) )
            return;
        await OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, finding.Path )
        {
            SourceOffset = finding.Range.Offset
        } );
        if ( !ContentUsesCode )
        {
            await SetActiveEditorAsync( EditorView.Code );
        }
        if ( !ReferenceEquals( queue, CurrentProofingQueue ) ||
            !Views[ BookSide.Revision ].Editors.TryGetValue( finding.Path, out var editor ) )
            return;
        new SourceSelection( finding.Range.Offset, finding.Range.Offset + finding.Range.Length ).Restore( editor, true );
        _activeProofingIssue = finding;
        UpdateContentCommands();
    }
}
