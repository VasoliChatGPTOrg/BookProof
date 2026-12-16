using System.Collections.Concurrent;
using System.Collections.Immutable;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.PdfEvidence.Tests;

// Issue #649 (a module owns its whole domain): the PDF display moved from the application into this package, and the
// checks of its zoom policy and page cache moved with it from the application's GUI suite. They need a UI thread to
// stay free of, not a window, so they run on the assembly's headless session. The GUI suite keeps the checks that
// need the studio window around the display.
internal sealed partial class PdfEvidenceSuite
{
    /// <summary>How long a check waits for a page request before it fails instead of hanging.</summary>
    private static readonly TimeSpan UiWaitTimeout = TimeSpan.FromSeconds( 20 );

    private async Task DisplayChecks()
    {
        // The assembly's shared session lives as long as the process and runs every check on its own UI thread.
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( PdfEvidenceSuite ).Assembly );

        // #657 and #523. An old native read may complete despite cancellation, including when reopening the same bytes.
        await Test( "Replacing a scan ignores a late text layer and publishes only the new navigation input",
            async () =>
        {
            ImmutableArray<byte> scan = [ 1, 2, 3 ];
            var first = new TaskCompletionSource<PdfTextLayer>( TaskCreationOptions.RunContinuationsAsynchronously );
            var second = new TaskCompletionSource<PdfTextLayer>( TaskCreationOptions.RunContinuationsAsynchronously );
            var requests = 0;
            var changes = 0;
            using var layer = new ScanTextLayer( bytes => bytes == scan,
                () => changes ++,
                ( exception, message ) => throw new InvalidOperationException( message, exception ),
                ( _, _ ) => ++ requests == 1 ? first.Task : second.Task );
            layer.ReadPdfText( scan );
            var stale = layer.Pending;
            layer.ReadPdfText( scan );
            PdfTextLayer expected = new( [ "current" ] );
            second.SetResult( expected );
            await layer.Pending.WaitAsync( UiWaitTimeout );
            first.SetResult( new( [ "stale" ] ) );
            await stale.WaitAsync( UiWaitTimeout );
            Check( changes == 1 && ReferenceEquals( layer.Text, expected ) );
            layer.ForgetPdfText();
            Check( layer.Text is null && layer.Pending.IsCompletedSuccessfully );
        } );

        // Introduced by 0b12b648 "Extract the PDF zoom policy from the window" (no issue cited): the fit to the width or
        // to the whole page stays inside its inset and minimum extent, and a manual step stays within the view bounds.
        // Moved here from GuiSuite.ThemeAndPdf with the policy (#649).
        await Test( "PDF zoom fits width or the whole page inside its inset and manual steps stay within view bounds",
            () =>
        {
            var raster = new Size( 1000, 2000 );
            Check( PdfZoom.Fit( false, new Size( 520, 400 ), raster, 120, 20 ) == .5 );
            Check( PdfZoom.Fit( true, new Size( 520, 420 ), raster, 120, 20 ) == .2 );
            Check( PdfZoom.Fit( false, new Size( 50, 400 ), raster, 120, 20 ) == .12 );
            Check( PdfZoom.Stepped( 1, true ) == 1.25 && PdfZoom.Stepped( 1, false ) == .75 );
            Check( PdfZoom.Stepped( PdfViewState.MaximumZoom, true ) == PdfViewState.MaximumZoom && PdfZoom.Stepped( PdfViewState.MinimumZoom, false ) == PdfViewState.MinimumZoom );
            return Task.CompletedTask;
        } );

        // Introduced by 591061a4 "Cancel in-flight PDF page requests when their source retires" (no issue cited): the page
        // cache coalesces workers, bounds LRU memory, retries errors and cancels retired in-flight requests before native
        // work returns. Moved here from GuiSuite.PdfNavigation with the cache (#649).
        await Test( "PDF page cache coalesces workers bounds LRU memory retries errors and cancels retired in-flight requests before native work returns",
            () => ui.Dispatch( () =>
        {
            var calls = new ConcurrentDictionary<int, int>();
            var returned = new ConcurrentDictionary<int, bool>();
            var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            using var gate = new ManualResetEventSlim();
            var blockedPage = 1;
            var ranOnUi = 0;
            var limits = new PdfCacheOptions
            {
                CachedPages = 2,
                CacheBytes = 18,
                PreviewDpi = 110,
                ConcurrentRenders = 2
            };
            using var cache = new PdfPageCache( limits,
                ( bytes, page ) =>
                    {
                        if ( Dispatcher.UIThread.CheckAccess() )
                        {
                            Interlocked.Exchange( ref ranOnUi, 1 );
                        }

                        var count = calls.AddOrUpdate( page, 1, ( _, value ) => value + 1 );
                        if ( page == blockedPage )
                        {
                            entered.TrySetResult();
                            gate.Wait();
                        }
                        if ( page == 5 && count == 1 )
                        {
                            throw new InvalidDataException( "Render failed once" );
                        }

                        returned[ page ] = true;
                        return [ .. Enumerable.Repeat( bytes[ 0 ], page == 4 ? 24 : 8 ) ];
                    } );
            cache.Bind( [ 1 ] );
            var first = cache.GetAsync( 1 );
            Check( ReferenceEquals( first, cache.GetAsync( 1 ) ) );
            Pump( entered.Task );
            var dispatched = false;
            Dispatcher.UIThread.Post( () => dispatched = true );
            Dispatcher.UIThread.RunJobs();
            Check( dispatched && !first.IsCompleted && cache.PendingPages == 1 );
            gate.Set();
            Pump( first );
            Pump( cache.GetAsync( 2 ) );
            Pump( cache.GetAsync( 1 ) );
            Pump( cache.GetAsync( 3 ) );
            Check( calls[ 1 ] == 1 && cache is { CachedPages: 2, CachedBytes: 16 } && ranOnUi == 0 );
            Pump( cache.GetAsync( 2 ) );
            Check( calls[ 2 ] == 2 );
            Pump( cache.GetAsync( 4 ) );
            Pump( cache.GetAsync( 4 ) );
            Check( calls[ 4 ] == 2 && cache.CachedBytes <= 18 );
            try
            {
                Pump( cache.GetAsync( 5 ) );
                throw new CheckFailedException( "Accepted failed render" );
            }
            catch ( InvalidDataException )
            {
            }
            Pump( cache.GetAsync( 5 ) );
            Check( calls[ 5 ] == 2 && cache.PendingPages == 0 );
            entered = new( TaskCreationOptions.RunContinuationsAsynchronously );
            blockedPage = 6;
            gate.Reset();
            var old = cache.GetAsync( 6 );
            Pump( entered.Task );
            cache.Bind( [ 2 ] );
            WaitForUi( () => old.IsCompleted );
            Check( old.IsCanceled && !gate.IsSet && cache.PendingPages == 0 );
            Pump( cache.GetAsync( 1 ) );
            gate.Set();
            WaitForUi( () => returned.ContainsKey( 6 ) );
            Check( cache is { CachedPages: 1, CachedBytes: 8 } && cache.GetAsync( 1 ).Result[ 0 ] == 2 );
            entered = new( TaskCreationOptions.RunContinuationsAsynchronously );
            blockedPage = 7;
            gate.Reset();
            var retired = cache.GetAsync( 7 );
            Pump( entered.Task );
            cache.Dispose();
            WaitForUi( () => retired.IsCompleted );
            Check( retired.IsCanceled && !gate.IsSet );
            gate.Set();
            WaitForUi( () => returned.ContainsKey( 7 ) );
            Check( cache is { CachedPages: 0, CachedBytes: 0, PendingPages: 0 } );
        },
                CancellationToken.None ) );
    }

    private static void Pump( Task task )
    {
        WaitForUi( () => task.IsCompleted );
        task.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Runs the UI thread's jobs until the state arrives; the check fails when it does not arrive in time.</summary>
    private static void WaitForUi( Func<bool> ready ) => Check( SpinWait.SpinUntil( () =>
    {
        Dispatcher.UIThread.RunJobs();
        return ready();
    }, UiWaitTimeout ), "The expected UI state did not arrive." );
}
