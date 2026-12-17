using System.Runtime.InteropServices;

namespace Vipl.BookProof.Shell.Diagnostics;

/// <summary>How often a recovered error recurred: its count and the times of its first and latest occurrence.</summary>
internal sealed record ReportOccurrences( int Count, DateTimeOffset First, DateTimeOffset Last );

/// <summary>Stable English diagnostic field names, independent of UI localization.</summary>
public static class CrashReportText
{
    private const string CrashTitle = "BookProof crash report";
    private const string RecoveredErrorTitle = "BookProof error report";
    private const string Utc = "UTC";
    private const string Version = "Application version";
    private const string Origin = "Origin";
    private const string Terminating = "Process terminating";
    private const string OperatingSystem = "OS";
    private const string OsArchitecture = "OS architecture";
    private const string ProcessArchitecture = "Process architecture";
    private const string Runtime = "Runtime";
    private const string ProcessId = "Process ID";
    private const string ManagedThreadId = "Managed thread ID";
    private const string ApplicationDirectory = "Application directory";
    private const string ExceptionHeading = "Exception and inner exceptions:";
    private const string Occurrences = "Occurrences";
    private const string FirstOccurrence = "First occurrence UTC";
    private const string LastOccurrence = "Last occurrence UTC";

    /// <summary>A crash report records a terminating failure; an error report records one the application recovered from.</summary>
    internal static string Title( bool terminating ) => terminating ? CrashTitle : RecoveredErrorTitle;

    public static string Create( Exception exception, string origin, bool terminating, DateTimeOffset now, string version ) =>
        Create( exception, origin, terminating, now, version, null );

    internal static string Create( Exception exception, string origin, bool terminating, DateTimeOffset now, string version, ReportOccurrences? occurrences ) => $"""
        {Title( terminating )}
        {Utc}: {now:O}
        {Version}: {version}
        {Origin}: {origin}
        {Terminating}: {terminating}
        {OperatingSystem}: {RuntimeInformation.OSDescription}
        {OsArchitecture}: {RuntimeInformation.OSArchitecture}
        {ProcessArchitecture}: {RuntimeInformation.ProcessArchitecture}
        {Runtime}: {RuntimeInformation.FrameworkDescription}
        {ProcessId}: {Environment.ProcessId}
        {ManagedThreadId}: {Environment.CurrentManagedThreadId}
        {ApplicationDirectory}: {AppContext.BaseDirectory}{OccurrenceLines( occurrences )}

        {ExceptionHeading}
        """.ReplaceLineEndings( Environment.NewLine ) + Environment.NewLine + exception + Environment.NewLine;

    private static string OccurrenceLines( ReportOccurrences? occurrences ) => occurrences is null ? "" : $"""

        {Occurrences}: {occurrences.Count}
        {FirstOccurrence}: {occurrences.First:O}
        {LastOccurrence}: {occurrences.Last:O}
        """;
}
