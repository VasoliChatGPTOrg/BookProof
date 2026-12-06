namespace Vipl.BookProof.App.Dialogs.Source;

/// <summary>Chooses a heading, figure, table or anchor of the book as the target of a link around the selected text.</summary>
internal sealed class CrossReferenceDialog : StudioDialog
{
    internal CrossReferenceDialog( IReadOnlyList<CrossReferenceTarget> targets )
    {
        Title = UiText.RibbonCrossReference;
        Classes.Add( "studio-rename-style-dialog" );
        SizeToContent = SizeToContent.Height;
        var options = targets.Select( target => new DialogOption<string>( target.Href, UiText.Format( UiText.CrossReferenceTargetRow, target.Label, target.Href ) ) ).ToArray();
        var choice = ChoiceField( "CrossReferenceTarget", options, targets is [ var first, .. ] ? first.Href : "", UiText.CrossReferenceTarget );
        var insert = Register( "CrossReferenceInsert", PrimaryButton( UiText.InsertCrossReference, () => ( choice.SelectedItem as DialogOption<string> )?.Value ) );
        insert.IsEnabled = options.Length > 0;
        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( options.Length > 0 ? UiText.CrossReferenceHelp : UiText.NoCrossReferenceTargets ) ], insert, choice );
    }
}
