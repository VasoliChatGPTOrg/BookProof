namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterAttributeCommands() => _commandRouter.Register( "element-attributes", new SourceAttributeEditor( SourceHost ).EditAsync, ContentEditingUnavailable );
}
