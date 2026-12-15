using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Dialogs.Images;

internal sealed class ImageAlignmentDialog : StudioDialog
{
    internal ImageAlignmentDialog()
    {
        Title = UiText.RibbonImageAlignment;
        Name = "StudioImageAlignmentDialog";
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var placement = ChoiceField( "ImageAlignment", [ new( "left", UiText.AlignLeft ), new( "center", UiText.AlignCenter ),
            new( "right", UiText.AlignRight ) ], "center", FormattingText.Alignment );
        Content = ScrollingForm( [ DialogTitle( Title ) ], PrimaryButton( ControlsText.Apply, () => ( placement.SelectedItem as DialogOption<string> )?.Value ), placement );
    }
}
