namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal StackPanel HistoryPanel => _names.Find<StackPanel>( "StudioHistoryPanel" )!;

    private void RegisterHistoryCommands() => _commandRouter.Register( "history", ShowHistoryAsync,
        () => Session.Project.After is null ? ControlsText.OpenARevisionEPUBFirst : null );

    private async Task ShowHistoryAsync()
    {
        if ( CommandRefused( "history" ) )
            return;
        var session = Session;
        var version = session.ChangeVersion;
        var buffer = ActiveDraftBuffer;
        var choice = await Dialogs.HistoryAsync( this, session.CaptureHistory( buffer ) );
        if ( choice is null )
            return;
        if ( _closed || !ReferenceEquals( Session, session ) || session.ChangeVersion != version || !ReferenceEquals( ActiveDraftBuffer, buffer ) )
        {
            GlobalStatus.Text = UiText.HistoryContextChanged;
            return;
        }
        await UndoOrRedoAsync( choice == HistoryDirection.Redo );
    }
}
