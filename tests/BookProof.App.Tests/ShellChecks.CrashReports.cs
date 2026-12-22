
namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // Issue #95 (QUALITY-11): startup, UI dispatcher and managed background failures are captured in a local crash report.
    [ AvaloniaTheory( DisplayName = "Crash report captures failures in a child process" ) ]
    [ InlineData( "startup" ), InlineData( "ui" ), InlineData( "thread" ), InlineData( "task" ) ]
    public void CrashReportCapturesFailures( string scenario ) => CrashReportChecks.Check( scenario, TempDirectory );
}
