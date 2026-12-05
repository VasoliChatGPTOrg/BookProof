namespace Vipl.BookProof.App.Print;

/// <summary>The single-view heads carry no print engine: the print preview says so instead of showing pages.</summary>
internal static class PrintEngine
{
    internal static bool IsSupported => false;

    internal static Task<PrintArtifacts> RenderAsync( BookSnapshot book, PrintProfile profile, CancellationToken cancellationToken ) =>
        throw new PlatformNotSupportedException( UiText.PrintPreviewNeedsDesktop );
}
