using Vipl.BookProof.PrintModel;
#if BROWSER_PRINT
using Vipl.BookProof.App.Print;
#endif

namespace Vipl.BookProof.App.Startup;

/// <summary>The printers of the single-view heads (#418): the browser prints through its own dialog, and the mobile heads have no print engine to print from.</summary>
internal static class PlatformPrinters
{
#if BROWSER_PRINT
    internal static IPrinters Create() => OperatingSystem.IsBrowser() ? new BrowserPrinters() : new NoPrinters();
#else
    internal static IPrinters Create() => new NoPrinters();
#endif
}
