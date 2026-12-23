using Vipl.BookProof.PrintModel;
#if BROWSER_PRINT
using PeachDrawing.Text.Brotli;
using Vipl.BookProof.Print;
#else
using Vipl.BookProof.PrintSetup.Localization;
#endif

namespace Vipl.BookProof.App.Print;

#if BROWSER_PRINT
/// <summary>
/// The browser head's print engine (#567): the desktop engine with the font the head bundles, because a browser exposes no
/// installed fonts, so the CSS generic families and the engine's default family fall back to it.
/// </summary>
internal static class PrintEngine
{
    private const string BundledFontResource = "BookProof.Bundled.DejaVuSerif.ttf";
    private const string BundledFontFamily = "DejaVu Serif";

    private static readonly Lazy<ImmutableArray<PrintBundledFont>> BundledFonts = new( ReadBundledFonts );

    /// <summary>
    /// The browser has no Brotli decoder (<c>BrotliStream</c> throws in WebAssembly), and the engine's Unicode tables and WOFF2
    /// fonts are Brotli-compressed, so the engine's managed decoder is registered before the first print.
    /// </summary>
    private static readonly Lazy<bool> ManagedBrotli = new( () =>
    {
        ManagedBrotliDecompressor.Register();
        return true;
    } );

    internal static bool IsSupported => true;

    internal static PrintFontCatalog InstalledFonts => Vipl.BookProof.Print.PrintEngine.InstalledFonts;

    internal static Task<PrintArtifacts> RenderAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken )
    {
        _ = ManagedBrotli.Value;
        return Vipl.BookProof.Print.PrintEngine.RenderAsync( book, profile, BundledFonts.Value, cancellationToken );
    }

    internal static Task<ImmutableArray<byte>> TakeAsync( PrintArtifacts print, PrintOutputPart part, CancellationToken cancellationToken )
    {
        _ = ManagedBrotli.Value;
        return Vipl.BookProof.Print.PrintEngine.TakeAsync( print, part, cancellationToken );
    }

    private static ImmutableArray<PrintBundledFont> ReadBundledFonts()
    {
        using var stream = typeof( PrintEngine ).Assembly.GetManifestResourceStream( BundledFontResource )
            ?? throw new InvalidOperationException( BundledFontResource );
        using var data = new MemoryStream();
        stream.CopyTo( data );
        return [ new( BundledFontFamily, [ .. data.ToArray() ] ) ];
    }
}
#else
/// <summary>The mobile single-view heads carry no print engine (#700, #647): the print preview says so instead of showing pages.</summary>
internal static class PrintEngine
{
    internal static bool IsSupported => false;

    /// <summary>Without a print engine no installed family is known; the font fields offer their listed choices (#592).</summary>
    internal static PrintFontCatalog InstalledFonts => PrintFontCatalog.Empty;

    internal static Task<PrintArtifacts> RenderAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken ) =>
        throw new PlatformNotSupportedException( PrintSetupText.PrintPreviewNeedsDesktop );

    internal static Task<ImmutableArray<byte>> TakeAsync( PrintArtifacts print, PrintOutputPart part, CancellationToken cancellationToken ) =>
        throw new PlatformNotSupportedException( PrintSetupText.PrintPreviewNeedsDesktop );
}
#endif
