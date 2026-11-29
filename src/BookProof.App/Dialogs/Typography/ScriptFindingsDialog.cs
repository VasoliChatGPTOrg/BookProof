namespace BookProof.App.Dialogs.Typography;

internal sealed class ScriptFindingsDialog : StudioDialog
{
    internal ScriptFindingsDialog( IReadOnlyList<ScriptFinding> findings, string scope )
    {
        Title = UiText.RibbonMixedAlphabets;
        Classes.Add( "studio-style-usage-dialog" );
        var list = new ListBox
        {
            Classes = { "studio-style-usage-uses" },
            ItemsSource = findings.Select( finding => new ViewChoice<ScriptFinding>( finding,
                UiText.Format( UiText.ScriptFinding, finding.Word, finding.Scripts, finding.Suggestion ?? UiText.ScriptNoSuggestion, finding.Range.Offset ) ) ).ToArray(),
            SelectedIndex = findings.Count > 0 ? 0 : - 1
        };
        StudioControls.Describe( list, UiText.StyleUsageLocations );
        var navigate = PrimaryButton( UiText.StyleUsageGoTo, () => ( list.SelectedItem as ViewChoice<ScriptFinding> )?.Value.Range );
        navigate.IsEnabled = list.SelectedIndex >= 0;
        list.SelectionChanged += ( _, _ ) => navigate.IsEnabled = list.SelectedIndex >= 0;
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( scope ),
            StudioControls.WrappedText( findings.Count == 0 ? UiText.NoMixedScriptsFound : UiText.MixedScriptSuggestionsHelp ) ], navigate, list );
    }
}
