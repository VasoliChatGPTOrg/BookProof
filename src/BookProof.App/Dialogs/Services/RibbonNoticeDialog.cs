namespace Vipl.BookProof.App.Dialogs;

/// <summary>A read-only command notice with a named close action and native Escape dismissal.</summary>
internal sealed class RibbonNoticeDialog : StudioDialog
{
    internal RibbonNoticeDialog( string title, string message, Control? detail = null )
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        Classes.Add( "studio-ribbon-notice" );
        var close = PrimaryButton( UiText.Close, () => null );
        close.IsCancel = true;
        var panel = new StackPanel
        {
            Classes = { "studio-dialog-panel" },
            Children = { DialogTitle( title ), StudioControls.WrappedText( message ) }
        };
        if ( detail is not null )
        {
            panel.Children.Add( detail );
        }
        panel.Children.Add( close );
        Content = panel;
    }
}
