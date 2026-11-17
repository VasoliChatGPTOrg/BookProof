using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Threading;

namespace BookProof.App;

/// <summary>Last-chance local reporting. Reporting failures must never replace the original exception.</summary>
internal static class CrashReporting
{
    private sealed record SavedReport( string Path );
    private static readonly object Gate = new( );
    private static readonly ConditionalWeakTable<Exception, SavedReport> Reports = new( );
    private static int _installed, _dispatcherInstalled;
    private static string? _lastReportPath;
    internal static string ApplicationDirectory
    {
        get; set;
    } = FindApplicationDirectory( );
    internal static string FallbackDirectory
    {
        get; set;
    } = Path.Combine(
        Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "CrashReports" );
    internal static string? LastReportPath=>Volatile.Read( ref _lastReportPath );

    private static string FindApplicationDirectory( )
    {
        var directory = new DirectoryInfo( AppContext.BaseDirectory );
        if ( OperatingSystem.IsMacOS( ) && directory.Name == "MacOS" && directory.Parent?.Name == "Contents" &&
            directory.Parent.Parent is { } bundle && bundle.Name.EndsWith( ".app", StringComparison.OrdinalIgnoreCase ) )
            return bundle.Parent?.FullName ?? AppContext.BaseDirectory;
        return AppContext.BaseDirectory;
    }

    internal static int Run( Action start )
    {
        try
        {
            Install( );
            start( );
            return 0;
        }
        catch ( Exception exception )
        {
            Record( exception, "Main entry point", true );
            return 1;
        }
    }

    internal static void Install( )
    {
        if ( Interlocked.Exchange( ref _installed, 1 ) != 0 )
            return;
        AppDomain.CurrentDomain.UnhandledException += ( _, args )=>Record(
            args.ExceptionObject as Exception ?? new Exception( "Unhandled non-Exception object: " + args.ExceptionObject ),
            "AppDomain unhandled exception", args.IsTerminating );
        TaskScheduler.UnobservedTaskException += ( _, args )=>Record( args.Exception, "Unobserved task exception", false );
    }

    internal static void InstallDispatcher( )
    {
        Install( );
        if ( Interlocked.Exchange( ref _dispatcherInstalled, 1 ) != 0 )
            return;
        Dispatcher.UIThread.UnhandledException += ( _, args )=>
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
                if ( Reports.TryGetValue( exception, out var previous ) )
                    return previous.Path;
                var now = DateTimeOffset.UtcNow;
                var assembly = typeof( App ).Assembly;
                var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>( )?.InformationalVersion
                    ?? assembly.GetName( ).Version?.ToString( ) ?? "Unknown";
                var text = new StringBuilder( )
                    .AppendLine( "BookProof crash report" )
                    .AppendLine( "UTC: " + now.ToString( "O" ) )
                    .AppendLine( "Application version: " + version )
                    .AppendLine( "Origin: " + origin )
                    .AppendLine( "Process terminating: " + terminating )
                    .AppendLine( "OS: " + RuntimeInformation.OSDescription )
                    .AppendLine( "OS architecture: " + RuntimeInformation.OSArchitecture )
                    .AppendLine( "Process architecture: " + RuntimeInformation.ProcessArchitecture )
                    .AppendLine( "Runtime: " + RuntimeInformation.FrameworkDescription )
                    .AppendLine( "Process ID: " + Environment.ProcessId )
                    .AppendLine( "Managed thread ID: " + Environment.CurrentManagedThreadId )
                    .AppendLine( "Application directory: " + AppContext.BaseDirectory )
                    .AppendLine( ).AppendLine( "Exception and inner exceptions:" )
                    .AppendLine( exception.ToString( ) ).ToString( );
                var name = $"BookProof-crash-{now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}-{Guid.NewGuid( ):N}.txt";
                foreach ( var directory in new[ ]
                {
                    ApplicationDirectory,
                    FallbackDirectory,
                    Path.Combine( Path.GetTempPath( ), "BookProof", "CrashReports" )
                }.Distinct( StringComparer.Ordinal ) )
                {
                    try
                    {
                        if ( string.IsNullOrWhiteSpace( directory ) || ! Path.IsPathRooted( directory ) )
                            continue;
                        Directory.CreateDirectory( directory );
                        var path = Path.Combine( directory, name );
                        using ( var stream = new FileStream( path, FileMode.CreateNew, FileAccess.Write, FileShare.Read ) )
                        {
                            var bytes = new UTF8Encoding( false ).GetBytes( text );
                            stream.Write( bytes );
                            stream.Flush( true );
                        }
                        Reports.Add( exception, new( path ) );
                        Volatile.Write( ref _lastReportPath, path );
                        WriteError( "BookProof crash report: " + path );
                        return path;
                    }
                    catch ( Exception )
                    { /* Try the next local directory without hiding the original failure. */
                    }
                }
                WriteError( text );
                return null;
            }
        }
        catch ( Exception )
        {
            WriteError( "BookProof could not write a crash report." );
            return null;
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
