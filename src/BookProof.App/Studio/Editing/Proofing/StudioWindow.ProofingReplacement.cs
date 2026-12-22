namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterProofingCorrections()
    {
        ProofingCorrectionCommands commands = new( ProofingTools, UiText.Lookup );
        commands.Register( _commandRouter,
            new(
                () => _sourceEdits.RunAsync( ReplacementActions.ReplaceAsync ),
                () => _sourceEdits.RunAsync( ReplacementActions.ReplaceMatchingAsync ),
                () => _sourceEdits.RunAsync( ReplacementActions.ReplaceListedAsync ),
                ReviewIssues.IgnoreOnce,
                ReviewIssues.IgnoreMatchingAsync,
                EditProofingExclusionAsync,
                () => ProofingActionUnavailable( FindingAction.Correct ),
                () => ProofingActionUnavailable( FindingAction.Ignore ),
                ProofingCorrectionPaneUnavailable,
                InlineFormattingUnavailable,
                () => ReviewIssues.Rows.Unresolved.Any( finding => finding.Suggestion is not null ) ) );
    }

    private string? ChosenProofingReplacement( ProofingDiagnostic finding ) => ActiveProofing?.Replacement( finding );

    private void ChooseProofingReplacement( string replacement )
    {
        if ( ActiveProofingIssue is { } finding && ActiveProofing?.Choose( finding, replacement ) == true )
        {
            UpdateContentCommands();
        }
    }

    private ProofingReplacements ReplacementActions => field ??= new( new ProofingReplacementHost( this ), Findings );

    private sealed class ProofingReplacementHost( StudioWindow window ) : FeatureHost( window ), IProofingReplacementHost
    {
        public EditingSession? Current => Window._closed ? null : Window.Session;

        public ProofingQueue? Queue => Window.CurrentProofingQueue;

        public ProofingDiagnostic? Active => Window.ActiveProofingIssue;

        public bool Ready => Window.ProofingCorrectionPaneUnavailable() is null;

        public string? Replacement( ProofingDiagnostic finding ) => Window.ChosenProofingReplacement( finding );

        public ImmutableArray<ProofingDiagnostic> Visible() => Window.ReviewIssues.Rows.Unresolved;

        public void Publish( FindingsRun run, ProofingScope scope, ProofingQueue previous, ProofingDiagnostic[] findings,
            IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )> resolved ) =>
            Window.ProofingChecks.Publish( run, scope, previous.Settings, findings, providers: previous.Providers, resolved: resolved );

        public Task RefreshAsync() => Window.RefreshAfterDraftEditAsync();
    }
}
