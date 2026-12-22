using System.Collections.Immutable;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Vipl.BookProof.Core;
using Vipl.BookProof.PdfEvidence.Localization;
using Xunit;

namespace Vipl.BookProof.PdfEvidence.Tests;

// Issues #581 (TD-28) and #657: the scan's state, its loading and its retirement belong to this package. The checks of late page
// renders and late answers moved here with them from the application's GUI suite, which keeps the checks of the window around the scan.
public sealed partial class PdfEvidenceSuite
{
    // docs/PDF-WORKSPACE.md: a replacement resets the calibration and the view, reopening a project keeps both. #581: a file being
    // written still holds the scan, and a window that closed while a scan was prepared leaves its session alone.
    [ Fact( DisplayName = "A chosen scan starts over, a restored one keeps its calibration and view, and none replaces the scan of a file write or a closed window" ) ]
    public Task OpensAndRestoresScan() => ShowScan( ( _, page ) => ScanPng( page ),
        async scan =>
    {
        var project = scan.Session.Project;
        await scan.Pages.OpenAsync( LaidOutPdf(), "first.pdf", "/scans/first.pdf" );
        Assert.True( scan.Pages.Scan is { PageCount: 2, Identity.Length: 64, SourcePath: "/scans/first.pdf" } && scan.Shown.PixelSize.Width == 1 && scan.Session.Dirty );
        scan.Session.SetPdfPageOffset( 2 );
        scan.View.NightColors = true;
        await scan.Pages.RestoreAsync();
        Assert.True( project.PageMapping.Offset == 2 && scan.View.NightColors );
        scan.Writing = true;
        await Assert.ThrowsAsync<BookOperationRefusedException>( () => scan.OpenAsync( "second.pdf" ) );
        Assert.True( project.PdfName == "first.pdf" && scan.Statuses.Count == 0 );
        scan.Writing = false;
        await scan.OpenAsync( "second.pdf" );
        Assert.True( project is { PdfName: "second.pdf", PageMapping.Offset: 0 } && !scan.View.NightColors );
        Assert.Equal( [ PdfEvidenceText.PDFReplacedCalibrationResetForTheNewScan ], scan.Statuses );
        scan.Preparing = scan.Close;
        await scan.OpenAsync( "third.pdf" );
        Assert.Equal( "second.pdf", project.PdfName );
    } );

    // docs/PDF-WORKSPACE.md: "Locked following can then use the current book location; Manual remains independent." Work in the scan
    // makes it the source the workspace follows, so a synchronization that still moves it stops (#581).
    [ Fact( DisplayName = "Working in the scan makes it the active source and stops a running synchronization once" ) ]
    public Task ActivatesScan() => ShowScan( ( _, page ) => ScanPng( page ),
        async scan =>
    {
        await scan.OpenAsync( "scan.pdf" );
        scan.Asked.Clear();
        scan.Pages.ActivatePdfSource();
        scan.Pages.ActivatePdfSource();
        Assert.True( scan.Session.Workspace.PdfFocused );
        Assert.Equal( [ nameof( IPdfPageHost.CancelSynchronization ), nameof( IPdfPageHost.ScanActivated ), nameof( IPdfPageHost.ScanActivated ) ], scan.Asked );
    } );

    // docs/PDF-WORKSPACE.md, "Rendering and appearance": late results are rejected after a replacement or a close, and native workers
    // finish without unsafe aborts. In the recorded history since 5c2a070c9; moved here from GuiSuite.PdfNavigation.
    [ Fact( DisplayName = "Late PDF workers cannot replace a new scan or repopulate a closed workspace" ) ]
    public Task DropsLateWorkers()
    {
        var original = LaidOutPdf();
        HeldRender old = new(), closing = new();
        return ShowScan( ( pdf, page ) =>
        {
            var first = pdf == original;
            if ( page == 2 )
            {
                ( first ? old : closing ).Hold();
            }

            return ScanPng( ( first ? 30 : 40 ) + page );
        },
            async scan =>
        {
            await scan.Pages.OpenAsync( original, "scan.pdf" );
            var obsolete = scan.Pages.SetLivePdfPageAsync( 2, synchronize: false );
            await old.Entered;
            await scan.OpenAsync( "new-scan.pdf" );
            Assert.True( scan.Shown.PixelSize.Width == 41 && scan.Session.Project.PdfPage == 1 );
            old.Release();
            await obsolete;
            Assert.True( scan.Session.Project.PdfName == "new-scan.pdf" && scan.Shown.PixelSize.Width == 41 && scan.Pages.Renderer.CachedPages == 1 );
            var late = scan.Pages.SetLivePdfPageAsync( 2, synchronize: false );
            await closing.Entered;
            scan.Close();
            closing.Release();
            await late;
            Assert.True( scan.Pages is { Scan.Raster: null, Renderer: { CachedPages: 0, PendingPages: 0 } } );
        } );
    }

    // docs/PDF-WORKSPACE.md, "Rendering and appearance": a page asked for before the night colors were switched on must not replace the
    // page shown since. In the recorded history since 5c2a070c9; moved here from GuiSuite.ThemeAndPdf.
    [ Fact( DisplayName = "PDF night display cannot be replaced by a late original-color page request" ) ]
    public Task KeepsNightDisplay()
    {
        HeldRender held = new();
        return ShowScan( ( _, page ) =>
        {
            if ( page == 2 )
            {
                held.Hold();
            }

            return ColorPng();
        },
            async scan =>
        {
            await scan.OpenAsync( "scan.pdf" );
            var old = scan.Pages.SetLivePdfPageAsync( 2, synchronize: false );
            await held.Entered;
            var night = scan.Router.ExecuteAsync( "pdf-night-colors" );
            await scan.Pages.SetLivePdfPageAsync( 1, synchronize: false );
            Assert.True( scan.View.NightColors && Pixel( scan.Shown, 1 ).Red <= 28 );
            held.Release();
            await old;
            Assert.Null( await night );
            Assert.True( scan.Session.Project.PdfPage == 1 && scan.View.NightColors && Pixel( scan.Shown, 1 ).Red <= 28 );
        } );
    }

    // docs/PDF-WORKSPACE.md, "Rendering and appearance": the night colors change a display copy and leave the raster alone. In the
    // recorded history since 5c2a070c9; moved here from GuiSuite.ThemeAndPdf.
    [ Fact( DisplayName = "PDF night display transforms a copy while original raster colors dimensions and cache input remain intact" ) ]
    public Task TransformsNightCopy() => OnInterface( () =>
    {
        var png = ColorPng();
        var copy = png.ToArray();
        using var original = PdfDisplayBitmap.Create( png, false );
        using var night = PdfDisplayBitmap.Create( png, true );
        Assert.True( original.PixelSize == night.PixelSize && night.PixelSize == new PixelSize( 4, 1 ) && png.SequenceEqual( copy ) );
        Assert.Equal( ( SKColors.Black, SKColors.White ), ( Pixel( original, 0 ), Pixel( original, 1 ) ) );
        AssertClose( new( 27, 36, 43 ), Pixel( night, 1 ) );
        AssertClose( new( 217, 227, 234 ), Pixel( night, 0 ) );
        using var restored = PdfDisplayBitmap.Create( png, false );
        Assert.All( Enumerable.Range( 0, 4 ), x => Assert.Equal( Pixel( original, x ), Pixel( restored, x ) ) );
        return Task.CompletedTask;

        static void AssertClose( SKColor expected, SKColor actual ) =>
            Assert.True( Math.Abs( expected.Red - actual.Red ) <= 1 && Math.Abs( expected.Green - actual.Green ) <= 1 && Math.Abs( expected.Blue - actual.Blue ) <= 1,
                $"{actual} instead of {expected}" );
    } );

    // #318 (58d0b0f2), #646 and #648. The same path and session may now hold another scan. Moved here from GuiSuite.SourceRemoval.
    [ Fact( DisplayName = "A late PDF response cannot remove a same-name replacement in the same project" ) ]
    public Task KeepsSameNameReplacement() => ShowScan( ( _, page ) => ScanPng( page ),
        async scan =>
    {
        await scan.OpenAsync( "scan.pdf" );
        var project = scan.Session.Project;
        var first = project.PdfContent;
        scan.Confirm = async () =>
        {
            await scan.OpenAsync( "scan.pdf" );
            return true;
        };
        Assert.Null( await scan.Router.ExecuteAsync( "remove-pdf-source" ) );
        Assert.True( project.PdfContent != first && !project.PdfContent.IsDefault && project.PdfName == "scan.pdf" );
        Assert.True( scan.Session.Workspace.ThreeWay && scan.Pages.Scan.PageCount == 2 );
        scan.Confirm = () => Task.FromResult( true );
        Assert.Null( await scan.Router.ExecuteAsync( "remove-pdf-source" ) );
        Assert.True( project.PdfContent.IsDefault && !scan.Session.Workspace.ThreeWay && scan.Pages.Scan is { PageCount: 0, Raster: null } );
        Assert.Equal( PdfEvidenceText.PdfSourceRemoved, scan.Statuses[ ^ 1 ] );
    } );

    // #646 and #648. A new load of the same file starts a new annotation context even at the same page. Moved here from
    // GuiSuite.SourceRemoval.
    [ Fact( DisplayName = "A late PDF response cannot annotate a reloaded scan with the same hash and page" ) ]
    public Task RefusesLateRectangle() => ShowScan( ( _, page ) => ScanPng( page ),
        async scan =>
    {
        await scan.OpenAsync( "scan.pdf" );
        var project = scan.Session.Project;
        var ( first, identity ) = ( project.PdfContent, scan.Pages.Scan.Identity );
        scan.EditRegion = async region =>
        {
            await scan.OpenAsync( "scan.pdf" );
            return region;
        };
        Assert.Null( await scan.Router.ExecuteAsync( "pdf-reference-region" ) );
        Assert.True( first != project.PdfContent && identity == scan.Pages.Scan.Identity && project is { PdfPage: 1, PdfRegions.Count: 0, PdfVerifications.Count: 0 } );
        Assert.Equal( PdfEvidenceText.ThePDFChangedOrTheRectangleIsInvalidSelect, scan.Statuses[ ^ 1 ] );
        scan.EditRegion = region => Task.FromResult<PdfReferenceRegion?>( region with
        {
            Width = .5
        } );
        Assert.Null( await scan.Router.ExecuteAsync( "pdf-reference-region" ) );
        var kept = Assert.Single( project.PdfRegions );
        Assert.Equal( identity, kept.SourceHash );
        Assert.Equal( .5, kept.Width );
    } );

    /// <summary>Runs the check with a window that shows a scan whose pages <paramref name="render"/> draws.</summary>
    private Task ShowScan( Func<ImmutableArray<byte>, int, byte[]> render, Func<ScanWindow, Task> verify ) => OnInterface( async () =>
    {
        using ScanWindow scan = new( Factory, render );
        await verify( scan );
    } );

    /// <summary>Runs the check on the UI thread of the assembly's headless session and waits for its end.</summary>
    private static Task OnInterface( Func<Task> verify ) => HeadlessUnitTestSession.GetOrStartForAssembly( typeof( PdfEvidenceSuite ).Assembly ).Dispatch( async () =>
    {
        await verify();
        return true;
    }, TestContext.Current.CancellationToken );

    /// <summary>A white page of the given width, by which a check recognizes it.</summary>
    private static byte[] ScanPng( int width )
    {
        using SKBitmap page = new( width, 1 );
        page.Erase( SKColors.White );
        return Encode( page );
    }

    /// <summary>One black, white, red and slate pixel.</summary>
    private static byte[] ColorPng()
    {
        using SKBitmap page = new( 4, 1 );
        page.Pixels = [ SKColors.Black, SKColors.White, SKColors.Red, new( 100, 120, 140 ) ];
        return Encode( page );
    }

    private static byte[] Encode( SKBitmap page )
    {
        using var png = page.Encode( SKEncodedImageFormat.Png, 100 );
        return png.ToArray();
    }

    private static SKColor Pixel( Bitmap bitmap, int x )
    {
        using MemoryStream png = new();
        bitmap.Save( png, PngBitmapEncoderOptions.Default );
        using var pixels = SKBitmap.Decode( png.ToArray() );
        return pixels.GetPixel( x, 0 );
    }

    /// <summary>A native page render that started and returns only when the check lets it.</summary>
    private sealed class HeldRender
    {
        private readonly TaskCompletionSource _entered = new( TaskCreationOptions.RunContinuationsAsynchronously );
        private readonly TaskCompletionSource _released = new( TaskCreationOptions.RunContinuationsAsynchronously );

        internal Task Entered => _entered.Task.WaitAsync( UiWaitTimeout );

        internal void Hold()
        {
            _entered.TrySetResult();
            _released.Task.Wait( UiWaitTimeout );
        }

        internal void Release() => _released.SetResult();
    }
}
