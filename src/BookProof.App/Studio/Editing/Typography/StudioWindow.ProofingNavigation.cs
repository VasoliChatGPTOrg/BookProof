using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private enum ProofingFilter
    {
        All, Spelling, Grammar, Ocr, Typography
    }

    private sealed record ProofingQueue( ProofingScope Request, ProofingSettings Settings, ImmutableArray<ProofingDiagnostic> Findings, bool Live, ProofingProviders? Providers );

    private ( WorkspaceState Workspace, ProofingFilter Filter )? _proofingFilter;
    private ( WorkspaceState Workspace, string Text )? _proofingSearch;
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

    /// <summary>The text the visible findings contain, kept for the workspace it was typed in.</summary>
    private string CurrentProofingSearch => _proofingSearch is { } chosen && ReferenceEquals( chosen.Workspace, State ) ? chosen.Text : "";

    private void SetProofingSearch( string text )
    {
        _proofingSearch = ( State, text );
        // A finding the filter hides is no longer the one the commands act on.
        if ( _activeProofingIssue is { } active && !VisibleProofingIssues().Contains( active ) )
        {
            _activeProofingIssue = null;
        }
        UpdateContentCommands();
    }

    private static bool ContainsProofingSearch( ProofingDiagnostic finding, string search ) => search.Length == 0 ||
        new[]
        {
            finding.MatchText, finding.Evidence, finding.Path, finding.Suggestion?.After
        }
            .Any( text => text?.Contains( search, StringComparison.OrdinalIgnoreCase ) == true );

    /// <summary>The finding's context in the text it was found in, while its queue is current.</summary>
    private ProofingFindingContext? ProofingIssueContext( ProofingDiagnostic finding ) =>
        CurrentProofingQueue?.Request.Sources.FirstOrDefault( candidate => candidate.Path == finding.Path ) is { } source
            ? ProofingFindingContext.Of( source.Text, finding.Range ) : null;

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
        var search = CurrentProofingSearch.Trim();
        ImmutableArray<ProofingDiagnostic> enabled = [ .. queue.Findings.Where( finding =>
            !State.DisabledProofingRules.Any( rule => rule.Blocks( finding ) ) && !ProofingLanguages.Excludes( State.DisabledProofingLanguages, finding ) && !IsKnownProofingTerm( finding )
            && ContainsProofingSearch( finding, search ) ) ];
        return CurrentProofingFilter switch
        {
            ProofingFilter.Ocr => OfKind( ProofingDiagnosticKind.Ocr ),
            ProofingFilter.Typography => OfKind( ProofingDiagnosticKind.Typography ),
            ProofingFilter.Grammar => OfKind( ProofingDiagnosticKind.Grammar ),
            ProofingFilter.Spelling => OfKind( ProofingDiagnosticKind.Spelling ),
            ProofingFilter.All => enabled,
            _ => []
        };

        ImmutableArray<ProofingDiagnostic> OfKind( ProofingDiagnosticKind kind ) => [ .. enabled.Where( finding => finding.Category == kind ) ];
    }

    private void UpdateProofingCounter()
    {
        var visible = VisibleProofingIssues();
        var index = _activeProofingIssue is { } active ? visible.IndexOf( active ) : - 1;
        _proofingCounter.Text = UiText.Format( UiText.ChangeIndexTotal, index + 1, visible.Length );
        StudioControls.Describe( _proofingCounter, _proofingCounter.Text );
        UpdateLiveProofingStatus( visible.Length );
        _proofingIssuesPanel?.Show( visible, _activeProofingIssue, _proofingCounter.Text, CurrentProofingSearch );
        _status.ShowIssues( visible.Length );
    }

    private void SetProofingResults( ProofingScope request, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> findings, bool live = false,
        ProofingProviders? providers = null )
    {
        _proofingQueue = new( request, settings, FilterByIgnoreRules( RetainUnsuppressedFindings( request, findings ) ), live, providers );
        _activeProofingIssue = null;
        UpdateContentCommands();
    }

    private async Task ShowProofingIssuesAsync()
    {
        if ( CommandRefused( "issue-navigation" ) || CurrentProofingQueue is not { } queue )
            return;
        var dialog = new ProofingResultsDialog( queue.Request.Label, queue.Settings, VisibleProofingIssues(), queue.Providers, _runtime.SpellingDictionaries.Root );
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
        var end = finding.Range.Offset + finding.Range.Length;
        if ( finding.Category is ( ProofingDiagnosticKind.Grammar or ProofingDiagnosticKind.Spelling ) && !ContentUsesCode && ReferenceEquals( queue, CurrentProofingQueue ) &&
            Session.FindBuffer( BookSide.Revision, finding.Path ) is { } buffer &&
            SourceLocation( buffer, finding.Range.Offset ).BlockIndex is { } block && SourceLocation( buffer, end ).BlockIndex == block )
        {
            SetContentSelection( buffer, new( buffer.Draft, finding.Range.Offset, end ) );
            HighlightDesignSelection( buffer, true, expandCaretElement: false );
        }
        else
        {
            if ( !ContentUsesCode )
            {
                await SetActiveEditorAsync( EditorView.Code );
            }
            if ( !ReferenceEquals( queue, CurrentProofingQueue ) || Session.FindBuffer( BookSide.Revision, finding.Path ) is not { } source ||
                !Views[ BookSide.Revision ].Editors.TryGetValue( finding.Path, out var editor ) )
                return;
            editor.TextArea.Focus();
            new SourceSelection( finding.Range.Offset, end ).Restore( editor );
            SetContentSelection( source, new( source.Draft, finding.Range.Offset, end ) );
            RevealCodeCaret( BookSide.Revision, editor );
        }
        _activeProofingIssue = finding;
        UpdateContentCommands();
    }
}
