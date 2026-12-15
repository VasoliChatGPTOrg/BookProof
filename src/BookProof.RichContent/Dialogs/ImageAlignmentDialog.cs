namespace Vipl.BookProof.RichContent;

public sealed class ImageAlignmentDialog : DialogView
{
    public ImageAlignmentDialog()
    {
        Title = RichContentText.RibbonImageAlignment;
        Name = "StudioImageAlignmentDialog";
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var placement = Forms.ChoiceField( "ImageAlignment", [ new( "left", ControlsText.AlignLeft ), new( "center", ControlsText.AlignCenter ),
            new( "right", ControlsText.AlignRight ) ], "center", ControlsText.Alignment );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], Forms.PrimaryButton( ControlsText.Apply, () => ( placement.SelectedItem as DialogOption<string> )?.Value ), placement );
    }
}
