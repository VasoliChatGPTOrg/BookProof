using System.Collections.Concurrent;
using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Xunit;

namespace Vipl.BookProof.PdfEvidence.Tests;

// Issue #649 (a module owns its whole domain): the PDF display moved from the application into this package, and the
// checks of its zoom policy and page cache moved with it from the application's GUI suite. They need a UI thread to
// stay free of, not a window, so they run on the assembly's headless session. The GUI suite keeps the checks that
// need the studio window around the display.
public sealed partial class PdfEvidenceSuite
{
    /// <summary>How long a check waits for a page request before it fails instead of hanging.</summary>
    private static readonly TimeSpan UiWaitTimeout = TimeSpan.FromSeconds( 20 );
    // #657 and #523. An old native read may complete despite cancellation, including when reopening the same bytes.
    [ Fact( DisplayName = "Replacing a scan ignores a late text layer and publishes only the new navigation input" ) ]
    public async Task DiscardsLateTextLayer()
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
        await layer.Pending.WaitAsync( UiWaitTimeout, TestContext.Current.CancellationToken );
        first.SetResult( new( [ "stale" ] ) );
        await stale.WaitAsync( UiWaitTimeout, TestContext.Current.CancellationToken );
        Assert.True( changes == 1 && ReferenceEquals( layer.Text, expected ) );
        layer.ForgetPdfText();
        Assert.True( layer.Text is null && layer.Pending.IsCompletedSuccessfully );
    }

    // Introduced by 0b12b648 "Extract the PDF zoom policy from the window" (no issue cited): the fit to the width or
    // to the whole page stays inside its inset and minimum extent, and a manual step stays within the view bounds.
    // Moved here from GuiSuite.ThemeAndPdf with the policy (#649).
    [ Fact( DisplayName = "PDF zoom fits width or the whole page inside its inset and manual steps stay within view bounds" ) ]
    public void BoundsZoom()
    {
        var raster = new Size( 1000, 2000 );
        Assert.Equal( .5, PdfZoom.Fit( false, new Size( 520, 400 ), raster, 120, 20 ) );
        Assert.Equal( .2, PdfZoom.Fit( true, new Size( 520, 420 ), raster, 120, 20 ) );
        Assert.Equal( .12, PdfZoom.Fit( false, new Size( 50, 400 ), raster, 120, 20 ) );
        Assert.True( PdfZoom.Stepped( 1, true ) == 1.25 && PdfZoom.Stepped( 1, false ) == .75 );
        Assert.True( PdfZoom.Stepped( PdfViewState.MaximumZoom, true ) == PdfViewState.MaximumZoom && PdfZoom.Stepped( PdfViewState.MinimumZoom, false ) == PdfViewState.MinimumZoom );
    }

    // docs/PDF-WORKSPACE.md, "Reference rectangles and verification": only valid explicit coordinates show an overlay. The issue behind
    // this check is older than the recorded history, which has it since 5c2a070c9. Moved here from GuiSuite.Editing (#667, #581).
    [ Fact( DisplayName = "PDF region dialog rejects empty and out-of-page coordinates" ) ]
    public async Task RejectsInvalidRegion()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( PdfEvidenceSuite ).Assembly );
        await ui.Dispatch( () =>
        {
            using PdfRegionDialog dialog = new( new( new( 'A', 64 ), 1, .1, .1, .2, .2 ), 3 );
            var apply = dialog.FindControl<Button>( "RegionApply" )!;
            Assert.True( apply.IsEnabled );
            Enter( "RegionX", 95 );
            Assert.False( apply.IsEnabled );
            Enter( "RegionX", 10 );
            Assert.True( apply.IsEnabled );
            Enter( "RegionWidth", 0 );
            Assert.False( apply.IsEnabled );
            return;

            void Enter( string field, decimal percent )
            {
                dialog.FindControl<NumericUpDown>( field )!.Value = percent;
                Dispatcher.UIThread.RunJobs();
            }
        },
            TestContext.Current.CancellationToken );
    }

    // Introduced by 591061a4 "Cancel in-flight PDF page requests when their source retires" (no issue cited): the page
    // cache coalesces workers, bounds LRU memory, retries errors and cancels retired in-flight requests before native
    // work returns. Moved here from GuiSuite.PdfNavigation with the cache (#649).
    [ Fact( DisplayName = "PDF page cache coalesces workers bounds LRU memory retries errors and cancels retired in-flight requests before native work returns" ) ]
    public async Task RetiresCachedPages()
    {
        // The assembly's shared session lives as long as the process and runs every check on its own UI thread.
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( PdfEvidenceSuite ).Assembly );
        var token = TestContext.Current.CancellationToken;
        await ui.Dispatch( () =>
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
                    gate.Wait( token );
                }

                if ( page == 5 && count == 1 )
                {
                    throw new InvalidDataException( "Render failed once" );
                }

                returned[ page ] = true;
                return [ .. Enumerable.Repeat( bytes[ 0 ], page == 4 ? 24 : 8 ) ];
            } );
            cache.Bind( [ 1 ] );
            // #712. Readers without an individual lifetime share the same task. Cancellable readers have independent waits.
            var first = cache.GetAsync( 1, CancellationToken.None );
            Assert.True( ReferenceEquals( first, cache.GetAsync( 1, CancellationToken.None ) ) );
            Pump( entered.Task );
            var dispatched = false;
            Dispatcher.UIThread.Post( () => dispatched = true );
            Dispatcher.UIThread.RunJobs();
            Assert.True( dispatched && !first.IsCompleted && cache.PendingPages == 1 );
            gate.Set();
            Pump( first );
            Pump( cache.GetAsync( 2, token ) );
            Pump( cache.GetAsync( 1, token ) );
            Pump( cache.GetAsync( 3, token ) );
            Assert.True( calls[ 1 ] == 1 && cache is { CachedPages: 2, CachedBytes: 16 } && ranOnUi == 0 );
            Pump( cache.GetAsync( 2, token ) );
            Assert.Equal( 2, calls[ 2 ] );
            Pump( cache.GetAsync( 4, token ) );
            Pump( cache.GetAsync( 4, token ) );
            Assert.True( calls[ 4 ] == 2 && cache.CachedBytes <= 18 );
            Assert.Throws<InvalidDataException>( () => Pump( cache.GetAsync( 5, token ) ) );

            Pump( cache.GetAsync( 5, token ) );
            Assert.True( calls[ 5 ] == 2 && cache.PendingPages == 0 );
            entered = new( TaskCreationOptions.RunContinuationsAsynchronously );
            blockedPage = 6;
            gate.Reset();
            var old = cache.GetAsync( 6, token );
            Pump( entered.Task );
            cache.Bind( [ 2 ] );
            WaitForUi( () => old.IsCompleted );
            Assert.True( old.IsCanceled && !gate.IsSet && cache.PendingPages == 0 );
            Pump( cache.GetAsync( 1, token ) );
            gate.Set();
            WaitForUi( () => returned.ContainsKey( 6 ) );
            Assert.True( cache is { CachedPages: 1, CachedBytes: 8 } && cache.GetAsync( 1, token ).Result[ 0 ] == 2 );
            entered = new( TaskCreationOptions.RunContinuationsAsynchronously );
            blockedPage = 7;
            gate.Reset();
            var retired = cache.GetAsync( 7, token );
            Pump( entered.Task );
            cache.Dispose();
            WaitForUi( () => retired.IsCompleted );
            Assert.True( retired.IsCanceled && !gate.IsSet );
            gate.Set();
            WaitForUi( () => returned.ContainsKey( 7 ) );
            Assert.True( cache is { CachedPages: 0, CachedBytes: 0, PendingPages: 0 } );
        },
            token );
    }

    // #712. Scrolling past a queued page releases its worker demand, unless another reader still needs it.
    [ Fact( DisplayName = "Only pages with a remaining reader reach the busy PDF renderer" ) ]
    public async Task RetiresScrolledPages()
    {
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( PdfEvidenceSuite ).Assembly );
        var token = TestContext.Current.CancellationToken;
        await ui.Dispatch( () =>
        {
            ConcurrentQueue<int> rendered = new();
            using var gate = new ManualResetEventSlim();
            using var viewport = new CancellationTokenSource();
            PdfCacheOptions limits = new()
            {
                CachedPages = 2,
                CacheBytes = 32,
                ConcurrentRenders = 1
            };
            using var cache = new PdfPageCache( limits, ( _, page ) =>
            {
                rendered.Enqueue( page );
                gate.Wait( token );
                return [ 1 ];
            } );
            cache.Bind( [ 1 ] );
            var busy = cache.GetAsync( 1, token );
            Task<byte[]> shared;
            try
            {
                WaitForUi( () => !rendered.IsEmpty );
                var obsolete = cache.GetAsync( 2, viewport.Token );
                var leaving = cache.GetAsync( 3, viewport.Token );
                shared = cache.GetAsync( 3, token );
                viewport.Cancel();
                WaitForUi( () => obsolete.IsCanceled && leaving.IsCanceled );
                Assert.Equal( 2, cache.PendingPages );
                Assert.False( shared.IsCompleted );
            }
            finally
            {
                gate.Set();
            }

            Pump( busy );
            Pump( shared );
            Assert.Equal( [ 1, 3 ], rendered.ToArray() );
            Pump( cache.GetAsync( 2, token ) );
            Assert.Equal( [ 1, 3, 2 ], rendered.ToArray() );
        },
            token );
    }

    private static void Pump( Task task )
    {
        WaitForUi( () => task.IsCompleted );
        task.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Runs the UI thread's jobs until the state arrives; the check fails when it does not arrive in time.</summary>
    private static void WaitForUi( Func<bool> ready ) => Assert.True( SpinWait.SpinUntil( () =>
    {
        Dispatcher.UIThread.RunJobs();
        return ready();
    }, UiWaitTimeout ), "The expected UI state did not arrive." );
}
