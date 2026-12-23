using Vipl.BookProof.Core;
using Vipl.BookProof.WorkspaceModel;
using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

// #463: "Reorder/split/merge/rename/reparent …; all relevant workspaces reflect changes". Undo of a rename left the open documents, the
// pins and the reader's marks on the path that was gone.
public sealed partial class EpubNavigationSuite
{
    [ Fact( DisplayName = "Bookmarks, annotations and ink go with a moved block, also where its links were rewritten, and follow Undo and Redo" ) ]
    public async Task MarksGoWithBlocks()
    {
        const string marked = "<p id='p2'>Marked <a href='#p1'>link</a> text</p>";
        const string rewritten = "<p id='p2'>Marked <a href='one.xhtml#p1'>link</a> text</p>";
        var session = await NovelSession( Chapter( "<p id='p1'>Kept words</p>\n" + marked + "\n<p>Last</p>" ), Chapter( "<p>Two</p>" ) );
        var source = Source( session, First );
        var start = OffsetOf( source, marked );
        session.ChangeAnnotations( [],
            [
                ReadingAnnotations.Create( AnnotationKind.Highlight, "yellow", BookSide.Revision, First, source, OffsetOf( source, "Kept" ), OffsetOf( source, " words" ), null, null ),
                ReadingAnnotations.Create( AnnotationKind.Note, "blue", BookSide.Revision, First, source, OffsetOf( source, "Marked" ), OffsetOf( source, " text" ), "Compare", null )
            ] );
        session.ChangeInk( [],
            [ ReadingInk.Create( InkTool.Pen, "#112233", 2, BookSide.Revision, First, source, start, start + marked.Length, [ new( 0.5, 0.5 ) ], null ) ] );
        session.Workspace.Bookmarks.Add( new( "caret", BookSide.Revision, First, OffsetOf( source, " text" ), 0, "Text", " text</p>\n<p>Last" ) );

        await session.MoveBlocksAsync( First, source, start, start, 1, ct: TestContext.Current.CancellationToken );
        CheckMarks( Second, rewritten, " text</p>" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckMarks( First, marked, " text</p>" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        CheckMarks( Second, rewritten, " text</p>" );
        return;

        void CheckMarks( string path, string block, string text )
        {
            var ( workspace, now ) = ( session.Workspace, Source( session, path ) );
            Assert.Equal( ( First, "Kept" ), ( workspace.Annotations[ 0 ].Path, workspace.Annotations[ 0 ].Excerpt ) );
            Assert.Equal( ( path, block[ block.IndexOf( "Marked", StringComparison.Ordinal ) .. block.IndexOf( " text", StringComparison.Ordinal ) ] ),
                ( workspace.Annotations[ 1 ].Path, workspace.Annotations[ 1 ].Excerpt ) );
            Assert.Equal( ( path, block ), ( workspace.Ink[ 0 ].Path, workspace.Ink[ 0 ].Excerpt ) );
            Assert.Equal( ( path, OffsetOf( now, " text" ), text ),
                ( workspace.Bookmarks[ 0 ].Path, workspace.Bookmarks[ 0 ].Offset, workspace.Bookmarks[ 0 ].Excerpt ) );
            Assert.Equal( BookmarkState.Exact, ReadingAnnotations.Resolve( workspace.Annotations[ 1 ], now ).State );
            Assert.Equal( BookmarkState.Exact, ReadingInk.Resolve( workspace.Ink[ 0 ], now ).State );
        }
    }

    // Issue #584 (owner decision: a pin follows a renamed document).
    [ Fact( DisplayName = "A renamed document keeps its tab, pin and view through Undo and Redo" ) ]
    public async Task TabsFollowRenames()
    {
        var session = await NovelSession( Chapter( "<p>One</p>" ), Chapter( "<p>Two</p>" ) );
        ShowDocuments( session, Second );
        session.Workspace.ViewFor( BookSide.Revision, Second ).SelectionStart = 7;
        await session.RenameResourceAsync( Second, "renamed.xhtml", ct: TestContext.Current.CancellationToken );
        CheckTabs( session, "text/renamed.xhtml" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckTabs( session, Second );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        CheckTabs( session, "text/renamed.xhtml" );
        return;

        static void CheckTabs( EditingSession session, string path )
        {
            var workspace = session.Workspace;
            Assert.Equal( [ First, path, Third ], workspace.OpenDocuments[ BookSide.Revision ] );
            Assert.Equal( [ path ], workspace.PinnedDocuments[ BookSide.Revision ] );
            Assert.Equal( ( path, path ), ( workspace.ActivePath, workspace.ActiveResources[ BookSide.Revision ] ) );
            Assert.Equal( 7, workspace.ViewFor( BookSide.Revision, path ).SelectionStart );
            Assert.NotNull( workspace.SplitOf( BookSide.Revision, path ) );
            Assert.DoesNotContain( session.Buffers, buffer => session.Project.After!.FindResource( buffer.Path ) is null );
        }
    }

    [ Fact( DisplayName = "The document that takes over another one's content is shown in its place, and Undo of a split shows the whole chapter again" ) ]
    public async Task TabsFollowMerges()
    {
        var session = await NovelSession( Chapter( "<p>One</p><p>More</p>" ), Chapter( "<p>Two</p>" ) );
        ShowDocuments( session, Second );
        session.Open( BookSide.Revision, Second );
        await session.MergeWithNextAsync( First, ct: TestContext.Current.CancellationToken );
        CheckShown( [ First, Third ] );
        Assert.DoesNotContain( session.Buffers, buffer => buffer.Path == Second );

        var source = Source( session, First );
        var created = await session.SplitDocumentAsync( First, source, OffsetOf( source, "<p>More" ), "one-2.xhtml", ct: TestContext.Current.CancellationToken );
        ShowDocuments( session, created, First, created, Third );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        CheckShown( [ First, Third ] );
        return;

        void CheckShown( string[] open )
        {
            var workspace = session.Workspace;
            Assert.Equal( open, workspace.OpenDocuments[ BookSide.Revision ] );
            Assert.Equal( [ First ], workspace.PinnedDocuments[ BookSide.Revision ] );
            Assert.Equal( ( First, First ), ( workspace.ActivePath, workspace.ActiveResources[ BookSide.Revision ] ) );
            Assert.Empty( workspace.DocumentSplits );
            Assert.Null( workspace.FloatingDocument );
        }
    }

    /// <summary>Opens the documents, all of the novel's by default, with the active one pinned, split and in its own window.</summary>
    private static void ShowDocuments( EditingSession session, string active, params string[] open )
    {
        var workspace = session.Workspace;
        workspace.OpenDocuments[ BookSide.Revision ] = [ .. open.Length == 0 ? [ First, Second, Third ] : open ];
        workspace.PinnedDocuments[ BookSide.Revision ] = [ active ];
        workspace.ActiveResources[ BookSide.Revision ] = active;
        ( workspace.ActiveSide, workspace.ActivePath ) = ( BookSide.Revision, active );
        workspace.Split( BookSide.Revision, active, DocumentSplitOrientation.Right );
        workspace.FloatingDocument = new( BookSide.Revision, active );
    }
}
