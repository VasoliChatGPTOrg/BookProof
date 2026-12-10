using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Avalonia.Threading;

namespace Vipl.BookProof.App.Diagnostics;

/// <summary>
/// Last-chance local reporting. Terminating failures write crash reports; failures the application recovered from write
/// error reports grouped by <see cref="RepeatedErrorReports"/>. Reporting failures must never replace the original exception.
/// </summary>
internal static class CrashReporting
{
    private const string CrashReportPrefix = "BookProof-crash-";
    private const string ErrorReportPrefix = "BookProof-error-";

    /// <summary>A rewritten report is written beside the current one first, so a failed rewrite keeps the earlier report.</summary>
    private const string PendingRewriteSuffix = ".pending";

    private sealed record SavedReport( string Path, bool Terminating );

    private static readonly Lock Gate = new();
    private static readonly ConditionalWeakTable<Exception, SavedReport> Reports = new();
    private static readonly RepeatedErrorReports Repeats = new();
    private static int _installed, _dispatcherInstalled;
    private static string? _lastReportPath;

    internal static string ApplicationDirectory { get; set; } = FindApplicationDirectory();
    internal static string FallbackDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "CrashReports" );

    internal static string? LastReportPath => Volatile.Read( ref _lastReportPath );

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

    internal static string? Record( Exception exception, string origin, bool terminating )
    {
        try
        {
            lock ( Gate )
            {
                // One exception may reach several handlers; only its escalation to a terminating failure writes again.
                if ( Reports.TryGetValue( exception, out var previous ) && ( previous.Terminating || !terminating ) )
                    return previous.Path;
                var path = terminating ? WriteCrashReport( exception, origin ) : RecordRecoveredError( exception, origin );
                if ( path is not null )
                {
                    Reports.AddOrUpdate( exception, new( path, terminating ) );
                }

                return path;
            }
        }
        catch ( Exception )
        {
            WriteError( "BookProof could not write a diagnostic report." );
            return null;
        }
    }

    /// <summary>Writes the occurrence counts that repeated recovered errors gained since their reports were last written.</summary>
    internal static void WriteRepeatedErrors()
    {
        try
        {
            lock ( Gate )
            {
                foreach ( var repeated in Repeats.Unwritten )
                {
                    Rewrite( repeated );
                }
            }
        }
        catch ( Exception )
        {
            WriteError( "BookProof could not update its error reports." );
        }
    }

    private static string? WriteCrashReport( Exception exception, string origin )
    {
        var now = DateTimeOffset.UtcNow;
        return WriteNewReport( CrashReportPrefix, now, CrashReportText.Create( exception, origin, true, now, ApplicationVersion ), true );
    }

    private static string? RecordRecoveredError( Exception exception, string origin )
    {
        var now = DateTimeOffset.UtcNow;
        var signature = exception.ToString();
        if ( Repeats.Find( origin, signature ) is { } repeated )
        {
            if ( repeated.Recur( now ) )
            {
                Rewrite( repeated );
            }

            Volatile.Write( ref _lastReportPath, repeated.Path );
            return repeated.Path;
        }

        var text = CrashReportText.Create( exception, origin, false, now, ApplicationVersion, new( 1, now, now ) );
        var path = WriteNewReport( ErrorReportPrefix, now, text, false );
        if ( path is not null )
        {
            Repeats.Add( signature, new( exception, origin, path, now ) );
        }

        return path;
    }

    private static string? WriteNewReport( string prefix, DateTimeOffset now, string text, bool terminating )
    {
        var name = $"{prefix}{now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}-{Guid.NewGuid():N}.txt";
        foreach ( var directory in new[]
        {
            ApplicationDirectory,
            FallbackDirectory,
            Path.Combine( Path.GetTempPath(), "BookProof", "CrashReports" )
        }.Distinct( StringComparer.Ordinal ) )
        {
            try
            {
                if ( string.IsNullOrWhiteSpace( directory ) || !Path.IsPathRooted( directory ) )
                    continue;
                Directory.CreateDirectory( directory );
                var path = Path.Combine( directory, name );
                WriteReportFile( path, text, FileMode.CreateNew );
                Volatile.Write( ref _lastReportPath, path );
                WriteError( CrashReportText.Title( terminating ) + ": " + path );
                return path;
            }
            catch ( Exception )
            { /* Try the next local directory without hiding the original failure. */
            }
        }
        WriteError( text );
        return null;
    }

    /// <summary>Replaces a repeated error's report with its current occurrences; a failed rewrite keeps the earlier report.</summary>
    private static void Rewrite( RepeatedError repeated )
    {
        try
        {
            var count = repeated.Count;
            var text = CrashReportText.Create( repeated.First, repeated.Origin, false, repeated.FirstOccurrence, ApplicationVersion, repeated.Occurrences );
            var pending = repeated.Path + PendingRewriteSuffix;
            WriteReportFile( pending, text, FileMode.Create );
            File.Move( pending, repeated.Path, true );
            repeated.Written( count );
        }
        catch ( Exception )
        { /* The earlier report stays; its count is written again at the next rewrite or at exit. */
        }
    }

    private static void WriteReportFile( string path, string text, FileMode mode )
    {
        using var stream = new FileStream( path, mode, FileAccess.Write, FileShare.Read );
        stream.Write( new UTF8Encoding( false ).GetBytes( text ) );
        stream.Flush( true );
    }

    private static string ApplicationVersion
    {
        get
        {
            var assembly = typeof( App ).Assembly;
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString() ?? "Unknown";
        }
    }

    private static void WriteError( string message )
    {
        try
        {
            Console.Error.WriteLine( message );
        }
        catch ( Exception )
        { /* There may be no console during shutdown. */
        }
    }
}
