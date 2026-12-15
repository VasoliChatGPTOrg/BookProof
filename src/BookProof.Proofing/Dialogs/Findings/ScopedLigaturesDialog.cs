namespace Vipl.BookProof.Proofing;

public sealed class ScopedLigaturesDialog : DialogView
{
    private sealed record Occurrence( string Path, SourceCleanupChange Change );

    public ScopedLigaturesDialog( string scope, IReadOnlyDictionary<string, SourceCleanupPreview> previews )
    {
        Title = ProofingText.RibbonCleanUpLigaturesInScope;
        Classes.Add( StudioClasses.PresentationDialog );
        var findings = previews.SelectMany( file => file.Value.Changes.Select( change => new ViewChoice<Occurrence>( new( file.Key, change ),
            ControlsText.Format( ControlsText.TwoPartDetail, file.Key, ControlsText.Format( ControlsText.CleanupChangeRow, change.Start, change.Description, change.Before, change.After ) ) ) ) ).ToArray();
        var choices = new ListBox
        {
            ItemsSource = findings,
            MaxHeight = StudioLayout.Number( "TypographyDialog.RulesHeight" ),
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle
        };
        Describe( choices, ControlsText.ChooseTextOccurrences );
        choices.SelectAll();
        var apply = Forms.PrimaryButton( ControlsText.Apply, Selected );
        apply.IsEnabled = findings.Length > 0;
        choices.SelectionChanged += ( _, _ ) => apply.IsEnabled = choices.SelectedItems!.Count > 0;
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( scope ),
            Text( ControlsText.Format( ControlsText.TypographyProposedCount, findings.Length ) ) ], apply, choices );
        return;

        SourceFileTransformation[] Selected() =>
        [
            .. choices.SelectedItems!.OfType<ViewChoice<Occurrence>>()
                .GroupBy( row => row.Value.Path, StringComparer.Ordinal )
                .Select( group =>
                {
                    var preview = previews[ group.Key ].SelectChanges( group.Select( row => row.Value.Change.Start ).ToHashSet() );
                    return new SourceFileTransformation( group.Key, preview.Before, preview.After, [ preview ] );
                } )
        ];
    }
}
