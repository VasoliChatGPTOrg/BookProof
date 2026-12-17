namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    // #650 and #439. Sharing the write path must keep ink and annotations independently undoable.
    private Task ReadingMarkHistory() => Test( "Reading marks preserve redo on equal writes and reject stale lists even when their contents match",
        async () =>
    {
        const string path = "a.xhtml";
        const string text = "Chapter";
        var note = ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", BookSide.Revision, path, text, 0, text.Length, null, null );
        var stroke = ReadingInk.Create( InkTool.Pen, "#123456", 2, BookSide.Revision, path, text, 0, text.Length, [ new InkPoint( 0.5, 0.5 ) ], null );
        EditingSession empty = new();
        empty.ChangeAnnotations( empty.Workspace.Annotations, [ note ] );
        empty.ChangeInk( empty.Workspace.Ink, [ stroke ] );
        Check( !empty.CanUndo && empty.Workspace.Annotations.Single() == note && empty.Workspace.Ink.Single() == stroke );

        var session = new EditingSession( new ReviewProject
        {
            After = await ChapterBook( ( path, "<p>Chapter</p>" ) )
        } );
        session.ChangeAnnotations( session.Workspace.Annotations, [ note ] );
        session.ChangeInk( session.Workspace.Ink, [ stroke ] );
        Check( Throws<BookOperationRefusedException>( () => session.ChangeInk( [ stroke ], [ stroke ] ) ) );
        await session.UndoAsync();
        Check( session.Workspace.Ink.IsEmpty && session.Workspace.Annotations.Single() == note );
        var version = session.ChangeVersion;
        session.ChangeAnnotations( session.Workspace.Annotations, [ note ] );
        Check( Throws<BookOperationRefusedException>( () => session.ChangeAnnotations( [ note ], [ note ] ) ) );
        Check( session.ChangeVersion == version && session.CanRedo );
        await session.RedoAsync();
        Check( session.Workspace.Ink.Single() == stroke && session.Workspace.Annotations.Single() == note );
    } );
}
