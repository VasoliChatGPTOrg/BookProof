namespace Vipl.BookProof.Proofing;

public sealed class ProofingReplacementSelectionDialog : DialogView
{
    public ProofingReplacementSelectionDialog( string scope, IReadOnlyList<ProofingDiagnostic> findings, string? title = null )
    {
        Title = title ?? ProofingText.RibbonReplaceAllMatchingFindings;
        Classes.Add( StudioClasses.PresentationDialog );
        var choices = findings.Select( finding => new ViewChoice<ProofingDiagnostic>( finding,
            ControlsText.Format( ProofingText.ProofingReplaceConfirmation, finding.Path, finding.Range.Offset, finding.Suggestion!.Before, finding.Suggestion.After ) ) ).ToArray();
        var list = Forms.Register( "ProofingReplacementChoices", new ListBox
        {
            ItemsSource = choices,
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle
        }, ControlsText.ChooseTextOccurrences );
        var apply = Forms.PrimaryButton( ControlsText.Apply, () => list.SelectedItems!.OfType<ViewChoice<ProofingDiagnostic>>().Select( row => row.Value ).ToArray() );
        list.SelectionChanged += ( _, _ ) => apply.IsEnabled = list.SelectedItems?.Count > 0;
        list.SelectAll();
        apply.IsEnabled = choices.Length > 0;
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( scope ),
            Text( ControlsText.Format( ControlsText.TypographyProposedCount, choices.Length ) ) ], apply, list );
    }
}
