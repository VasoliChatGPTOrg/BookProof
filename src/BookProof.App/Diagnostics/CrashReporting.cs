using System.Reflection;
using Avalonia.Threading;

namespace Vipl.BookProof.App.Diagnostics;

/// <summary>Connects process and dispatcher failures to the same reports as workspace commands.</summary>
internal static class CrashReporting
{
    private static int _installed, _dispatcherInstalled;

    internal static string ApplicationDirectory { get; set; } = FindApplicationDirectory();
    internal static string FallbackDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "CrashReports" );

    internal static DiagnosticReports Reports { get; } = new( () => ApplicationVersion,
        () => [ ApplicationDirectory, FallbackDirectory, Path.Combine( Path.GetTempPath(), "BookProof", "CrashReports" ) ] );

    internal static string? LastReportPath => Reports.LastReportPath;

    private static string FindApplicationDirectory() => ApplicationDirectoryFor( AppContext.BaseDirectory, OperatingSystem.IsMacOS() );

    /// <summary>
    /// Where reports go beside the application (#63, docs/PLATFORMS.md): on macOS an executable inside a <c>.app</c> bundle
    /// writes next to the bundle, never into its signed <c>Contents</c>; every other executable writes next to itself.
    /// </summary>
    internal static string ApplicationDirectoryFor( string baseDirectory, bool macOS )
    {
        var directory = new DirectoryInfo( baseDirectory );
        if ( macOS && directory is { Name: "MacOS", Parent: { Name: "Contents", Parent: { } bundle } } && bundle.Name.EndsWith( ".app", StringComparison.OrdinalIgnoreCase ) )
            return bundle.Parent?.FullName ?? baseDirectory;
        return baseDirectory;
    }

    internal static int Run( Action start )
    {
        try
        {
            Install();
            start();
            return 0;
        }
        catch ( Exception exception )
        {
            Record( exception, "Main entry point", true );
            return 1;
        }
    }

    internal static void Install()
    {
        if ( Interlocked.Exchange( ref _installed, 1 ) != 0 )
            return;
        AppDomain.CurrentDomain.UnhandledException += ( _, args ) => Record(
            args.ExceptionObject as Exception ?? new InvalidOperationException( UiText.Format( UiText.UnhandledNonExceptionObject, args.ExceptionObject ) ),
            "AppDomain unhandled exception", args.IsTerminating );
        TaskScheduler.UnobservedTaskException += ( _, args ) => Record( args.Exception, "Unobserved task exception", false );
        AppDomain.CurrentDomain.ProcessExit += ( _, _ ) => WriteRepeatedErrors();
    }

    internal static void InstallDispatcher()
    {
        Install();
        if ( Interlocked.Exchange( ref _dispatcherInstalled, 1 ) != 0 )
            return;
        Dispatcher.UIThread.UnhandledException += ( _, args ) =>
        {
            Record( args.Exception, "Avalonia UI dispatcher", true );
            // Leave Handled unchanged: a fatal UI error must not silently continue with damaged state.
        };
    }

    internal static string? Record( Exception exception, string origin, bool terminating ) => Reports.Record( exception, origin, terminating );

    internal static void WriteRepeatedErrors() => Reports.WriteRepeatedErrors();

    private static string ApplicationVersion
    {
        get
        {
            var assembly = typeof( App ).Assembly;
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString() ?? "Unknown";
        }
    }
}
