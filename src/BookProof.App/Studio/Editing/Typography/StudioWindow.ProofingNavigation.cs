using System.Runtime.CompilerServices;
using Vipl.BookProof.App.Dialogs.Proofing;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private enum ProofingFilter
    {
        All, Spelling, Grammar, Ocr, Typography, Unresolved
    }

    /// <summary>
    /// The parameters of the current proofing check and the registry result it published. The findings and their
    /// resolutions belong to <see cref="Results"/>: an accepted finding (its range is the replacement's range in the corrected
    /// text) or an ignored one stays listed with its status until the next check. The queue is current only while the
    /// registry still publishes that result.
    /// </summary>
    private sealed record ProofingQueue( ProofingScope Request, ProofingSettings Settings, FindingsSnapshot Results, bool Live, ProofingProviders? Providers )
    {
        internal IEnumerable<ProofingFinding> Findings => Results.Findings.OfType<ProofingFinding>();

        /// <summary>The findings still to correct, in the order the check reported them.</summary>
        internal ImmutableArray<ProofingDiagnostic> Open => [ .. Findings.Where( finding => finding.Resolution == FindingResolution.Open ).Select( finding => finding.Diagnostic ) ];

        /// <summary>The findings accepted or ignored since the check, with their resolutions.</summary>
        internal IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )> Resolved =>
            Findings.Where( finding => finding.Resolution != FindingResolution.Open ).Select( finding => ( finding.Diagnostic, finding.Resolution ) );

        /// <summary>The registry finding of a listed diagnostic, preferring the open one when an equal finding was resolved too.</summary>
        internal ProofingFinding? Find( ProofingDiagnostic diagnostic ) =>
            Findings.Where( finding => finding.Diagnostic == diagnostic ).OrderBy( finding => finding.Resolution ).FirstOrDefault();
    }

    private readonly record struct ProofingFilters( ProofingFilter Category, string? Search );

    private readonly ConditionalWeakTable<WorkspaceState, Dictionary<( WorkspaceKind Kind, string? CustomId ), ProofingFilters>> _proofingFilters = new();
    private ( WorkspaceState State, WorkspaceKind Kind, string? CustomId )? _proofingFilterContext;
    private ProofingQueue? _proofingQueue;
    private ProofingDiagnostic? _activeProofingIssue;
    private readonly TextBlock _proofingCounter = Text( "", StudioClasses.Muted );

    private static string[] ProofingNavigationCommands => [ "issue-navigation", "proof-issue-previous", "proof-issue-next", "proof-issue-reveal" ];

    private ProofingQueue? CurrentProofingQueue => _proofingQueue is { } queue && CurrentProofingQueueRequest( queue.Request ) &&
        Findings.IsCurrent( Session, queue.Results ) ? queue : null;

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

    private ( WorkspaceKind Kind, string? CustomId ) ProofingWorkspace => ( State.ActiveWorkspace, _customWorkspace?.Id );

    private ProofingFilters CurrentProofingFilters => _proofingFilters.TryGetValue( State, out var filters )
        ? filters.GetValueOrDefault( ProofingWorkspace ) : default;

    private void SetProofingSearch( string text ) => SetProofingFilters( CurrentProofingFilters with
    {
        Search = text
    } );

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
        SetProofingFilters( CurrentProofingFilters with
        {
            Category = filter
        } );
    }

    private void SetProofingFilters( ProofingFilters filters )
    {
        _proofingFilters.GetValue( State, static _ => [] )[ ProofingWorkspace ] = filters;
        RefreshFilteredProofingIssues();
    }

    /// <summary>The shared result remains available, while selection belongs to the current workspace.</summary>
    private void UpdateProofingFilterContext()
    {
        var ( kind, customId ) = ProofingWorkspace;
        var context = ( State, kind, customId );
        if ( _proofingFilterContext == context )
            return;
        _proofingFilterContext = context;
        _activeProofingIssue = null;
    }

    /// <summary>Selection follows the listed rows, including resolved findings that can still be revealed.</summary>
    private void RefreshFilteredProofingIssues()
    {
        if ( _activeProofingIssue is { } active && !ListedProofingFindings().Any( row => row.Finding == active ) )
        {
            _activeProofingIssue = null;
        }
        UpdateContentCommands();
    }

    /// <summary>The findings the correction commands act on: the listed findings that are still unresolved.</summary>
    private ImmutableArray<ProofingDiagnostic> VisibleProofingIssues() =>
        [ .. ListedProofingFindings().Where( row => row.Status == FindingResolution.Open ).Select( row => row.Finding ) ];

    /// <summary>
    /// The findings the table lists: the registry result's open findings and those accepted or ignored since the check, in
    /// source order, narrowed by the kind and text filters. The Unresolved filter leaves out the accepted and ignored ones.
    /// </summary>
    private ImmutableArray<ProofingFindingRow> ListedProofingFindings()
    {
        if ( CurrentProofingQueue is not { } queue )
            return [];
        var settings = CurrentProofingFilters;
        var filter = settings.Category;
        var search = settings.Search?.Trim() ?? "";
        var sourceOrder = queue.Request.Sources
            .Select( ( source, index ) => ( source.Path, index ) )
            .ToDictionary( item => item.Path, item => item.index, StringComparer.Ordinal );
        return [ .. queue.Findings
            .Where( finding => filter != ProofingFilter.Unresolved || finding.Resolution == FindingResolution.Open )
            .Select( finding => new ProofingFindingRow( finding.Diagnostic, finding.Resolution ) )
            .Where( Listed )
            .OrderBy( row => sourceOrder.GetValueOrDefault( row.Finding.Path ) )
            .ThenBy( row => row.Finding.Range.Offset ) ];

        bool Listed( ProofingFindingRow row )
        {
            var finding = row.Finding;
            return OfFilteredKind( finding ) && ProofingIssuesPanel.Matches( row, search ) &&
                !State.DisabledProofingRules.Any( rule => rule.Blocks( finding ) ) && !ProofingLanguages.Excludes( State.DisabledProofingLanguages, finding ) && !IsKnownProofingTerm( finding );
        }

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
        Describe( _proofingCounter, _proofingCounter.Text );
        UpdateLiveProofingStatus( visible.Length );
        var chosen = _activeProofingIssue is { } finding ? ChosenProofingReplacement( finding ) : null;
        _proofingIssuesPanel?.Show( listed, _activeProofingIssue, chosen, _proofingCounter.Text, CurrentProofingFilters.Search ?? "", CurrentProofingQueue?.Request.Label );
        _status.ShowIssues( visible.Length );
    }

    /// <summary>The registry input of a proofing check: its session, the revision it read and the draft version it read.</summary>
    private static FindingsInput ProofingInput( ProofingScope request ) => new( request.Session, request.Book, request.Version );

    /// <summary>
    /// Publishes the findings of <paramref name="run"/> as the registry's proofing result and makes it the queue. A run that
    /// is no longer the latest, or reads an older draft, publishes nothing and the current queue stays.
    /// </summary>
    private bool SetProofingResults( FindingsRun run, ProofingScope request, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> findings, bool live = false,
        ProofingProviders? providers = null, IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )>? resolved = null )
    {
        var ( unsuppressed, retainedIgnores ) = PrepareProofingIgnores( request, findings );
        var open = FilterByIgnoreRules( unsuppressed );
        // An occurrence ignored once returns when its context changed; it is then listed once, as unresolved.
        var results = FindingsSnapshot.ForProofing( run, open, ( resolved ?? [] ).Where( entry => !open.Contains( entry.Diagnostic ) ) );
        if ( !Findings.Publish( results ) )
            return false;
        _ignoredOccurrences = retainedIgnores;
        _ignoredOccurrenceSession = request.Session;
        _proofingQueue = new( request, settings, results, live, providers );
        _activeProofingIssue = null;
        UpdateContentCommands();
        return true;
    }

    /// <summary>
    /// Records that <paramref name="findings"/> were accepted or ignored as a new registry snapshot of the queue's run, and
    /// keeps the queue on it. Refused when the queue's result is no longer the published one.
    /// </summary>
    private bool ResolveProofingFindings( ProofingQueue queue, IEnumerable<ProofingDiagnostic> findings, FindingResolution resolution, ProofingScope? request = null )
    {
        var chosen = findings.ToHashSet();
        var ids = queue.Findings
            .Where( finding => finding.Resolution == FindingResolution.Open && chosen.Contains( finding.Diagnostic ) )
            .Select( finding => finding.Id );
        var revised = queue.Results.Resolve( ids, resolution );
        if ( !Findings.Revise( queue.Results, revised ) )
            return false;
        _proofingQueue = queue with
        {
            Request = request ?? queue.Request,
            Results = revised
        };
        return true;
    }

    /// <summary>Forgets the proofing queue and withdraws its registry result.</summary>
    private void ClearProofingQueue()
    {
        _proofingQueue = null;
        _activeProofingIssue = null;
        Findings.Withdraw( Session, FindingSource.Proofing );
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
        var listed = ListedProofingFindings();
        // Previous and next step over accepted and ignored rows to the nearest unresolved finding in that direction.
        var index = _activeProofingIssue is { } active ? listed.Select( row => row.Finding ).ToList().IndexOf( active ) : - 1;
        if ( FindingNavigation.Step( listed.Length, index, direction, candidate => listed[ candidate ].Status == FindingResolution.Open ) is not { } next )
        {
            GlobalStatus.Text = UiText.ProofingFilterEmpty;
            return;
        }
        await RevealProofingIssueAsync( queue, listed[ next ].Finding );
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
        }, CurrentTarget );
        if ( !CurrentTarget() )
            return;
        var end = finding.Range.Offset + finding.Range.Length;
        if ( finding.Category is ProofingDiagnosticKind.Grammar or ProofingDiagnosticKind.Spelling && !ContentUsesCode &&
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
            if ( !CurrentTarget() || Session.FindBuffer( BookSide.Revision, finding.Path ) is not { } source ||
                !Views[ BookSide.Revision ].Editors.TryGetValue( finding.Path, out var editor ) )
                return;
            editor.TextArea.Focus();
            new SourceSelection( finding.Range.Offset, end ).Restore( editor );
            SetContentSelection( source, new( source.Draft, finding.Range.Offset, end ) );
            RevealCodeCaret( BookSide.Revision, editor );
        }
        _activeProofingIssue = finding;
        UpdateContentCommands();
        return;

        bool CurrentTarget() => ReferenceEquals( queue, CurrentProofingQueue ) && !PdfFocused &&
            State.ActiveSide == BookSide.Revision && State.ActivePath == finding.Path;
    }
}
