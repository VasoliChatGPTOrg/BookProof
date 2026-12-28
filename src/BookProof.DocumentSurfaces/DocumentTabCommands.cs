namespace Vipl.BookProof.DocumentSurfaces;

public sealed class DocumentTabCommands( Func<DocumentSurfacesSession?> current, Func<int> count, Func<bool> pdfFocused, Func<string, string> text )
{
    private const string Previous = "previous-document-tab";
    private const string Next = "next-document-tab";
    private const string Left = "move-tab-left";
    private const string Right = "move-tab-right";
    public const string Close = "close-document";
    private const string Pin = "pin-document-tab";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Navigation { get; } = [
        ( Previous, "PreviousDocumentTab", "previous" ),
        ( Next, "NextDocumentTab", "next" ),
        ( Left, "MoveCurrentDocumentTabLeft", "previous" ),
        ( Right, "MoveCurrentDocumentTabRight", "next" ),
        ( Close, "CloseCurrentDocumentTab", "close" )
    ];

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Pinning { get; } = [
        ( Pin, "PinTab", "pin" )
    ];

    public static ( ConsoleKey Key, bool Shift ) Shortcut( string id ) => id switch
    {
        Previous or Left => ( ConsoleKey.PageUp, id == Left ),
        Next or Right => ( ConsoleKey.PageDown, id == Right ),
        Close => ( ConsoleKey.W, false ),
        _ => throw new ArgumentOutOfRangeException( nameof( id ) )
    };

    public Func<Action?> BookDismissal { private get; init; } = () => null;

    private DocumentLocation? Active => pdfFocused() ? null : current()?.Active;

    public void Register<T>( CommandRegistry<T> router, Func<int, Task> adjacent, Func<DocumentLocation, int, Task> move,
        Func<DocumentLocation, Task> close, Func<DocumentLocation, Task> pin ) where T : ICommandDeclaration
    {
        router.RegisterGroup( () =>
        {
            router.Register( Previous, () => adjacent( - 1 ), SwitchUnavailable );
            router.Register( Next, () => adjacent( 1 ), SwitchUnavailable );
            router.Register( Left, () => OnActive( tab => move( tab, - 1 ) ), () => MoveUnavailable( - 1 ) );
            router.Register( Right, () => OnActive( tab => move( tab, 1 ) ), () => MoveUnavailable( 1 ) );
            router.Register( Close, CloseTab, () => Active is null && BookDismissal() is null ? text( "SelectAnOpenBookDocumentToClose" ) : null );
            router.Register( Pin, () => OnActive( pin ), () => Active is null ? text( "SelectAnOpenBookDocumentToReorder" ) : null );
        } );
        return;

        Task CloseTab()
        {
            if ( Active is { } tab )
                return close( tab );
            if ( BookDismissal() is { } dismiss )
            {
                dismiss();
            }
            return Task.CompletedTask;
        }

        Task OnActive( Func<DocumentLocation, Task> action ) => Active is { } tab ? action( tab ) : Task.CompletedTask;
    }

    private string? SwitchUnavailable() => current()?.IsOpen != true ? text( "WorkspaceNotIncluded" ) :
        count() > 1 ? null : text( "OpenAnotherDocumentToSwitchTabs" );

    private string? MoveUnavailable( int direction )
    {
        if ( Active is not { } tab )
            return text( "SelectAnOpenBookDocumentToReorder" );
        return current()?.CanMove( tab, direction ) == true ? null : text( "MoveOnlyBetweenUnpinnedTabs" );
    }
}
