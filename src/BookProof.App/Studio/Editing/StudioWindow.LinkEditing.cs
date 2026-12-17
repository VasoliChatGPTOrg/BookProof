namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditLinkAsync() => RunRichContentAsync( LinkCommands.Link, edit => edit.EditLinkAsync() );

    private Task InsertCrossReferenceAsync() => RunRichContentAsync( LinkCommands.CrossReference, edit => edit.InsertCrossReferenceAsync() );

    private void RegisterLinkCommands()
    {
        LinkCommands links = new( ContentEditingUnavailable );
        links.Register( _commandRouter, EditLinkAsync, InsertCrossReferenceAsync );
    }
}
