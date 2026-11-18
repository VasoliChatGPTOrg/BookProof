using System.Runtime.InteropServices;

namespace BookProof.App.Diagnostics;

/// <summary>Stable English diagnostic field names, independent of UI localization.</summary>
internal static class CrashReportText
{
    private const string Title = "BookProof crash report";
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

    internal static string Create( Exception exception, string origin, bool terminating, DateTimeOffset now, string version ) => $"""
        {Title}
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
        {ApplicationDirectory}: {AppContext.BaseDirectory}

        {ExceptionHeading}
        """.ReplaceLineEndings( Environment.NewLine ) + Environment.NewLine + exception + Environment.NewLine;
}
