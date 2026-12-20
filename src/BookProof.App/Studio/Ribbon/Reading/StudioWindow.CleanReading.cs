namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private CleanReadingView CleanView => field ??= new( this,
        () => new( Shell, Ribbon, _status.Root, DocumentTabs, DocumentHost ),
        () => EditorMaximized,
        ToggleEditorMaximized,
        ( clean, message ) =>
        {
            ShowCommandToggle( ReadingNavigationCommands.Clean, clean );
            GlobalStatus.Text = message;
        } );

    internal bool CleanReading => CleanView.Active;

    internal bool CleanRibbonRevealed => CleanView.RibbonRevealed;
}
