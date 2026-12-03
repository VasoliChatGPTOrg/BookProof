namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed class ScriptFindingsDialog : FindingNavigationDialog<SourceTextRange>
{
    internal ScriptFindingsDialog( IReadOnlyList<ScriptFinding> findings, string scope )
        : base( UiText.RibbonMixedAlphabets,
            scope,
            findings.Count == 0 ? UiText.NoMixedScriptsFound : UiText.MixedScriptSuggestionsHelp,
            findings.Select( finding => new ViewChoice<SourceTextRange>( finding.Range,
                UiText.Format( UiText.ScriptFinding, finding.Word, finding.Scripts, finding.Suggestion ?? UiText.ScriptNoSuggestion, finding.Range.Offset ) ) ).ToArray() )
    {
    }
}
