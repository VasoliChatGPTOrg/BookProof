using Avalonia.Threading;
using Microsoft.Extensions.Options;
using Vipl.BookProof.Formatting;

namespace Vipl.BookProof.App.Editing;

internal sealed class StudioDraftStyleScheduler( IOptions<StudioOptions> options ) : IDraftStyleScheduler
{
    public Task WaitAsync( CancellationToken cancellation ) => Task.Delay( options.Value.Timing.StyleOptimizationMilliseconds, cancellation );

    public async Task<bool> DispatchAsync( Func<bool> apply ) => await Dispatcher.UIThread.InvokeAsync( apply, DispatcherPriority.Background );
}
