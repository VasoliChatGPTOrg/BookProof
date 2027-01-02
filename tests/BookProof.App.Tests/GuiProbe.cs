using System.Diagnostics;

namespace Vipl.BookProof.App.Tests;

// #621 and #733. Launch the same test assembly for checks that must start with fresh process state.
internal static class GuiProbe
{
    internal static ( int ExitCode, string Output, string Error ) Run( string directory, bool crash, params string[] args )
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException( "Missing process executable." );
        var arguments = new List<string>();
        if ( Path.GetFileNameWithoutExtension( executable ).Equals( "dotnet", StringComparison.OrdinalIgnoreCase ) )
        {
            // TD-75 (#621): the entry assembly is found beside the host instead of through Assembly.Location, which a
            // single-file host leaves empty.
            arguments.Add( Path.Combine( AppContext.BaseDirectory, Assembly.GetExecutingAssembly().GetName().Name + ".dll" ) );
        }

        arguments.AddRange( args );
        var start = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            RedirectStandardOutput = true
        };
        if ( crash && !OperatingSystem.IsWindows() )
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
        using var process = Process.Start( start ) ?? throw new CheckFailedException( "Could not start the test process." );
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if ( !process.WaitForExit( crash ? 15000 : 60000 ) )
        {
            process.Kill( true );
            throw new TimeoutException( "Test process timed out: " + args[ 0 ] );
        }
        return ( process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult() );
    }
}
