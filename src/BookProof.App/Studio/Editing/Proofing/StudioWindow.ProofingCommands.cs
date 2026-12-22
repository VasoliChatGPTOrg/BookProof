namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly ProofingScopeCommands _proofingScopes = new();

    private ProofingSettingsWorkflow ProofingEditors => field ??= new( new ProofingSettingsHost( this ) );

    private void RegisterProofingCommands()
    {
        SessionViews.Add( StopLiveProofing, QueueLiveProofing );
        Activity.WaitWhenSettled( () => LiveProofingTask );
        ContentRefreshing += UpdateProofingFilterContext;
        ContentControlsChanged += UpdateProofingCounter;
        ProofingSettingsCommands settings = new( () => ActiveProofing, () => FileWriteInProgress, InlineFormattingUnavailable, UiText.Lookup );
        settings.Register( _commandRouter, ProofingEditors.Editors, ClearLiveResults );
        ProofingTools.Register( _commandRouter, ReviewIssues.ShowAsync, ReviewIssues.MoveAsync, ReviewIssues.RevealSelectedAsync, ReviewIssues.RefreshFilters );
        ProofingCorrectionCommands corrections = new( ProofingTools, UiText.Lookup );
        corrections.Register( _commandRouter,
            new(
                () => _sourceEdits.RunAsync( ReviewIssues.Replacements.ReplaceAsync ),
                () => _sourceEdits.RunAsync( ReviewIssues.Replacements.ReplaceMatchingAsync ),
                () => _sourceEdits.RunAsync( ReviewIssues.Replacements.ReplaceListedAsync ),
                ReviewIssues.IgnoreOnce,
                ReviewIssues.IgnoreMatchingAsync,
                ProofingEditors.EditExclusionAsync,
                () => ReviewIssues.Refusal( FindingAction.Correct ),
                () => ReviewIssues.Refusal( FindingAction.Ignore ),
                ReviewIssues.PaneRefusal,
                InlineFormattingUnavailable,
                () => ReviewIssues.Rows.Unresolved.Any( finding => finding.Suggestion is not null ) ) );
        ProofingScanCommands scans = new( () => ActiveProofing, () => _proofingScopes.Current( State ), InlineFormattingUnavailable, ContentEditingUnavailable, UiText.Lookup );
        scans.Register( _commandRouter,
            command => _sourceEdits.RunAsync( work => ReviewIssues.CheckAsync( command, work ) ),
            () => _sourceEdits.RunAsync( ReviewIssues.ReviewOcrAsync ),
            () => _sourceEdits.RunAsync( ReviewIssues.CleanUpLigaturesAsync ),
            ReviewIssues.FindMixedScriptsAsync,
            ReviewIssues.FindRepeatedPassagesAsync );
    }
}
