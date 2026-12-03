namespace Vipl.BookProof.Core;

public enum ProofingRuleKind
{
    OcrLineWrap, OcrLookalike, OcrRepetition, PresentationLigature
}

public sealed record ProofingRuleSetting( ProofingRuleKind Rule, string? Language )
{
    public bool Blocks( ProofingDiagnostic finding ) => Rule == RuleOf( finding ) &&
        ( Language is null || string.Equals( Language, finding.Language, StringComparison.OrdinalIgnoreCase ) );

    private static ProofingRuleKind? RuleOf( ProofingDiagnostic finding ) => finding.OcrArtifact switch
    {
        OcrArtifact.LineWrap => ProofingRuleKind.OcrLineWrap,
        OcrArtifact.MixedScript => ProofingRuleKind.OcrLookalike,
        OcrArtifact.Repetition => ProofingRuleKind.OcrRepetition,
        _ => finding.Category == ProofingDiagnosticKind.Typography ? ProofingRuleKind.PresentationLigature : null
    };

    internal static List<ProofingRuleSetting> Restore( IEnumerable<ProofingRuleSetting>? stored ) =>
        stored?.Where( item => item is not null && Enum.IsDefined( item.Rule ) &&
            ( item.Language is null || LanguageTag.NormalizeOrNull( item.Language ) is not null ) ).Distinct().ToList() ?? [];
}
