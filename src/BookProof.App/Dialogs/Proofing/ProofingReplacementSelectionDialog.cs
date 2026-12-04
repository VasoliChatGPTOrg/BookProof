namespace Vipl.BookProof.App.Dialogs.Proofing;

internal sealed class ProofingReplacementSelectionDialog : StudioDialog
{
    internal ProofingReplacementSelectionDialog( string scope, IReadOnlyList<ProofingDiagnostic> findings, string? title = null )
    {
        Title = title ?? UiText.RibbonReplaceAllMatchingFindings;
        Classes.Add( "studio-presentation-dialog" );
        var choices = findings.Select( finding => new ViewChoice<ProofingDiagnostic>( finding,
            UiText.Format( UiText.ProofingReplaceConfirmation, finding.Path, finding.Range.Offset, finding.Suggestion!.Before, finding.Suggestion.After ) ) ).ToArray();
        var list = Register( "ProofingReplacementChoices", new ListBox
        {
            Classes = { "studio-style-usage-uses" },
            ItemsSource = choices,
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle
        }, UiText.ChooseTextOccurrences );
        var apply = PrimaryButton( UiText.Apply, () => list.SelectedItems!.OfType<ViewChoice<ProofingDiagnostic>>().Select( row => row.Value ).ToArray() );
        list.SelectionChanged += ( _, _ ) => apply.IsEnabled = list.SelectedItems?.Count > 0;
        list.SelectAll();
        apply.IsEnabled = choices.Length > 0;
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( scope ),
            StudioControls.Text( UiText.Format( UiText.TypographyProposedCount, choices.Length ) ) ], apply, list );
    }
}
