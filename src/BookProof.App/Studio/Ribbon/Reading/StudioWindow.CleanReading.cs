namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private CleanReadingView CleanView => field ??= new( this,
        () => new( Shell, Ribbon, _status.Root, DocumentTabs, DocumentHost ),
        () => Buttons.Keep( () => CleanReadingBar.Create( CommandTitle, ( id, label, icon, checkable ) => IconCommand( id, label, icon, checkable: checkable ) ) ),
        () => EditorMaximized,
        ToggleEditorMaximized,
        StartCommand,
        ( clean, message ) =>
        {
            ShowCommandToggle( ReadingNavigationCommands.Clean, clean );
            if ( clean )
            {
                // The buttons of the bar are made for the first clean screen, after the last update of the commands.
                UpdateHistoryCommands();
                UpdateContentCommands();
                ShowActiveInkTool();
                ReadingControls.ShowReadingToggles();
            }
            else
            {
                CleanContents.Close();
            }

            GlobalStatus.Text = message;
        } );

    internal bool CleanReading => CleanView.Active;

    internal bool CleanRibbonRevealed => CleanView.RibbonRevealed;
}
