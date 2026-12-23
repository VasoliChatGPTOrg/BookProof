namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private CleanReadingView CleanView => field ??= new( this,
        () => new( Shell, Ribbon, _status.Root, DocumentTabs, DocumentHost ),
        () => CleanReadingBar.Create( CommandTitle, ( id, label, icon, checkable ) => IconCommand( id, label, icon, checkable: checkable ) ),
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
