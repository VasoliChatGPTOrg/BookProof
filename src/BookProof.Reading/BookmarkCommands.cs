using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Reading;

/// <summary>Resolve the current view on every invocation, including requests from the palette.</summary>
public sealed class BookmarkCommands( Func<BookmarkSession?> current, Func<BookBookmark?> selected, Func<bool> hasPosition, Func<string, string> text )
{
    private readonly ReadingAvailability<BookmarkSession> _availability = new( current, text );

    public const string Add = "bookmark-add";
    public const string Remove = "bookmark-remove";
    public const string Go = "bookmark-go";
    public const string Rename = "bookmark-rename";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Add, "RibbonAddBookmark", "plus" ),
        ( Remove, "RibbonRemoveBookmark", "trash" ),
        ( Go, "RibbonGoToBookmark", "next" ),
        ( Rename, "RenameBookmark", "edit" )
    ];

    public ImmutableArray<string> Register<T>( CommandRegistry<T> router, Action add, Action remove, Func<Task> go, Func<Task> rename )
        where T : ICommandDeclaration => router.RegisterGroup( () =>
    {
        router.Register( Add, add, SourceUnavailable );
        router.Register( Remove, remove, SelectionUnavailable );
        router.Register( Go, go, SelectionUnavailable );
        router.Register( Rename, rename, SelectionUnavailable );
    } );

    private string? SourceUnavailable() => _availability.Require( _ => hasPosition(), "OpenATextResourceToAddABookmark" );

    private string? SelectionUnavailable() => _availability.Require( view => selected() is { } mark && view.Owns( mark ), "SelectABookmark" );
}
