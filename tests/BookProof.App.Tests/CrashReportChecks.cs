using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Vipl.BookProof.App.Tests;

internal static class CrashReportChecks
{
    internal static int Probe( string[] args )
    {
        CrashReporting.ApplicationDirectory = args[ 2 ];
        CrashReporting.FallbackDirectory = args[ 3 ];
        return CrashReporting.Run( () =>
        {
            switch ( args[ 1 ] )
            {
                case "startup":
                    throw new InvalidOperationException( "Crash probe startup", new ArgumentException( "Probe inner cause" ) );
                case "thread":
                    new Thread( () => throw new InvalidOperationException( "Crash probe background thread" ) ).Start();
                    Thread.Sleep( 10000 );
                    throw new TimeoutException( "Unhandled thread did not terminate." );
                case "ui":
                    App.ConfigureFonts( AppBuilder.Configure<App>().UseHeadless( new AvaloniaHeadlessPlatformOptions() ) ).SetupWithoutStarting();
                    Dispatcher.UIThread.Post( () => throw new InvalidOperationException( "Crash probe dispatcher" ), DispatcherPriority.Send );
                    Dispatcher.UIThread.RunJobs();
                    throw new CheckFailedException( "Dispatcher failure did not propagate." );
                case "task":
                    AbandonFaultedTask();
                    var timer = Stopwatch.StartNew();
                    while ( CrashReporting.LastReportPath is null && timer.Elapsed < TimeSpan.FromSeconds( 5 ) )
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        Thread.Sleep( 10 );
                    }
                    if ( CrashReporting.LastReportPath is null )
                    {
                        throw new CheckFailedException( "Unobserved task was not reported." );
                    }

                    break;
            }
        } );
    }

    [ MethodImpl( MethodImplOptions.NoInlining ) ]
    private static void AbandonFaultedTask()
    {
        var task = Task.Run( () => throw new InvalidOperationException( "Crash probe unobserved task" ) );
        ( ( IAsyncResult ) task ).AsyncWaitHandle.WaitOne();
    }

    internal static void Check( string scenario, string root, bool blockedPrimary = false )
    {
        var directory = Path.Combine( root, "crash-" + scenario + ( blockedPrimary ? "-fallback" : "" ) );
        Directory.CreateDirectory( directory );
        var primary = Path.Combine( directory, "app" );
        var fallback = Path.Combine( directory, "fallback" );
        if ( blockedPrimary )
        {
            File.WriteAllText( primary, "This file blocks the application directory." );
        }

        var executable = Environment.ProcessPath ?? throw new InvalidOperationException( "Missing process executable." );
        var arguments = new List<string>();
        if ( Path.GetFileNameWithoutExtension( executable ).Equals( "dotnet", StringComparison.OrdinalIgnoreCase ) )
        {
            // TD-75 (#621): the entry assembly is found beside the host instead of through Assembly.Location, which a
            // single-file host leaves empty.
            arguments.Add( Path.Combine( AppContext.BaseDirectory, Assembly.GetExecutingAssembly().GetName().Name + ".dll" ) );
        }

        arguments.AddRange( [ "--crash-probe", scenario, primary, fallback ] );
        var start = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        if ( !OperatingSystem.IsWindows() )
        {
            start.FileName = "/bin/sh";
            start.ArgumentList.Add( "-c" );
            start.ArgumentList.Add( "ulimit -c 0; exec \"$@\"" );
            start.ArgumentList.Add( "BookProof crash test" );
            start.ArgumentList.Add( executable );
        }
        foreach ( var argument in arguments )
        {
            start.ArgumentList.Add( argument );
        }

        start.Environment[ "DOTNET_DbgEnableMiniDump" ] = "0";
        using var process = Process.Start( start ) ?? throw new CheckFailedException( "Could not start the crash probe." );
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if ( !process.WaitForExit( 15000 ) )
        {
            process.Kill( true );
            throw new TimeoutException( "Crash probe timed out: " + scenario );
        }
        // A faulted task the application survives is a recovered error, not a crash.
        var files = Directory.GetFiles( blockedPrimary ? fallback : primary, scenario == "task" ? "BookProof-error-*.txt" : "BookProof-crash-*.txt" );
        if ( files.Length != 1 )
        {
            throw new CheckFailedException( $"Expected one crash report for {scenario}; got {files.Length}. {error.GetAwaiter().GetResult()}" );
        }

        var report = File.ReadAllText( files[ 0 ] );
        foreach ( var expected in new[]
        {
            "Application version: 0.3.0",
            "OS:",
            "Runtime:",
            "Process architecture:",
            "System.InvalidOperationException",
            "Crash probe"
        } )
        {
            if ( !report.Contains( expected, StringComparison.Ordinal ) )
            {
                throw new CheckFailedException( "Crash report is missing " + expected );
            }
        }

        switch ( scenario )
        {
            case "startup" when !report.Contains( "Probe inner cause" ) || !report.Contains( "CrashReportChecks" ):
                throw new CheckFailedException( "Missing inner exception or stack trace." );
            case "ui" when !report.Contains( "Origin: Avalonia UI dispatcher" ):
                throw new CheckFailedException( "Dispatcher hook did not record the failure." );
            case "thread" when !report.Contains( "Origin: AppDomain unhandled exception" ):
                throw new CheckFailedException( "Background thread hook did not record the failure." );
        }

        if ( scenario == "task" ? process.ExitCode != 0 || !report.Contains( "Process terminating: False" ) : process.ExitCode == 0 )
        {
            throw new CheckFailedException( "Unexpected crash probe exit state: " + scenario + " " + process.ExitCode );
        }

        output.GetAwaiter().GetResult();
    }
}
