namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ProofingCommands? _proofingCommands;

    private ProofingSession? ActiveProofing => SessionParticipants?.Find<ProofingSession>();

    private ProofingCommands ProofingTools => _proofingCommands ??= new( () => ActiveProofing, () => CustomTabs.Workspace?.Id,
        () => CurrentProofingQueue is not null, HasListedProofingIssue, UiText.Lookup );

    private ProofingResults ProofingChecks => field ??= new( Findings );
    private ProofingDiagnostic? ActiveProofingIssue => ActiveProofing?.ActiveFinding;
    private readonly TextBlock _proofingCounter = Text( "", StudioClasses.Muted );

    private ProofingQueue? CurrentProofingQueue => _closed ? null : ProofingChecks.Current( Session );

    private void RegisterProofingNavigation() => ProofingTools.Register( _commandRouter, ShowProofingIssuesAsync, MoveProofingIssueAsync,
        RevealSelectedProofingIssueAsync, RefreshFilteredProofingIssues );

    private ProofingFilters CurrentProofingFilters => ActiveProofing?.Filters( CustomTabs.Workspace?.Id ) ?? default;

    private void SetProofingSearch( string text )
    {
        ActiveProofing?.SetSearch( CustomTabs.Workspace?.Id, text );
        RefreshFilteredProofingIssues();
    }

    /// <summary>The finding's context in the text it was found in, while its queue is current.</summary>
    private ProofingFindingContext? ProofingIssueContext( ProofingDiagnostic finding ) =>
        CurrentProofingQueue?.Request.Sources.FirstOrDefault( candidate => candidate.Path == finding.Path ) is { } source
            ? ProofingFindingContext.Of( source.Text, finding.Range ) : null;

    private void UpdateProofingFilterContext() => ActiveProofing?.EnterWorkspace( CustomTabs.Workspace?.Id );

    private void RefreshFilteredProofingIssues()
    {
        if ( ActiveProofingIssue is not null && !HasListedProofingIssue() )
        {
            ActiveProofing?.SelectFinding( null );
        }
        UpdateContentCommands();
    }

    private ProofingList ProofingRows() => new( CurrentProofingQueue?.Listed( CurrentProofingFilters, IsKnownProofingTerm ) ?? [], ActiveProofingIssue );

    private ImmutableArray<ProofingDiagnostic> VisibleProofingIssues() => ProofingRows().Unresolved;

    private bool HasListedProofingIssue() => ActiveProofingIssue is not null && ProofingRows().ContainsActive;

    private void UpdateProofingCounter()
    {
        var list = ProofingRows();
        var count = list.Unresolved.Length;
        _proofingCounter.Text = UiText.Format( ReviewText.ChangeIndexTotal, list.Position, count );
        Describe( _proofingCounter, _proofingCounter.Text );
        UpdateLiveProofingStatus( count );
        var chosen = ActiveProofingIssue is { } finding ? ChosenProofingReplacement( finding ) : null;
        _proofingIssuesPanel?.Show( list.Rows, ActiveProofingIssue, chosen, _proofingCounter.Text, CurrentProofingFilters.Search ?? "", CurrentProofingQueue?.Request.Label );
        _status.ShowIssues( count );
    }

    private bool SetProofingResults( FindingsRun run, ProofingScope request, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> findings, bool live = false,
        ProofingProviders? providers = null, IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )>? resolved = null )
    {
        if ( !ProofingChecks.Publish( run, request, settings, findings, live, providers, resolved ) )
            return false;
        ActiveProofing?.SelectFinding( null );
        UpdateContentCommands();
        return true;
    }

    /// <summary>Forgets the proofing queue and withdraws its registry result.</summary>
    private void ClearProofingQueue()
    {
        ActiveProofing?.SelectFinding( null );
        ProofingChecks.Clear( Session );
    }

    private async Task ShowProofingIssuesAsync()
    {
        if ( CommandRefused( ProofingCommands.Show ) || CurrentProofingQueue is not { } queue )
            return;
        var dialog = new ProofingResultsDialog( queue.Request.Label, queue.Settings, VisibleProofingIssues(), queue.Providers, _runtime.SpellingDictionaries.Root );
        if ( await DialogViewWindow.ShowAsync<ProofingDiagnostic?>( this, dialog ) is { } finding )
        {
            await RevealProofingIssueAsync( queue, finding );
        }
    }

    private async Task MoveProofingIssueAsync( int direction )
    {
        if ( CommandRefused( direction < 0 ? ProofingCommands.Previous : ProofingCommands.Next ) || CurrentProofingQueue is not { } queue )
            return;
        if ( ProofingRows().Next( direction ) is not { } next )
        {
            GlobalStatus.Text = UiText.ProofingFilterEmpty;
            return;
        }
        await RevealProofingIssueAsync( queue, next );
    }

    private void ShowSelectedProofingIssue( ProofingDiagnostic? issue )
    {
        ActiveProofing?.SelectFinding( issue );
        UpdateContentCommands();
    }

    private Task RevealSelectedProofingIssueAsync()
    {
        if ( CommandRefused( ProofingCommands.Reveal ) || CurrentProofingQueue is not { } queue || ActiveProofingIssue is not { } finding )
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
        if ( finding.Category is ProofingDiagnosticKind.Grammar or ProofingDiagnosticKind.Spelling && !Selections.UsesCode &&
            Session.FindBuffer( BookSide.Revision, finding.Path ) is { } buffer &&
            Linked.SourceLocation( buffer, finding.Range.Offset ).BlockIndex is { } block && Linked.SourceLocation( buffer, end ).BlockIndex == block )
        {
            SetContentSelection( buffer, new( buffer.Draft, finding.Range.Offset, end ) );
            Linked.HighlightDesignSelection( buffer, true, expandCaretElement: false );
        }
        else
        {
            if ( !Selections.UsesCode )
            {
                await SetActiveEditorAsync( EditorView.Code );
            }
            if ( !CurrentTarget() || Session.FindBuffer( BookSide.Revision, finding.Path ) is not { } source ||
                !Views[ BookSide.Revision ].Editors.TryGetValue( finding.Path, out var editor ) )
                return;
            editor.TextArea.Focus();
            new SourceSelection( finding.Range.Offset, end ).Restore( editor );
            SetContentSelection( source, new( source.Draft, finding.Range.Offset, end ) );
            Linked.RevealCodeCaret( BookSide.Revision, editor );
        }
        ActiveProofing?.SelectFinding( finding );
        UpdateContentCommands();
        return;

        bool CurrentTarget() => ReferenceEquals( queue, CurrentProofingQueue ) && !PdfFocused &&
            State.ActiveSide == BookSide.Revision && State.ActivePath == finding.Path;
    }
}
