namespace Vipl.BookProof.App.Dialogs;

/// <summary>A read-only command notice with a named close action and native Escape dismissal.</summary>
internal sealed class RibbonNoticeDialog : StudioDialog
{
    internal RibbonNoticeDialog( string title, string message, Control? detail = null )
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        Classes.Add( "studio-ribbon-notice" );
        var close = PrimaryButton( UiText.CloseDialog, () => null );
        close.IsCancel = true;
        Control[] heading = detail is null ? [ DialogTitle( title ), StudioControls.WrappedText( message ) ] : [ DialogTitle( title ), StudioControls.WrappedText( message ), detail ];
        Content = ChoiceForm( heading, null, close );
    }
}
