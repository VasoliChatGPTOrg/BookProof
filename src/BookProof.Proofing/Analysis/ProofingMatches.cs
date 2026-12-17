namespace Vipl.BookProof.Proofing;

/// <summary>Interprets stored dictionary, rule and ignore settings for the current diagnostic.</summary>
public static class ProofingMatches
{
    public static bool Matches( this ProofingIgnoreRule rule, ProofingDiagnostic finding ) =>
        rule.Artifact == finding.OcrArtifact && ( rule.Artifact is not null || rule.Kind == finding.Category ) && string.Equals( rule.Text, finding.MatchText, StringComparison.OrdinalIgnoreCase ) &&
        string.Equals( rule.Language, finding.Language, StringComparison.OrdinalIgnoreCase ) &&
        ( rule.Scope == ProofingScopeKind.Book || string.Equals( rule.Path, finding.Path, StringComparison.Ordinal ) ) &&
        ( rule.Scope != ProofingScopeKind.Selection || rule.Start is { } start && rule.End is { } end &&
            finding.Range.Offset >= start && finding.Range.Offset <= end - finding.Range.Length );

    public static bool Accepts( this ProofingTerm term, ProofingDiagnostic finding ) => ( finding.OcrArtifact == OcrArtifact.MixedScript || finding.Category == ProofingDiagnosticKind.Spelling ) &&
        string.Equals( term.Language, finding.Language, StringComparison.OrdinalIgnoreCase ) &&
        string.Equals( term.Text, finding.MatchText, StringComparison.OrdinalIgnoreCase );

    public static bool Blocks( this ProofingRuleSetting setting, ProofingDiagnostic finding ) => setting.Rule == RuleOf( finding ) &&
        ( setting.Language is null || string.Equals( setting.Language, finding.Language, StringComparison.OrdinalIgnoreCase ) );

    private static ProofingRuleKind? RuleOf( ProofingDiagnostic finding ) => finding.OcrArtifact switch
    {
        OcrArtifact.LineWrap => ProofingRuleKind.OcrLineWrap,
        OcrArtifact.MixedScript => ProofingRuleKind.OcrLookalike,
        OcrArtifact.Repetition => ProofingRuleKind.OcrRepetition,
        _ => finding.Category == ProofingDiagnosticKind.Typography ? ProofingRuleKind.PresentationLigature : null
    };
}
