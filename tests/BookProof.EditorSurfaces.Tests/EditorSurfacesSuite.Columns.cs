using Xunit;

namespace Vipl.BookProof.EditorSurfaces.Tests;

public sealed partial class EditorSurfacesSuite
{
    // #654: a hidden original leaves two columns, but only one of them contains text.
    [ Fact( DisplayName = "Only adjacent books offer text alignment" ) ]
    public void AlignsOnlyBookPairs()
    {
        var state = new WorkspaceState
        {
            Mode = WorkMode.Compare,
            ThreeWay = true,
            OriginalReferenceHidden = true
        };
        var hidden = new DocumentColumns( state, true, true );
        Assert.Equal( 2, hidden.Count );
        Assert.False( hidden.Preview );
        Assert.False( hidden.BetweenBooks( 0 ) );

        state.OriginalReferenceHidden = false;
        var visible = new DocumentColumns( state, true, false );
        Assert.Equal( 3, visible.Count );
        Assert.False( visible.BetweenBooks( 0 ) );
        Assert.True( visible.BetweenBooks( 1 ) );
        Assert.False( hidden.BetweenBooks( 0 ) );
    }

    // #591: late resize events from Print must not change the Compare layout.
    [ Fact( DisplayName = "Print columns require a revision and persist their own widths" ) ]
    public void SeparatesPrintWidths()
    {
        var state = new WorkspaceState
        {
            Mode = WorkMode.Edit,
            ThreeWay = true
        };
        Assert.Equal( 0, new DocumentColumns( state, false, true ).Count );
        var print = new DocumentColumns( state, true, true );
        Assert.Equal( 2, print.Count );
        Assert.False( print.BetweenBooks( 0 ) );
        state.Mode = WorkMode.Compare;
        print.Resize( [ 2, 3 ] );
        Assert.Equal( [ 2d, 3d ], state.PrintPreviewPaneWeights );
        Assert.Equal( [ 1d, 1d ], state.TwoWayPaneWeights );
    }
}
