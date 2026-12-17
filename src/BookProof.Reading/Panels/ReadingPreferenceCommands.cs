using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.Reading;

/// <summary>Use the current preferences for every gallery choice and reflow only after accepting a change.</summary>
public sealed class ReadingPreferenceCommands( ReadingPreferenceStore store, Func<Task> reflow )
{
    public const string Settings = "reading-settings";

    public static ImmutableArray<( string Id, ReadingScheme Scheme )> Schemes { get; } =
    [
        ( "reading-book", ReadingScheme.Book ), ( "reading-light", ReadingScheme.Light ),
        ( "reading-sepia", ReadingScheme.Sepia ), ( "reading-dark", ReadingScheme.Dark )
    ];

    public void Register<T>( CommandRegistry<T> router, Func<ReadingPreferences, Task<ReadingPreferences?>> prompt ) where T : ICommandDeclaration
    {
        foreach ( var ( id, scheme ) in Schemes )
        {
            router.Register( id, () => ChooseAsync( store.Current with
            {
                Scheme = scheme
            } ) );
        }
        router.Register( Settings,
            async () =>
        {
            if ( await prompt( store.Current ) is { } choice )
            {
                await ChooseAsync( choice );
            }
        } );
    }

    public Task ChooseAsync( ReadingPreferences reading )
    {
        store.Choose( reading );
        return reflow();
    }
}
