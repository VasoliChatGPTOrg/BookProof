using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private async Task IgnoreMatchingProofingIssuesAsync()
    {
        if ( CommandRefused( ProofingCorrectionCommands.IgnoreAll ) || CurrentProofingQueue is not { } queue ||
            _activeProofingIssue is not { MatchText: { } text } issue )
            return;
        var request = queue.Request;
        var range = request.Selection?.Range;
        int? start = range is { } selected ? Math.Min( selected.Anchor, selected.Active ) : null;
        int? end = range is { } selection ? Math.Max( selection.Anchor, selection.Active ) : null;
        var rule = new ProofingIgnoreRule( issue.OcrArtifact, text, issue.Language, request.Kind,
            request.Kind == ProofingScopeKind.Book ? null : issue.Path, start, end, issue.Kind );
        var message = UiText.Format( UiText.ProofingIgnoreAllConfirmation, text, issue.Language ?? ControlsText.NotSpecified, request.Label );
        var dialog = new DialogViewWindow( new ConfirmationDialog( "StudioIgnoreMatchingProofingIssues", StudioClasses.ConfirmChangesDialog, UiText.RibbonIgnoreAll,
            message, ( UiText.RibbonIgnoreAll, ConfirmationChoice.Discard ) ) );
        if ( await dialog.ShowDialog<ConfirmationChoice>( this ) != ConfirmationChoice.Discard )
            return;
        if ( !ReferenceEquals( queue, CurrentProofingQueue ) || _activeProofingIssue != issue )
        {
            GlobalStatus.Text = ProofingText.ProofingQueueRequiresCheck;
            return;
        }
        State.ProofingIgnoreRules.Add( rule );
        request.Session.Touch();
        var open = queue.Open;
        var remaining = FilterByIgnoreRules( open );
        ResolveProofingFindings( queue, open.Where( finding => !remaining.Contains( finding ) ), FindingResolution.Ignored, request with
        {
            Version = request.Session.ChangeVersion
        } );
        _activeProofingIssue = null;
        GlobalStatus.Text = UiText.ProofingIgnoreRuleSaved;
        UpdateContentCommands();
    }

    private ImmutableArray<ProofingDiagnostic> FilterByIgnoreRules( IEnumerable<ProofingDiagnostic> findings ) =>
        [ .. findings.Where( finding => !State.ProofingIgnoreRules.Any( rule => rule.Matches( finding ) ) ) ];
}
