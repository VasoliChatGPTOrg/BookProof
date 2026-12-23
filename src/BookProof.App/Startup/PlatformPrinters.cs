#if !SINGLE_VIEW
namespace Vipl.BookProof.App.Startup;

/// <summary>The printers of the desktop application (#418): the Windows spooler, and CUPS on Linux and macOS.</summary>
internal static class PlatformPrinters
{
    internal static IPrinters Create() => OperatingSystem.IsWindows() ? new WindowsPrinters() : CupsPrinters.Installed();
}
#endif
