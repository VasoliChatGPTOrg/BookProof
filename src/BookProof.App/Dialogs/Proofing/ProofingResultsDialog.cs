namespace BookProof.App.Dialogs.Proofing;

internal sealed class ProofingResultsDialog : FindingNavigationDialog<ProofingDiagnostic>
{
    internal ProofingResultsDialog( string scope, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> diagnostics,
        IReadOnlyCollection<string>? grammarUnsupported )
        : base( UiText.RibbonCheck, scope, Summary( settings, diagnostics.Count, grammarUnsupported ), diagnostics.Select( Row ).ToArray() )
    {
    }

    internal static ViewChoice<ProofingDiagnostic> Row( ProofingDiagnostic diagnostic )
    {
        var type = diagnostic.OcrArtifact is { } artifact ? OcrFindingsDialog.ArtifactLabel( artifact ) : diagnostic.Category switch
        {
            ProofingDiagnosticKind.Grammar => UiText.RibbonGrammar,
            _ => UiText.TypographyGroup
        };
        return new( diagnostic, UiText.Format( UiText.OcrEvidenceAt, diagnostic.Path, diagnostic.Range.Offset, type, diagnostic.Evidence ) );
    }

    private static string Summary( ProofingSettings settings, int count, IReadOnlyCollection<string>? grammarUnsupported )
    {
        var lines = new List<string> { UiText.Format( UiText.ProofingRunCount, count ) };
        if ( settings.CheckSpelling )
        {
            lines.Add( UiText.SpellingProofingUnavailable );
        }
        if ( grammarUnsupported is { Count: > 0 } )
        {
            var languages = string.Join( ", ", grammarUnsupported.Select( tag => tag.Length == 0 ? UiText.NotSpecified : tag ) );
            lines.Add( UiText.Format( UiText.GrammarProofingUnavailable, languages ) );
        }
        if ( settings.CheckOcr && settings.OcrProvider == OcrProofingProvider.Disabled )
        {
            lines.Add( UiText.OcrProofingProviderUnavailable );
        }
        return string.Join( "\n", lines );
    }
}
