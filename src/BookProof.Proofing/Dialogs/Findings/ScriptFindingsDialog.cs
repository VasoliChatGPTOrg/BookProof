namespace Vipl.BookProof.Proofing;

/// <summary>The words that mix alphabets in the checked scope; it closes with the range of the chosen one.</summary>
public sealed class ScriptFindingsDialog( IReadOnlyList<ScriptFinding> findings, string scope )
    : FindingNavigationDialog<SourceTextRange>( ProofingText.RibbonMixedAlphabets,
        scope,
        findings.Count == 0 ? ProofingText.NoMixedScriptsFound : ProofingText.MixedScriptSuggestionsHelp,
        [ .. findings.Select( finding => new ViewChoice<SourceTextRange>( finding.Range,
            ControlsText.Format( ProofingText.ScriptFinding, finding.Word, finding.Scripts, finding.Suggestion ?? ProofingText.ScriptNoSuggestion, finding.Range.Offset ) ) ) ] );
