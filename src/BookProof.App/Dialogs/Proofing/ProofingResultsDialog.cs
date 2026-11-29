namespace BookProof.App.Dialogs.Proofing;

internal sealed class ProofingResultsDialog : FindingNavigationDialog<DocumentLocation>
{
    internal ProofingResultsDialog( string scope, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> diagnostics )
        : base( UiText.RibbonCheck, scope, Summary( settings, diagnostics.Count ), diagnostics.Select( Row ).ToArray() )
    {
    }

    private static ViewChoice<DocumentLocation> Row( ProofingDiagnostic diagnostic )
    {
        var location = new DocumentLocation( BookSide.Revision, diagnostic.Path )
        {
            SourceOffset = diagnostic.Range.Offset
        };
        var type = diagnostic.OcrArtifact is { } artifact ? OcrFindingsDialog.ArtifactLabel( artifact ) : UiText.TypographyGroup;
        return new( location, UiText.Format( UiText.OcrEvidenceAt, diagnostic.Path, diagnostic.Range.Offset, type, diagnostic.Evidence ) );
    }

    private static string Summary( ProofingSettings settings, int count )
    {
        var lines = new List<string> { UiText.Format( UiText.ProofingRunCount, count ) };
        if ( settings.CheckSpelling )
        {
            lines.Add( UiText.SpellingProofingUnavailable );
        }
        if ( settings.CheckGrammar )
        {
            lines.Add( UiText.GrammarProofingUnavailable );
        }
        if ( settings.CheckOcr && settings.OcrProvider == OcrProofingProvider.Disabled )
        {
            lines.Add( UiText.OcrProofingProviderUnavailable );
        }
        return string.Join( "\n", lines );
    }
}
