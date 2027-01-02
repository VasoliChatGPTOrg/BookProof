namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private ProofingSession? ActiveProofing => SessionParticipants?.Find<ProofingSession>();

    private ProofingCommands ProofingTools => field ??= new( () => ActiveProofing, () => CustomTabs.Workspace?.Id,
        () => CurrentProofingQueue is not null, ReviewIssues.HasSelection, UiText.Lookup );

    private readonly TextBlock _proofingCounter = Text( "", StudioClasses.Muted );

    private ProofingQueue? CurrentProofingQueue => ReviewIssues.Queue;

    private ProofingReview ReviewIssues => field ??= new( new ProofingReviewHost( this ), _proofingScopes, Findings, _runtime.SpellingDictionaries );

    private sealed class ProofingReviewHost( StudioWindow window ) : FeatureHost( window ), IProofingReviewHost
    {
        public EditingSession? Current => Window._closed ? null : Window.Session;

        public ProofingSession? Participant => Window.ActiveProofing;

        public string? WorkspaceId => Window.CustomTabs.Workspace?.Id;

        public FindingTarget Target => new( State.ActiveSide, PdfFocused );

        public bool Known( ProofingDiagnostic finding ) => State.ProjectDictionary.Any( term => term.Accepts( finding ) ) ||
            Window._runtime.PersonalDictionary.Current.Any( term => term.Accepts( finding ) );

        public ProofingRange CaptureSelection()
        {
            var selection = Window.Selections.Capture();
            return new( selection.Range.Anchor, selection.Range.Active, () => Window.ContentEdits.IsCurrent( selection ) );
        }

        public ( string Path, string Text )[] ReadRevision( Book book, string? path = null ) => Window.Selections.ReadRevision( book, path );

        public Task RevealAsync( ProofingQueue queue, ProofingDiagnostic finding ) => Window.RevealProofingIssueAsync( queue, finding );

        public Task RevealAsync( DocumentLocation location )
        {
            if ( Window.Selections.UsesCode )
            {
                State.ViewFor( location.Side, location.Path ).Editor = EditorView.Code;
            }
            return Window.OpenExplorerLocationAsync( location );
        }
    }

    private void UpdateProofingFilterContext() => ActiveProofing?.EnterWorkspace( CustomTabs.Workspace?.Id );

    private void UpdateProofingCounter()
    {
        var list = ReviewIssues.Rows;
        var count = list.Unresolved.Length;
        _proofingCounter.Text = UiText.Format( ReviewText.ChangeIndexTotal, list.Position, count );
        Describe( _proofingCounter, _proofingCounter.Text );
        UpdateLiveProofingStatus( count );
        var active = ReviewIssues.Active;
        var chosen = active is null ? null : ReviewIssues.Replacement( active );
        // The panel keeps the findings of the last check in sight after an edit; the counter and the commands use current ones alone.
        var table = ReviewIssues.Table;
        _proofingIssuesPanel?.Show( table.Rows,
            active,
            chosen,
            UiText.Format( ReviewText.ChangeIndexTotal, table.Position, table.Unresolved.Length ),
            ReviewIssues.Filters.Search ?? "",
            CurrentProofingQueue?.Request.Label,
            table.Rows.Any( row => row.Stale ) );
        _status.ShowIssues( count );
    }

    /// <summary>Forgets the proofing queue and withdraws its registry result.</summary>
    private void ClearProofingQueue()
    {
        ActiveProofing?.SelectFinding( null );
        ReviewIssues.Results.Clear( Session );
    }

    private async Task RevealProofingIssueAsync( ProofingQueue queue, ProofingDiagnostic finding )
    {
        if ( !queue.SameVersion( CurrentProofingQueue ) )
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
                Views.CodeInUse( State, source ) is not { } editor )
                return;
            editor.TextArea.Focus();
            new SourceSelection( finding.Range.Offset, end ).Restore( editor );
            SetContentSelection( source, new( source.Draft, finding.Range.Offset, end ) );
            Linked.RevealCodeCaret( BookSide.Revision, editor );
        }
        ReviewIssues.Select( finding );
        return;

        bool CurrentTarget() => queue.SameVersion( CurrentProofingQueue ) && !PdfFocused &&
            State.ActiveSide == BookSide.Revision && State.ActivePath == finding.Path;
    }
}
