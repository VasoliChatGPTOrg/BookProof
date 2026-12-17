namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterSourcePages()
    {
        SourcePageCommands commands = new( () => _closed ? null : Session, () => Reader.ReadingPlace()?.Offset,
            request => Dialogs.SourcePageAsync( this, request ), ( location, current ) => OpenExplorerLocationAsync( location, current ),
            message => GlobalStatus.Text = message );
        commands.Register( _commandRouter, BookViewUnavailable );
    }
}
