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
