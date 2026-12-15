namespace Vipl.BookProof.RichContent;

/// <summary>Chooses a heading, figure, table or anchor of the book as the target of a link around the selected text.</summary>
public sealed class CrossReferenceDialog : DialogView
{
    public CrossReferenceDialog( IReadOnlyList<CrossReferenceTarget> targets )
    {
        Title = RichContentText.RibbonCrossReference;
        Classes.Add( StudioClasses.RenameStyleDialog );
        SizeToContent = SizeToContent.Height;
        var options = targets.Select( target => new DialogOption<string>( target.Href, ControlsText.Format( RichContentText.CrossReferenceTargetRow, target.Label, target.Href ) ) ).ToArray();
        var choice = Forms.ChoiceField( "CrossReferenceTarget", options, targets is [ var first, .. ] ? first.Href : "", RichContentText.CrossReferenceTarget );
        var insert = Forms.Register( "CrossReferenceInsert", Forms.PrimaryButton( RichContentText.InsertCrossReference, () => ( choice.SelectedItem as DialogOption<string> )?.Value ) );
        insert.IsEnabled = options.Length > 0;
        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( options.Length > 0 ? RichContentText.CrossReferenceHelp : RichContentText.NoCrossReferenceTargets ) ], insert, choice );
    }
}
