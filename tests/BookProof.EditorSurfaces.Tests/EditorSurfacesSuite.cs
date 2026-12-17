using Vipl.BookProof.Core;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.EditorSurfaces.Tests;

internal sealed partial class EditorSurfacesSuite : BookFixtureSuite
{
    private const BookSide Side = BookSide.Revision;
    private static readonly DocumentLocation First = new( Side, "first.xhtml" );

    internal async Task<int> RunAsync()
    {
        // #654 and #671. The linked view tests from DocumentSurfaces now run with the optional editor adapter.
        await SynchronizedPositions();

        // #654 and #656: swapping panes or hiding the reference in three-way Compare does not change the active book.
        await Test( "Book panes follow the workspace and keep their original roles",
            () =>
        {
            var state = new WorkspaceState
            {
                Mode = WorkMode.Edit,
                TextPanesSwapped = true,
                ActiveSide = BookSide.Revision
            };
            Check( DocumentPanes.VisibleSides( state, false ).Length == 0 );
            Check( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision ] );
            state.Mode = WorkMode.Compare;
            state.OriginalReferenceHidden = true;
            Check( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision, BookSide.Original ] );
            state.ThreeWay = true;
            Check( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision ] );
            Check( state.ActiveSide == BookSide.Revision );
            return Task.CompletedTask;
        } );

        // #654 and #656. The active caret and anchor must not swap when Design reports a backward range.
        await Test( "A backward Design range retains both source offsets when the paragraph shrinks",
            () =>
        {
            SourceBuffer buffer = new( Side, First.Path, "<p>text</p>", false );
            var selected = LinkedEditors.DesignSelection( buffer, 2, "", 7, - 1, 4, 7, 3 );
            Check( selected.Direction == SelectionDirection.Backward );
            Check( selected.Anchor is { TextOffset: 4, SourceOffset: 7, BlockIndex: 2, ElementId: null } );
            Check( selected.Active is { TextOffset: 0, SourceOffset: 3, BlockIndex: 2, ElementId: null } );
            return Task.CompletedTask;
        } );

        // #656. Explicit navigation follows only a locked group containing its leader. Hidden scans stay untouched.
        await Test( "A selected change targets only the visible linked panes",
            () =>
        {
            WorkspaceState state = new()
            {
                SyncMode = SynchronizationMode.Locked,
                SyncGroup = SyncPanes.All
            };
            Check( ChangeNavigator.Targets( state, SyncPanes.Revision, SyncPanes.Books ) == ( SyncPanes.Books, true ) );
            state.SyncGroup = SyncPanes.Books;
            Check( ChangeNavigator.Targets( state, SyncPanes.Pdf, SyncPanes.All ) == ( SyncPanes.Pdf, false ) );
            state.SyncMode = SynchronizationMode.Manual;
            Check( ChangeNavigator.Targets( state, SyncPanes.Original, SyncPanes.All ) == ( SyncPanes.Original, false ) );
            return Task.CompletedTask;
        } );

        // #581. A range belongs to Design only when it spans known, distinct blocks, in either direction.
        await Test( "Design leaves local caret movement to the paragraph and owns cross-block ranges in both directions",
            () =>
        {
            var first = First with
            {
                BlockIndex = 0
            };
            var last = First with
            {
                BlockIndex = 2
            };
            Check( DesignRangeController.AcrossBlocks( new( first, last ) ) );
            Check( DesignRangeController.AcrossBlocks( new( last, first ) ) );
            Check( !DesignRangeController.AcrossBlocks( new( first, first with
            {
                TextOffset = 2
            } ) ) );
            Check( !DesignRangeController.AcrossBlocks( new( first, First ) ) );
            Check( !DesignRangeController.AcrossBlocks( null ) );
            return Task.CompletedTask;
        } );

        return Complete();
    }
}
