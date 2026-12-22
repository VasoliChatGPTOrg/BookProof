namespace Vipl.BookProof.SourceEditing;

/// <summary>Document language targets the revision root. An element needs the current Code caret or a matching Design paragraph.</summary>
public sealed class SourceLanguageCommands( Func<SourceEditingSession?> current, Func<bool> pdfFocused,
    Func<bool> usesCode, Func<ParagraphSelection?> paragraph, Func<string?> detectionSelectionUnavailable, Func<string, string> text )
{
    public const string Menu = "language";
    public const string Element = "element-language";
    public const string Document = "document-language";
    public const string Detect = "detect-language";
    public const string Inventory = "book-languages";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Selection { get; } = [
        ( Element, "SetSelectedXHTMLElementLanguage", "typography" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Detection { get; } = [
        ( Detect, "RibbonDetectLanguage", "globe" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Root { get; } = [
        ( Document, "SetCurrentHTMLDocumentLanguage", "typography" )
    ];

    public void Register<T>( CommandRegistry<T> router, Action menu, Func<bool, Task> edit, Func<Task> detect, Func<Task> inventory ) where T : ICommandDeclaration
    {
        router.Register( Menu, menu, () => Unavailable( true ) );
        router.Register( Document, () => edit( true ), () => Unavailable( true ) );
        router.Register( Element, () => edit( false ), () => Unavailable( false ) );
        router.Register( Detect, detect, DetectionUnavailable );
        router.RegisterContentGroup( () => router.Register( Inventory, inventory,
            () => current()?.Editing is { Project.After: not null } ? null : text( "OpenARevisionEPUBFirst" ) ) );
    }

    private string? DetectionUnavailable()
    {
        if ( current()?.Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        return session.Project.After is { IsEpub: true } ? detectionSelectionUnavailable() : text( "OpenARevisionEPUBFirst" );
    }

    private string? Unavailable( bool document )
    {
        if ( current()?.Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        if ( pdfFocused() || session.Project.After is not { IsEpub: true } || !SourceEditingSession.RevisionXhtml( session ) )
            return text( "SelectAWritableRevisionXHTMLResourceFirst" );
        var path = session.Workspace.ActivePath;
        var buffer = session.FindBuffer( BookSide.Revision, path );
        if ( buffer?.Error is not null )
            return text( "FixTheActiveXHTMLDraftBeforeChangingItsLanguage" );
        try
        {
            session.Project.Profile.ValidateConfiguration();
        }
        catch ( InvalidDataException ex )
        {
            return ex.Message;
        }
        if ( document || usesCode() )
            return null;
        return paragraph() is { Side: BookSide.Revision } selection && selection.Path == path && selection.Revision == buffer?.Revision
            ? null : text( "SelectARevisionParagraphInDesignOrPlaceThe" );
    }
}
