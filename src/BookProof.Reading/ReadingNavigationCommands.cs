namespace Vipl.BookProof.Reading;

/// <summary>What became of a turn to the next or the previous screen: it was shown, the text ends on this one, or no reading view is open.</summary>
public enum ScreenTurn
{
    Turned, AtEnd, NotReading
}

public sealed record ReadingActions( Func<Task> ToggleJustification,
    Func<Task> TogglePageBreaks,
    Func<string?> PageBreaksUnavailable,
    Func<DocumentLocation, Task> Open,
    Action<BookSide, bool> ScrollToBoundary,
    Func<BookSide, int, ScreenTurn> TurnScreen,
    Action<string> Report,
    Action ToggleClean )
{
    /// <summary>Goes to a chapter that the reader asked for. A host that remembers where the reader has been records it, other than the turn of a page.</summary>
    public Func<DocumentLocation, Task> Go { get; init; } = Open;
}

/// <summary>Navigate the active book's spine. A delayed open must not scroll a later document or a replacement session.</summary>
public sealed class ReadingNavigationCommands( Func<EditingSession?> current, Func<string, string> text )
{
    private const string First = "read-first";
    private const string Last = "read-last";
    public const string ScreenBack = "read-previous-screen";
    public const string ScreenForward = "read-next-screen";
    private const string Previous = "read-previous-chapter";
    private const string Next = "read-next-chapter";
    public const string Clean = "reading-clean";
    public const string Justify = "reading-justify";
    public const string BreakAtPages = "reading-break-at-pages";

    public static ImmutableArray<( string Id, string TitleKey, string Icon )> Definitions { get; } = [
        ( Clean, nameof( ReadingText.RibbonCleanScreen ), "fit-width" ),
        ( First, "ReadFirst", "first" ),
        ( Last, "ReadLast", "last" ),
        ( ScreenBack, "ReadPreviousScreen", "chevron-up" ),
        ( ScreenForward, "ReadNextScreen", "chevron-down" ),
        ( Previous, "ReadPreviousChapter", "previous" ),
        ( Next, "ReadNextChapter", "next" ),
        ( Justify, "Justify", "justify" ),
        ( BreakAtPages, nameof( ReadingText.ReadingBreakAtPages ), "page-break" )
    ];

    public void Register<T>( CommandRegistry<T> router, ReadingActions actions ) where T : ICommandDeclaration
    {
        router.Register( Clean, actions.ToggleClean );
        router.Register( Justify, actions.ToggleJustification );
        router.Register( BreakAtPages, actions.TogglePageBreaks, actions.PageBreaksUnavailable );
        router.Register( First, () => BoundaryAsync( actions, true ), Unavailable );
        router.Register( Last, () => BoundaryAsync( actions, false ), Unavailable );
        router.Register( Previous, () => AdjacentAsync( actions, - 1 ), Unavailable );
        router.Register( Next, () => AdjacentAsync( actions, 1 ), Unavailable );
        router.Register( ScreenBack, () => TurnAsync( actions, - 1 ), Unavailable );
        router.Register( ScreenForward, () => TurnAsync( actions, 1 ), Unavailable );
    }

    private string? Unavailable() => current() is not { } session ? text( "WorkspaceNotIncluded" )
        : session.BookFor( session.Workspace.ActiveSide )?.Documents.Count is > 0 ? null : text( "OpenARevisionEPUBFirst" );

    private Task BoundaryAsync( ReadingActions actions, bool start )
    {
        var session = current()!;
        var documents = session.BookFor( session.Workspace.ActiveSide )!.Documents;
        return OpenAsync( actions, actions.Go, start ? documents[ 0 ] : documents[ ^ 1 ], start );
    }

    /// <summary>Opens a chapter at its beginning or at its end.</summary>
    private async Task OpenAsync( ReadingActions actions, Func<DocumentLocation, Task> open, ContentDocument document, bool start )
    {
        var session = current()!;
        var state = session.Workspace;
        var side = state.ActiveSide;
        var book = session.BookFor( side )!;
        await open( new( side, document.Path ) );
        if ( ReferenceEquals( current(), session ) && ReferenceEquals( session.BookFor( side ), book ) && state.ActiveSide == side && state.ActivePath == document.Path )
        {
            actions.ScrollToBoundary( side, start );
        }
    }

    private Task AdjacentAsync( ReadingActions actions, int direction, bool turning = false )
    {
        var session = current()!;
        var state = session.Workspace;
        var side = state.ActiveSide;
        var book = session.BookFor( side )!;
        var reading = state.ReadingResources.GetValueOrDefault( side ) ?? state.ActivePath;
        var index = book.Documents.Select( document => document.Path ).ToList().IndexOf( reading ?? "" ) + direction;

        // The last screen of the whole book can begin with an earlier chapter than its last one.
        if ( index >= 0 && index < book.Documents.Count && !( turning && state.ScopeFor( side, book ) == BookViewScope.EntireEpub ) )
            return turning ? OpenAsync( actions, actions.Open, book.Documents[ index ], direction > 0 ) : actions.Go( new( side, book.Documents[ index ].Path ) );
        actions.Report( direction < 0 ? text( "ReadAtFirstChapter" ) : text( "ReadAtLastChapter" ) );
        return Task.CompletedTask;
    }

    /// <summary>Turns to the next screen, which after the last one of a chapter is the beginning of the next chapter, or back in the same way.</summary>
    private Task TurnAsync( ReadingActions actions, int direction )
    {
        switch ( actions.TurnScreen( current()!.Workspace.ActiveSide, direction ) )
        {
            case ScreenTurn.AtEnd:
                return AdjacentAsync( actions, direction, turning: true );
            case ScreenTurn.NotReading:
                actions.Report( text( "ReadOpenDesignFirst" ) );
                return Task.CompletedTask;
            case ScreenTurn.Turned:
            default:
                return Task.CompletedTask;
        }
    }
}
