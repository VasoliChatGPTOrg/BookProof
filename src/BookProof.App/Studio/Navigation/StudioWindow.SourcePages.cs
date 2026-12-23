namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterSourcePages()
    {
        SourcePageCommands commands = new( () => _closed ? null : Session,
            Positions.PlaceRead,
            request => Dialogs.SourcePageAsync( this, request ),
            ( location, current ) => Places.GoAsync( location, current ),
            message => GlobalStatus.Text = message );
        commands.Register( _commandRouter, BookViewUnavailable );
    }
}
