namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string CleanReadingCommand = "reading-clean";

    private CleanReadingView CleanView => field ??= new( this,
        () => new( Shell, Ribbon, _status.Root, DocumentTabs, DocumentHost ),
        () => EditorMaximized,
        ToggleEditorMaximized,
        ( clean, message ) =>
        {
            ShowCommandToggle( CleanReadingCommand, clean );
            GlobalStatus.Text = message;
        } );

    internal bool CleanReading => CleanView.Active;

    internal bool CleanRibbonRevealed => CleanView.RibbonRevealed;

    private void RegisterCleanReading()
    {
        _commandRouter.Register( CleanReadingCommand, () => CleanView.Show( !CleanReading ) );
        CleanView.Attach();
    }
}
