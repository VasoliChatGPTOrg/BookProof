using Xunit;

namespace Vipl.BookProof.Projects.Tests;

// #438 ("Re-anchor after reflow/document edits with ambiguous resolution") and #437 ("semantic positions … with quote/context fallback, …
// explicit ambiguous/stale anchors"), for the scenario of #428 that corrects a book without losing its notes. A highlight on a word that stands
// several times jumped to another one after a line was added before it, a corrected letter lost the note, and a deleted word moved its note to
// the next place with the same word.
public sealed partial class ProjectSuite
{
    private const string MarkedChapter = "a.xhtml";

    /// <summary>A chapter with a note on its second "duty" and a bookmark at the caret before it.</summary>
    private static async Task<EditingSession> MarkedSession()
    {
        var book = await ChapterBook( ( MarkedChapter, "<p>The duty of all is one.</p><p>My duty is another thing, and duty has a name.</p>" ), ( "b.xhtml", "<p>End</p>" ) );
        EditingSession session = new( new ReviewProject
        {
            After = book
        } );
        var source = book.GetDocumentSource( MarkedChapter );
        var start = source.IndexOf( "duty is another", StringComparison.Ordinal );
        session.ChangeAnnotations( [], [ ReadingAnnotations.Create( AnnotationKind.Note, "blue", BookSide.Revision, MarkedChapter, source, start, start + 4, "Compare", null ) ] );
        session.Workspace.Bookmarks.Add( new( "caret", BookSide.Revision, MarkedChapter, start, 0, "Duty", source.Substring( start, 32 ) ) );
        return session;
    }

    private static string MarkedSource( EditingSession session ) =>
        session.FindBuffer( BookSide.Revision, MarkedChapter )?.Draft ?? session.Project.After!.GetDocumentSource( MarkedChapter );

    /// <summary>The words from the note's place on; null when the note says that they are gone.</summary>
    private static string? NoteLeadsTo( EditingSession session, int shown = 15 )
    {
        var source = MarkedSource( session );
        var place = ReadingAnnotations.Resolve( session.Workspace.Annotations[ 0 ], source );
        return place.State == BookmarkState.Missing ? null : source.Substring( place.Offset, place.Length + shown - 4 );
    }

    [ Fact( DisplayName = "A note on a repeated word and a bookmark stay at their words while text is typed before them, corrected in them and undone" ) ]
    public async Task MarksStayOnCorrectedWords()
    {
        var session = await MarkedSession();
        var buffer = session.Open( BookSide.Revision, MarkedChapter );
        var original = buffer.Draft;

        // Thirty characters bring the first "duty" of the paragraph nearer to the recorded place than the marked one.
        session.UpdateDraft( buffer, original.Replace( "<p>My", "<p>Whatever else may be said, my", StringComparison.Ordinal ) );
        Assert.Equal( "duty is another", NoteLeadsTo( session ) );

        session.UpdateDraft( buffer, buffer.Draft.Replace( "duty is another", "duties is another", StringComparison.Ordinal ) );
        Assert.Equal( "duties is another", NoteLeadsTo( session ) );
        Assert.Equal( ( "duty", "Compare" ), ( session.Workspace.Annotations[ 0 ].Excerpt, session.Workspace.Annotations[ 0 ].Note ) );
        Assert.Equal( buffer.Draft.IndexOf( "duties", StringComparison.Ordinal ), BookmarkPlace.Resolve( session.Workspace.Bookmarks[ 0 ], buffer.Draft ).Offset );

        await session.ApplyDraftsAsync( TestContext.Current.CancellationToken );
        Assert.Equal( "duties is another", NoteLeadsTo( session ) );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Equal( ( original, "duty is another" ), ( MarkedSource( session ), NoteLeadsTo( session ) ) );
        Assert.Null( session.Workspace.Annotations[ 0 ].Current );
        await session.RedoAsync( TestContext.Current.CancellationToken );
        Assert.Equal( "duties is another", NoteLeadsTo( session ) );
    }

    [ Fact( DisplayName = "A note whose word was deleted says so instead of moving to the same word elsewhere, and Undo brings it back" ) ]
    public async Task DeletedWordsLoseTheirNote()
    {
        var session = await MarkedSession();
        var buffer = session.Open( BookSide.Revision, MarkedChapter );
        foreach ( var left in new[] { "dut", "du", "d", "" } )
        {
            session.UpdateDraft( buffer, buffer.Draft.Replace( "<p>My " + left + ( left.Length < 3 ? "dut"[ left.Length ] : 'y' ), "<p>My " + left, StringComparison.Ordinal ) );
        }

        Assert.Contains( "<p>My  is another", buffer.Draft, StringComparison.Ordinal );
        Assert.Null( NoteLeadsTo( session ) );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "The duty", "Then the duty", StringComparison.Ordinal ) );
        Assert.Null( NoteLeadsTo( session ) );

        var restored = WorkspaceState.Restore( session.Workspace, null, session.Project.After, false );
        Assert.Equal( BookmarkState.Missing, ReadingAnnotations.Resolve( restored.Annotations[ 0 ], buffer.Draft ).State );

        while ( buffer.CanUndo )
        {
            session.UndoDraft( buffer );
        }

        Assert.Equal( "duty is another", NoteLeadsTo( session ) );
    }

    [ Fact( DisplayName = "Marks in a chapter that is not open follow a command that edits it, its Undo and its Redo" ) ]
    public async Task MarksFollowCommandsInClosedChapters()
    {
        var session = await MarkedSession();
        await session.EditRevisionAsync( async ( book, ct ) => await book.ReplaceDocumentSourceAsync( MarkedChapter,
            book.GetDocumentSource( MarkedChapter ).Replace( "<p>My duty", "<p>Whatever else may be said, my dutty", StringComparison.Ordinal ), ct ),
            "stale",
            TestContext.Current.CancellationToken );
        Assert.Empty( session.Buffers );
        Assert.Equal( "dutty is another", NoteLeadsTo( session ) );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Equal( "duty is another", NoteLeadsTo( session ) );
        await session.RedoAsync( TestContext.Current.CancellationToken );
        Assert.Equal( "dutty is another", NoteLeadsTo( session ) );
    }
}
