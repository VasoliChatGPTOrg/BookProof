namespace Vipl.BookProof.Reading;

public sealed record ReadingActions( Func<Task> ToggleJustification, Func<DocumentLocation, Task> Open, Action<BookSide, bool> ScrollToBoundary,
    Func<BookSide, int, bool> ScrollScreen, Action<string> Report, Action ToggleClean );

/// <summary>Navigate the active book's spine. A delayed open must not scroll a later document or a replacement session.</summary>
public sealed class ReadingNavigationCommands( Func<EditingSession?> current, Func<string, string> text )
{
    private const string First = "read-first";
    private const string Last = "read-last";
    private const string ScreenBack = "read-previous-screen";
    private const string ScreenForward = "read-next-screen";
    private const string Previous = "read-previous-chapter";
    private const string Next = "read-next-chapter";
    public const string Clean = "reading-clean";
    public const string Justify = "reading-justify";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Clean, nameof( ReadingText.RibbonCleanScreen ), "fit-width" ),
        ( First, "ReadFirst", "first" ),
        ( Last, "ReadLast", "last" ),
        ( ScreenBack, "ReadPreviousScreen", "chevron-up" ),
        ( ScreenForward, "ReadNextScreen", "chevron-down" ),
        ( Previous, "ReadPreviousChapter", "previous" ),
        ( Next, "ReadNextChapter", "next" ),
        ( Justify, "Justify", "justify" )
    ];

    public void Register<T>( CommandRegistry<T> router, ReadingActions actions ) where T : ICommandDeclaration
    {
        router.Register( Clean, actions.ToggleClean );
        router.Register( Justify, actions.ToggleJustification );
        router.Register( First, () => BoundaryAsync( actions, true ), Unavailable );
        router.Register( Last, () => BoundaryAsync( actions, false ), Unavailable );
        router.Register( Previous, () => AdjacentAsync( actions, - 1 ), Unavailable );
        router.Register( Next, () => AdjacentAsync( actions, 1 ), Unavailable );
        router.Register( ScreenBack, () => Scroll( actions, - 1 ), Unavailable );
        router.Register( ScreenForward, () => Scroll( actions, 1 ), Unavailable );
    }

    private string? Unavailable() => current() is not { } session ? text( "WorkspaceNotIncluded" )
        : session.BookFor( session.Workspace.ActiveSide )?.Documents.Count is > 0 ? null : text( "OpenARevisionEPUBFirst" );

    private async Task BoundaryAsync( ReadingActions actions, bool start )
    {
        var session = current()!;
        var state = session.Workspace;
        var side = state.ActiveSide;
        var book = session.BookFor( side )!;
        var document = start ? book.Documents[ 0 ] : book.Documents[ ^ 1 ];
        await actions.Open( new( side, document.Path ) );
        if ( ReferenceEquals( current(), session ) && ReferenceEquals( session.BookFor( side ), book ) && state.ActiveSide == side && state.ActivePath == document.Path )
        {
            actions.ScrollToBoundary( side, start );
        }
    }

    private Task AdjacentAsync( ReadingActions actions, int direction )
    {
        var session = current()!;
        var state = session.Workspace;
        var side = state.ActiveSide;
        var documents = session.BookFor( side )!.Documents;
        var reading = state.ReadingResources.GetValueOrDefault( side ) ?? state.ActivePath;
        var index = documents.Select( document => document.Path ).ToList().IndexOf( reading ?? "" ) + direction;
        if ( index >= 0 && index < documents.Count )
            return actions.Open( new( side, documents[ index ].Path ) );
        actions.Report( direction < 0 ? text( "ReadAtFirstChapter" ) : text( "ReadAtLastChapter" ) );
        return Task.CompletedTask;
    }

    private void Scroll( ReadingActions actions, int direction )
    {
        if ( !actions.ScrollScreen( current()!.Workspace.ActiveSide, direction ) )
        {
            actions.Report( text( "ReadOpenDesignFirst" ) );
        }
    }
}
