namespace Vipl.BookProof.WorkspaceModel;

public enum ProofingRuleKind
{
    OcrLineWrap, OcrLookalike, OcrRepetition, PresentationLigature
}

public sealed record ProofingRuleSetting( ProofingRuleKind Rule, string? Language )
{
    internal static List<ProofingRuleSetting> Restore( IEnumerable<ProofingRuleSetting>? stored ) =>
        stored?.Where( item => Enum.IsDefined( item.Rule ) &&
            ( item.Language is null || LanguageTag.NormalizeOrNull( item.Language ) is not null ) ).Distinct().ToList() ?? [];
}
