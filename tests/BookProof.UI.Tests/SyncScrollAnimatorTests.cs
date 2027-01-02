using Avalonia.Headless.XUnit;
using Vipl.BookProof.UI.Controls;
using Xunit;

namespace Vipl.BookProof.UI.Tests;

public sealed class SyncScrollAnimatorTests
{
    // #675, macOS run 3059. A stream of new readings can replace every operation before its first timer tick.
    [ AvaloniaFact ]
    public async Task ReplacedMotionsAdvanceBeforeTheDispatcherCanRun()
    {
        var animator = new SyncScrollAnimator();
        var follower = new object();
        var offset = 0d;
        const double viewport = 500;
        for ( var step = 1; step <= 4; step ++ )
        {
            using var operation = new CancellationTokenSource();
            var before = offset;
            var target = step * 100d;
            var motion = animator.MoveAsync( follower, () => offset, value => offset = value, () => target, () => viewport, operation.Token );
            Assert.InRange( offset - before, 1, viewport * SyncScrollAnimator.MaximumStepViewportShare );
            Assert.True( offset < target );
            operation.Cancel();
            animator.Stop( follower );
            await Assert.ThrowsAnyAsync<OperationCanceledException>( () => motion );
        }
    }
}
