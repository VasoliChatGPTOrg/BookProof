using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.Reading;

/// <summary>Use the current preferences for every gallery choice and reflow only after accepting a change.</summary>
internal sealed class ReadingPreferenceCommands( ReadingPreferenceStore store ) : IPresentationCommands
{
    public const string Settings = "reading-settings";

    public static ImmutableArray<( string Id, ReadingScheme Scheme )> Schemes { get; } =
    [
        ( "reading-book", ReadingScheme.Book ), ( "reading-light", ReadingScheme.Light ),
        ( "reading-sepia", ReadingScheme.Sepia ), ( "reading-dark", ReadingScheme.Dark )
    ];

    public void Register<T>( CommandRegistry<T> router, PresentationHost host ) where T : ICommandDeclaration
    {
        foreach ( var ( id, scheme ) in Schemes )
        {
            router.Register( id, () => store.ChooseAsync( store.Current with
            {
                Scheme = scheme
            }, host.Reflow ) );
        }
        router.Register( Settings,
            async () =>
        {
            if ( await host.Prompt( store.Current, host.Current() ) is { } choice )
            {
                await store.ChooseAsync( choice, host.Reflow );
            }
        } );
    }
}
