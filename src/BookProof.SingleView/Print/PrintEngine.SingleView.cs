using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;

namespace Vipl.BookProof.App.Print;

/// <summary>The single-view heads carry no print engine: the print preview says so instead of showing pages.</summary>
internal static class PrintEngine
{
    internal static bool IsSupported => false;

    /// <summary>Without a print engine no installed family is known; the font fields offer their listed choices (#592).</summary>
    internal static PrintFontCatalog InstalledFonts => PrintFontCatalog.Empty;

    internal static Task<PrintArtifacts> RenderAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken ) =>
        throw new PlatformNotSupportedException( PrintSetupText.PrintPreviewNeedsDesktop );
}
