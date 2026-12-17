using Vipl.BookProof.Core;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite : BookFixtureSuite
{
    private const BookSide Side = BookSide.Revision;
    private static readonly DocumentLocation First = new( Side, "first.xhtml" );

    // #654 and #656: swapping panes or hiding the reference in three-way Compare does not change the active book.
    [ Fact( DisplayName = "Book panes follow the workspace and keep their original roles" ) ]
    public void PreservesPaneRoles()
    {
        var state = new WorkspaceState
        {
            Mode = WorkMode.Edit,
            TextPanesSwapped = true,
            ActiveSide = BookSide.Revision
        };
        Assert.Empty( DocumentPanes.VisibleSides( state, false ) );
        Assert.True( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision ] );
        state.Mode = WorkMode.Compare;
        state.OriginalReferenceHidden = true;
        Assert.True( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision, BookSide.Original ] );
        state.ThreeWay = true;
        Assert.True( DocumentPanes.VisibleSides( state, true ) is [ BookSide.Revision ] );
        Assert.True( state.ActiveSide == BookSide.Revision );
    }

    // #654 and #656. The active caret and anchor must not swap when Design reports a backward range.
    [ Fact( DisplayName = "A backward Design range retains both source offsets when the paragraph shrinks" ) ]
    public void KeepsBackwardRange()
    {
        SourceBuffer buffer = new( Side, First.Path, "<p>text</p>", false );
        var selected = LinkedEditors.DesignSelection( buffer, 2, "", 7, - 1, 4, 7, 3 );
        Assert.True( selected.Direction == SelectionDirection.Backward );
        Assert.True( selected.Anchor is { TextOffset: 4, SourceOffset: 7, BlockIndex: 2, ElementId: null } );
        Assert.True( selected.Active is { TextOffset: 0, SourceOffset: 3, BlockIndex: 2, ElementId: null } );
    }

    // #656. Explicit navigation follows only a locked group containing its leader. Hidden scans stay untouched.
    [ Fact( DisplayName = "A selected change targets only the visible linked panes" ) ]
    public void TargetsLinkedPanes()
    {
        WorkspaceState state = new()
        {
            SyncMode = SynchronizationMode.Locked,
            SyncGroup = SyncPanes.All
        };
        Assert.True( ChangeNavigator.Targets( state, SyncPanes.Revision, SyncPanes.Books ) == ( SyncPanes.Books, true ) );
        state.SyncGroup = SyncPanes.Books;
        Assert.True( ChangeNavigator.Targets( state, SyncPanes.Pdf, SyncPanes.All ) == ( SyncPanes.Pdf, false ) );
        state.SyncMode = SynchronizationMode.Manual;
        Assert.True( ChangeNavigator.Targets( state, SyncPanes.Original, SyncPanes.All ) == ( SyncPanes.Original, false ) );
    }

    // #581. A range belongs to Design only when it spans known, distinct blocks, in either direction.
    [ Fact( DisplayName = "Design leaves local caret movement to the paragraph and owns cross-block ranges in both directions" ) ]
    public void MovesAcrossBlocks()
    {
        var first = First with
        {
            BlockIndex = 0
        };
        var last = First with
        {
            BlockIndex = 2
        };
        Assert.True( DesignRangeController.AcrossBlocks( new( first, last ) ) );
        Assert.True( DesignRangeController.AcrossBlocks( new( last, first ) ) );
        Assert.True( !DesignRangeController.AcrossBlocks( new( first, first with
        {
            TextOffset = 2
        } ) ) );
        Assert.True( !DesignRangeController.AcrossBlocks( new( first, First ) ) );
        Assert.True( !DesignRangeController.AcrossBlocks( null ) );
    }
}
