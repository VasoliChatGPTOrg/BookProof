namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal StackPanel HistoryPanel => _names.Find<StackPanel>( "StudioHistoryPanel" )!;

    private void RegisterHistoryCommands()
    {
        HistoryCommand history = new( () => _closed ? null : Session, () => ActiveDraftBuffer,
            overview => Dialogs.HistoryAsync( this, overview ), UndoOrRedoAsync, message => GlobalStatus.Text = message );
        history.Register( _commandRouter );
    }
}
