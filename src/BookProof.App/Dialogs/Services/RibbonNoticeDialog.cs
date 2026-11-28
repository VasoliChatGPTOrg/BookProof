namespace BookProof.App.Dialogs;

/// <summary>A read-only command notice with a named close action and native Escape dismissal.</summary>
internal sealed class RibbonNoticeDialog : StudioDialog
{
    internal RibbonNoticeDialog( string title, string message )
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        Classes.Add( "studio-ribbon-notice" );
        var close = PrimaryButton( UiText.Close, () => null );
        close.IsCancel = true;
        Content = new StackPanel
        {
            Classes = { "studio-dialog-panel" },
            Children = { DialogTitle( title ), StudioControls.WrappedText( message ), close }
        };
    }
}
