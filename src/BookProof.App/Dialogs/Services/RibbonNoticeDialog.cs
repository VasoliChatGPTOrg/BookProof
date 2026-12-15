namespace Vipl.BookProof.App.Dialogs;

/// <summary>A read-only command notice with a named close action and native Escape dismissal.</summary>
internal sealed class RibbonNoticeDialog : StudioDialog
{
    internal RibbonNoticeDialog( string title, string message, Control? detail = null )
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        Classes.Add( StudioClasses.RibbonNotice );
        var close = PrimaryButton( ControlsText.CloseDialog, () => null );
        close.IsCancel = true;
        Control[] heading = detail is null ? [ DialogTitle( title ), WrappedText( message ) ] : [ DialogTitle( title ), WrappedText( message ), detail ];
        Content = ChoiceForm( heading, null, close );
    }
}
