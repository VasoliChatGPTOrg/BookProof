namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingResultsDialog : FindingNavigationDialog<ProofingDiagnostic>
{
    internal ProofingResultsDialog( string scope, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> diagnostics,
        ProofingProviders? providers, string spellingDirectory )
        : base( UiText.RibbonCheck, scope, Summary( settings, diagnostics.Count, providers, spellingDirectory ), diagnostics.Select( Row ).ToArray() )
    {
    }

    internal static ViewChoice<ProofingDiagnostic> Row( ProofingDiagnostic diagnostic ) =>
        new( diagnostic, UiText.Format( UiText.OcrEvidenceAt, diagnostic.Path, diagnostic.Range.Offset, KindCaption( diagnostic ), diagnostic.Evidence ) );

    /// <summary>What kind of finding it is: the OCR artifact it names, or grammar, spelling or typography.</summary>
    internal static string KindCaption( ProofingDiagnostic diagnostic ) => diagnostic.OcrArtifact is { } artifact ? OcrFindingsDialog.ArtifactLabel( artifact ) : diagnostic.Category switch
    {
        ProofingDiagnosticKind.Grammar => UiText.RibbonGrammar,
        ProofingDiagnosticKind.Spelling => UiText.RibbonSpelling,
        _ => UiText.TypographyGroup
    };

    private static string Summary( ProofingSettings settings, int count, ProofingProviders? providers, string spellingDirectory )
    {
        var lines = new List<string> { UiText.Format( UiText.ProofingRunCount, count ) };
        if ( providers?.SpellingUnsupported is { Count: > 0 } spellingUnsupported )
        {
            lines.Add( UiText.Format( UiText.SpellingProofingUnavailable, Languages( spellingUnsupported ), spellingDirectory ) );
        }
        if ( providers?.GrammarUnsupported is { Count: > 0 } grammarUnsupported )
        {
            lines.Add( UiText.Format( UiText.GrammarProofingUnavailable, Languages( grammarUnsupported ) ) );
        }
        if ( settings.CheckOcr && settings.OcrProvider == OcrProofingProvider.Disabled )
        {
            lines.Add( UiText.OcrProofingProviderUnavailable );
        }
        return string.Join( "\n", lines );
    }

    private static string Languages( IEnumerable<string> tags ) =>
        string.Join( ", ", tags.Select( tag => tag.Length == 0 ? UiText.NotSpecified : tag ) );
}
