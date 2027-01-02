using System.Runtime.CompilerServices;
using Vipl.BookProof.Shell.Diagnostics;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed class DiagnosticReportsTests
{
    // #651 and #63: a command and a dispatcher may see the same failure. Only escalation needs another file.
    [ Fact ]
    public void GroupsRecoveredFailuresUntilEscalation()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            DiagnosticReports reports = new( () => "1.2.3", () => [ directory.FullName ] );
            ICrashReports commands = reports;
            var first = new InvalidOperationException( "failure" );
            var path = commands.Record( first, "operation" );
            Assert.NotNull( path );
            Assert.Equal( path, reports.Record( first, "other handler", false ) );
            Assert.Equal( path, commands.Record( new InvalidOperationException( "failure" ), "operation" ) );
            Assert.Equal( path, commands.Record( new InvalidOperationException( "failure" ), "operation" ) );
            reports.WriteRepeatedErrors();
            Assert.Contains( "Occurrences: 3", File.ReadAllText( path ), StringComparison.Ordinal );
            var fatal = reports.Record( first, "dispatcher", true );
            Assert.NotNull( fatal );
            Assert.NotEqual( path, fatal );
            Assert.Equal( fatal, reports.LastReportPath );
            Assert.Equal( fatal, commands.Record( first, "operation" ) );
            Assert.Equal( 2, directory.GetFiles().Length );
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #716. A counted report must survive the first exception without keeping the objects in its Data alive.
    [ Fact ]
    public void RepeatedReportsReleaseExceptionData()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            DiagnosticReports reports = new( () => "1", () => [ directory.FullName ] );
            var ( path, payload ) = RecordFirst( reports );
            // #675. A short weak reference clears on collection, independently of unrelated finalizers.
            GC.Collect();
            Assert.False( payload.IsAlive );
            Assert.Equal( path, reports.Record( new InvalidOperationException( "repeat" ), "operation", false ) );
            var text = File.ReadAllText( path );
            Assert.Contains( "Occurrences: 2", text, StringComparison.Ordinal );
            Assert.DoesNotContain( AppContext.BaseDirectory, text, StringComparison.Ordinal );
        }
        finally
        {
            directory.Delete( true );
        }
    }

    [ MethodImpl( MethodImplOptions.NoInlining ) ]
    private static ( string Path, WeakReference Payload ) RecordFirst( DiagnosticReports reports )
    {
        var error = new InvalidOperationException( "repeat" );
        var payload = new object();
        error.Data[ "document" ] = payload;
        var path = reports.Record( error, "operation", false );
        Assert.NotNull( path );
        return ( path, new( payload ) );
    }

    // Issue #95 (docs/CRASH-REPORTS.md): a report is read by people and by tools, so its fields keep their names and order, its time is
    // UTC and the exception text is complete. Moved here from GuiSuite.ConfigurationAndStatus (#667).
    [ Fact( DisplayName = "Interpolated crash reports preserve field names, round-trip UTC and exact exception text" ) ]
    public void WritesExactReports()
    {
        DateTimeOffset now = new( 2026, 11, 18, 0, 1, 2, TimeSpan.Zero );
        InvalidOperationException error = new( "Mixed lines\r\nnext\nlast", new ArgumentException( "Inner cause" ) );
        var text = CrashReportText.Create( error, "Test origin", true, now, "1.2.3.4" );
        Assert.StartsWith( Lines( "BookProof crash report" ), text, StringComparison.Ordinal );
        Assert.Contains( Lines( $"UTC: {now:O}" ), text, StringComparison.Ordinal );
        Assert.Contains( Lines( "Application version: 1.2.3.4", "Origin: Test origin", "Process terminating: True" ), text, StringComparison.Ordinal );
        Assert.EndsWith( Lines( "Exception and inner exceptions:", error.ToString() ), text, StringComparison.Ordinal );
        return;

        static string Lines( params string[] lines ) => string.Concat( lines.Select( line => line + Environment.NewLine ) );
    }

    // #651: expected failures and cancellations must never need a filesystem or a process-level exception handler.
    [ Fact ]
    public void HandlesExpectedFailuresWithoutReports()
    {
        DiagnosticReports reports = new( () => "1", () => [] );
        CommandFailurePolicy policy = new( reports );
        Assert.Null( policy.Describe( new OperationCanceledException(), "open" ) );
        Assert.Contains( "missing", policy.Describe( new IOException( "missing" ), "open" ), StringComparison.Ordinal );
        Assert.Null( reports.LastReportPath );
    }
}
