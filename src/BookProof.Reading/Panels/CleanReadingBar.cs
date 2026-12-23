using Vipl.BookProof.DocumentSurfaces;

namespace Vipl.BookProof.Reading;

/// <summary>
/// The commands that a reader needs while only the book shows (#439): the contents (#414), turning the screens (#434), the marks, a note, the drawing tools, Undo and the way back. The
/// bar stands back in the corner of the page until the pointer or the focus is on it. A finger cannot hover, and it reaches for the lines under such a bar, so for
/// touch the bar has rows of its own under the page, in the place of the status bar.
/// </summary>
public static class CleanReadingBar
{
    public static Control Create( Func<string, string> title, Func<string, string, string, bool, Button> command )
    {
        WrapPanel tools = new();
        Border bar = new()
        {
            Classes = { StudioClasses.CleanReadingBar },
            Child = tools
        };
        tools.Children.AddRange( [
            Tool( "book-contents", "tree", false ),
            Tool( ReadingNavigationCommands.ScreenBack, "chevron-up", false ),
            Tool( ReadingNavigationCommands.ScreenForward, "chevron-down", false ),
            Tool( AnnotationDisplayCommands.Show, "eye", true ),
            Tool( AnnotationCommands.Note, "comment", false ),
            .. InkCommands.Definitions.Select( tool => Tool( tool.Id, tool.Icon, true ) ),
            Tool( "undo", "undo", false ),
            command( ReadingNavigationCommands.Clean, ReadingText.CleanReadingLeave, "close", false )
        ] );
        Describe( bar, ReadingText.CleanReadingTools );
        return bar;

        Button Tool( string id, string icon, bool checkable ) => command( id, title( id ), icon, checkable );
    }
}
