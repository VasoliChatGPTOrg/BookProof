namespace Vipl.BookProof.Proofing;

/// <summary>The findings of one proofing run with what the run could not check; it closes with the chosen finding.</summary>
public sealed class ProofingResultsDialog( string scope, ProofingSettings settings, IReadOnlyList<ProofingDiagnostic> diagnostics,
    ProofingProviders? providers, string spellingDirectory )
    : FindingNavigationDialog<ProofingDiagnostic>( ProofingText.RibbonCheck, scope, Summary( settings, diagnostics.Count, providers, spellingDirectory ),
        [ .. diagnostics.Select( Row ) ] )
{
    public static ViewChoice<ProofingDiagnostic> Row( ProofingDiagnostic diagnostic ) =>
        new( diagnostic, ControlsText.Format( ProofingText.OcrEvidenceAt, diagnostic.Path, diagnostic.Range.Offset, KindCaption( diagnostic ), diagnostic.Evidence ) );

    /// <summary>What kind of finding it is: the OCR artifact it names, or grammar, spelling or typography.</summary>
    public static string KindCaption( ProofingDiagnostic diagnostic ) => diagnostic.OcrArtifact is { } artifact ? OcrFindingsDialog.ArtifactLabel( artifact ) : diagnostic.Category switch
    {
        ProofingDiagnosticKind.Grammar => ProofingText.RibbonGrammar,
        ProofingDiagnosticKind.Spelling => ProofingText.RibbonSpelling,
        _ => ProofingText.TypographyGroup
    };

    private static string Summary( ProofingSettings settings, int count, ProofingProviders? providers, string spellingDirectory )
    {
        var lines = new List<string> { ControlsText.Format( ProofingText.ProofingRunCount, count ) };
        if ( providers?.SpellingUnsupported is { Count: > 0 } spellingUnsupported )
        {
            lines.Add( ControlsText.Format( ProofingText.SpellingProofingUnavailable, Languages( spellingUnsupported ), spellingDirectory ) );
        }
        if ( providers?.GrammarUnsupported is { Count: > 0 } grammarUnsupported )
        {
            lines.Add( ControlsText.Format( ProofingText.GrammarProofingUnavailable, Languages( grammarUnsupported ) ) );
        }
        if ( settings is { CheckOcr: true, OcrProvider: OcrProofingProvider.Disabled } )
        {
            lines.Add( ProofingText.OcrProofingProviderUnavailable );
        }
        return string.Join( "\n", lines );
    }

    private static string Languages( IEnumerable<string> tags ) =>
        string.Join( ", ", tags.Select( tag => tag.Length == 0 ? ControlsText.NotSpecified : tag ) );
}
