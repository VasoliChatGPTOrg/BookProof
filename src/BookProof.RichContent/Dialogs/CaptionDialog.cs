namespace Vipl.BookProof.RichContent;

public sealed class CaptionDialog : DialogView
{
    public CaptionDialog( CaptionTarget target )
    {
        Title = target.Kind == HtmlTags.Figure ? RichContentText.EditFigureCaption : RichContentText.EditTableCaption;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var text = Forms.TextField( "CaptionText", target.Text, RichContentText.TableCaption );
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], Forms.PrimaryButton( ControlsText.Apply, () => text.Text ?? "" ), text );
    }
}
