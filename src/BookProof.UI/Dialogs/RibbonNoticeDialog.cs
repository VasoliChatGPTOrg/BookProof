using static Vipl.BookProof.UI.Dialogs.DialogForms;

namespace Vipl.BookProof.UI.Dialogs;

/// <summary>A read-only command notice with a named close action and native Escape dismissal.</summary>
public sealed class RibbonNoticeDialog : DialogView
{
    public RibbonNoticeDialog( string title, string message, Control? detail = null )
    {
        CanResize = true;
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        Classes.Add( StudioClasses.RibbonNotice );
        var close = Forms.PrimaryButton( ControlsText.CloseDialog, () => null );
        close.IsCancel = true;
        Control[] heading = detail is null ? [ DialogTitle( title ), WrappedText( message ) ] : [ DialogTitle( title ), WrappedText( message ), detail ];
        Content = ChoiceForm( heading, null, close );
    }
}
