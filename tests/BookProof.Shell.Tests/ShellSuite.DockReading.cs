using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Docking;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #651: a failed drag must never leave reading callbacks suppressed for the next document.
    [ Fact( DisplayName = "Docking captures once and releases reading even if layout fails" ) ]
    public void ReleasesDockReading()
    {
        var scope = new SuppressionScope();
        var captures = 0;
        using var gesture = new DockReading( scope, () => true, () => captures ++, () => throw new InvalidOperationException(), () => Assert.Fail() );
        gesture.Begin();
        gesture.Begin();
        Assert.Equal( 1, captures );
        Assert.True( scope.Suppressed );
        Assert.Throws<InvalidOperationException>( gesture.End );
        Assert.False( scope.Suppressed );
        gesture.End();
    }

    // #651: restore after the final panel arrangement and only when a snapshot was taken.
    [ Fact( DisplayName = "Restoring a project skips dock capture and a later drag restores after layout" ) ]
    public void RestoresSettledDockReading()
    {
        var scope = new SuppressionScope();
        var ready = false;
        List<string> order = [];
        using var gesture = new DockReading( scope, () => ready, () => order.Add( "capture" ), () => order.Add( "arrange" ), () => order.Add( "restore" ) );
        gesture.Begin();
        gesture.End();
        Assert.Empty( order );
        ready = true;
        gesture.Begin();
        gesture.End();
        Assert.Equal( [ "capture", "arrange", "restore" ], order );
        Assert.False( scope.Suppressed );
    }
}
