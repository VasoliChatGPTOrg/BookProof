namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterProofingCorrections()
    {
        ProofingCorrectionCommands commands = new( ProofingTools, UiText.Lookup );
        commands.Register( _commandRouter,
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
    }
}
