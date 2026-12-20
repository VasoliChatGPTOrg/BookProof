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

    private sealed class ProofingReplacementHost( StudioWindow window ) : IProofingReplacementHost
    {
        public EditingSession? Current => window._closed ? null : window.Session;

        public ProofingQueue? Queue => window.CurrentProofingQueue;

        public ProofingDiagnostic? Active => window.ActiveProofingIssue;

        public bool Ready => window.ProofingCorrectionPaneUnavailable() is null;

        public bool Refused( string command ) => window.CommandRefused( command );

        public string? Replacement( ProofingDiagnostic finding ) => window.ChosenProofingReplacement( finding );

        public ImmutableArray<ProofingDiagnostic> Visible() => window.ReviewIssues.Rows.Unresolved;

        public Task<T> ShowAsync<T>( DialogView dialog ) => DialogViewWindow.ShowAsync<T>( window, dialog );

        public void Report( string text ) => window.GlobalStatus.Text = text;

        public void Publish( FindingsRun run, ProofingScope scope, ProofingQueue previous, ProofingDiagnostic[] findings,
            IEnumerable<( ProofingDiagnostic Diagnostic, FindingResolution Resolution )> resolved ) =>
            window.ProofingChecks.Publish( run, scope, previous.Settings, findings, providers: previous.Providers, resolved: resolved );

        public Task RefreshAsync() => window.RefreshAfterDraftEditAsync();
    }
}
