using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private enum ProofingFilter
    {
        All, Spelling, Grammar, Ocr, Typography, Unresolved
    }

    /// <summary>
    /// A finding the queue no longer offers for correction: accepted (its range is the replacement's range in the corrected
    /// text) or ignored. It stays listed with its status until the next check.
    /// </summary>
    private sealed record ResolvedProofingFinding( ProofingDiagnostic Finding, ProofingFindingStatus Status );

    private sealed record ProofingQueue( ProofingScope Request, ProofingSettings Settings, ImmutableArray<ProofingDiagnostic> Findings, bool Live, ProofingProviders? Providers )
    {
        public ImmutableArray<ResolvedProofingFinding> Resolved { get; init; } = [];

        internal ProofingQueue Resolve( IEnumerable<ProofingDiagnostic> findings, ProofingFindingStatus status ) => this with
        {
            Resolved = Resolved.AddRange( findings.Select( finding => new ResolvedProofingFinding( finding, status ) ) )
        };
    }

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
        _commandRouter.Register( "proof-issue-reveal", RevealSelectedProofingIssueAsync, ListedProofingIssueUnavailable );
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
            "proof-filter-unresolved" => ProofingFilter.Unresolved,
            _ => ProofingFilter.All
        };
        _proofingFilter = ( State, filter );
        UpdateProofingCounter();
    }

    /// <summary>The findings the correction commands act on: the listed findings that are still unresolved.</summary>
    private ImmutableArray<ProofingDiagnostic> VisibleProofingIssues() =>
        [ .. ListedProofingFindings().Where( row => row.Status == ProofingFindingStatus.Unresolved ).Select( row => row.Finding ) ];

    /// <summary>
    /// The findings the table lists: the queue's findings and those accepted or ignored since the check, in source order,
    /// narrowed by the kind and text filters. The Unresolved filter leaves out the accepted and ignored ones.
    /// </summary>
    private ImmutableArray<ProofingFindingRow> ListedProofingFindings()
    {
        if ( CurrentProofingQueue is not { } queue )
            return [];
        var filter = CurrentProofingFilter;
        var search = CurrentProofingSearch.Trim();
        var sourceOrder = queue.Request.Sources
            .Select( ( source, index ) => ( source.Path, index ) )
            .ToDictionary( item => item.Path, item => item.index, StringComparer.Ordinal );
        IEnumerable<ProofingFindingRow> resolved = filter == ProofingFilter.Unresolved ? [] : queue.Resolved.Select( entry => new ProofingFindingRow( entry.Finding, entry.Status ) );
        return [ .. queue.Findings
            .Select( finding => new ProofingFindingRow( finding, ProofingFindingStatus.Unresolved ) )
            .Concat( resolved )
            .Where( row => Listed( row.Finding ) )
            .OrderBy( row => sourceOrder.GetValueOrDefault( row.Finding.Path ) )
            .ThenBy( row => row.Finding.Range.Offset ) ];

        bool Listed( ProofingDiagnostic finding ) => OfFilteredKind( finding ) && ContainsProofingSearch( finding, search ) &&
            !State.DisabledProofingRules.Any( rule => rule.Blocks( finding ) ) && !ProofingLanguages.Excludes( State.DisabledProofingLanguages, finding ) && !IsKnownProofingTerm( finding );

        bool OfFilteredKind( ProofingDiagnostic finding ) => filter switch
        {
            ProofingFilter.Ocr => finding.Category == ProofingDiagnosticKind.Ocr,
            ProofingFilter.Typography => finding.Category == ProofingDiagnosticKind.Typography,
            ProofingFilter.Grammar => finding.Category == ProofingDiagnosticKind.Grammar,
            ProofingFilter.Spelling => finding.Category == ProofingDiagnosticKind.Spelling,
            _ => true
        };
    }

    /// <summary>Going to a finding works for every listed one, including an accepted finding, whose range is its correction.</summary>
    private string? ListedProofingIssueUnavailable() => ProofingNavigationUnavailable() ??
        ( _activeProofingIssue is { } finding && ListedProofingFindings().Any( row => row.Finding == finding ) ? null : UiText.SelectProofingIssueFirst );

    private void UpdateProofingCounter()
    {
        var listed = ListedProofingFindings();
        var visible = VisibleProofingIssues();
        var index = _activeProofingIssue is { } active ? visible.IndexOf( active ) : - 1;
        _proofingCounter.Text = UiText.Format( UiText.ChangeIndexTotal, index + 1, visible.Length );
        StudioControls.Describe( _proofingCounter, _proofingCounter.Text );
        UpdateLiveProofingStatus( visible.Length );
        var chosen = _activeProofingIssue is { } finding ? ChosenProofingReplacement( finding ) : null;
        _proofingIssuesPanel?.Show( listed, _activeProofingIssue, chosen, _proofingCounter.Text, CurrentProofingSearch, CurrentProofingQueue?.Request.Label );
        _status.ShowIssues( visible.Length );
    }

    private void SetProofingResults( ProofingScope request, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> findings, bool live = false,
        ProofingProviders? providers = null, ImmutableArray<ResolvedProofingFinding> resolved = default )
    {
        var open = FilterByIgnoreRules( RetainUnsuppressedFindings( request, findings ) );
        // An occurrence ignored once returns when its context changed; it is then listed once, as unresolved.
        _proofingQueue = new( request, settings, open, live, providers )
        {
            Resolved = resolved.IsDefault ? [] : [ .. resolved.Where( entry => !open.Contains( entry.Finding ) ) ]
        };
        _activeProofingIssue = null;
        UpdateContentCommands();
    }

    private async Task ShowProofingIssuesAsync()
    {
        if ( CommandRefused( "issue-navigation" ) || CurrentProofingQueue is not { } queue )
            return;
        var dialog = new ProofingResultsDialog( queue.Request.Label, queue.Settings, VisibleProofingIssues(), queue.Providers, _runtime.SpellingDictionaries.Root );
        if ( await dialog.ShowDialog<ProofingDiagnostic?>( this ).ConfigureAwait(false) is { } finding )
        {
            await RevealProofingIssueAsync( queue, finding ).ConfigureAwait(false);
        }
    }

    private async Task MoveProofingIssueAsync( int direction )
    {
        if ( CommandRefused( direction < 0 ? "proof-issue-previous" : "proof-issue-next" ) || CurrentProofingQueue is not { } queue )
            return;
        var listed = ListedProofingFindings();
        if ( !listed.Any( row => row.Status == ProofingFindingStatus.Unresolved ) )
        {
            GlobalStatus.Text = UiText.ProofingFilterEmpty;
            return;
        }
        // Previous and next step over accepted and ignored rows to the nearest unresolved finding in that direction.
        var index = _activeProofingIssue is { } active ? listed.Select( row => row.Finding ).ToList().IndexOf( active ) : - 1;
        var next = index < 0 && direction < 0 ? listed.Length : index;
        do
        {
            next = ( next + direction + listed.Length ) % listed.Length;
        }
        while ( listed[ next ].Status != ProofingFindingStatus.Unresolved );
        await RevealProofingIssueAsync( queue, listed[ next ].Finding ).ConfigureAwait(false);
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
        } ).ConfigureAwait(false);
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
                await SetActiveEditorAsync( EditorView.Code ).ConfigureAwait(false);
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
