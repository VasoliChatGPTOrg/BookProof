namespace Vipl.BookProof.App.Dialogs.Tables;

internal sealed class CaptionDialog : StudioDialog
{
    internal CaptionDialog( CaptionTarget target )
    {
        Title = target.Kind == HtmlTags.Figure ? UiText.EditFigureCaption : UiText.EditTableCaption;
        Classes.Add( StudioClasses.RibbonNotice );
        SizeToContent = SizeToContent.WidthAndHeight;
        var text = TextField( "CaptionText", target.Text, UiText.TableCaption );
        Content = ScrollingForm( [ DialogTitle( Title ) ], PrimaryButton( ControlsText.Apply, () => text.Text ?? "" ), text );
    }
}
