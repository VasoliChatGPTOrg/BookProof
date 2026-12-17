namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ProofingCommands? _proofingCommands;

    private ProofingSession? ActiveProofing => SessionParticipants?.Find<ProofingSession>();

    private ProofingCommands ProofingTools => _proofingCommands ??= new( () => ActiveProofing, () => CustomTabs.Workspace?.Id,
        () => CurrentProofingQueue is not null, ReviewIssues.HasSelection, UiText.Lookup );

    private ProofingResults ProofingChecks => ReviewIssues.Results;
    private ProofingDiagnostic? ActiveProofingIssue => ReviewIssues.Active;
    private readonly TextBlock _proofingCounter = Text( "", StudioClasses.Muted );

    private ProofingQueue? CurrentProofingQueue => ReviewIssues.Queue;

    private void RegisterProofingNavigation() => ProofingTools.Register( _commandRouter, ReviewIssues.ShowAsync, ReviewIssues.MoveAsync,
        ReviewIssues.RevealSelectedAsync, ReviewIssues.RefreshFilters );

    private ProofingReview ReviewIssues => field ??= new( new ProofingReviewHost( this ), Findings, _runtime.SpellingDictionaries );

    private sealed class ProofingReviewHost( StudioWindow window ) : IProofingReviewHost
    {
        public EditingSession? Current => window._closed ? null : window.Session;
        public ProofingSession? Participant => window.ActiveProofing;
        public string? WorkspaceId => window.CustomTabs.Workspace?.Id;
        public string IgnoreAllTitle => UiText.RibbonIgnoreAll;

        public bool Refused( string command ) => window.CommandRefused( command );

        public bool Known( ProofingDiagnostic finding ) => window.IsKnownProofingTerm( finding );

        public Task<T> ShowAsync<T>( DialogView dialog ) => DialogViewWindow.ShowAsync<T>( window, dialog );

        public Task RevealAsync( ProofingQueue queue, ProofingDiagnostic finding ) => window.RevealProofingIssueAsync( queue, finding );

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public void Refresh() => window.UpdateContentCommands();
    }

    private void UpdateProofingFilterContext() => ActiveProofing?.EnterWorkspace( CustomTabs.Workspace?.Id );

    private void UpdateProofingCounter()
    {
        var list = ReviewIssues.Rows;
        var count = list.Unresolved.Length;
        _proofingCounter.Text = UiText.Format( ReviewText.ChangeIndexTotal, list.Position, count );
        Describe( _proofingCounter, _proofingCounter.Text );
        UpdateLiveProofingStatus( count );
        var chosen = ActiveProofingIssue is { } finding ? ChosenProofingReplacement( finding ) : null;
        _proofingIssuesPanel?.Show( list.Rows, ActiveProofingIssue, chosen, _proofingCounter.Text, ReviewIssues.Filters.Search ?? "", CurrentProofingQueue?.Request.Label );
        _status.ShowIssues( count );
    }

    /// <summary>Forgets the proofing queue and withdraws its registry result.</summary>
    private void ClearProofingQueue()
    {
        ActiveProofing?.SelectFinding( null );
        ProofingChecks.Clear( Session );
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
        ReviewIssues.Select( finding );
        return;

        bool CurrentTarget() => ReferenceEquals( queue, CurrentProofingQueue ) && !PdfFocused &&
            State.ActiveSide == BookSide.Revision && State.ActivePath == finding.Path;
    }
}
