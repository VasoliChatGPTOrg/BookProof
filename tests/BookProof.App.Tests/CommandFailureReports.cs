namespace Vipl.BookProof.App.Tests;

/// <summary>Exercises the production local crash writer in a temporary directory and restores its process settings.</summary>
internal sealed class CommandFailureReports : ICrashReports, IDisposable
{
    private readonly string _application = CrashReporting.ApplicationDirectory;
    private readonly string _fallback = CrashReporting.FallbackDirectory;
    private readonly ICrashReports _local = CrashReporting.Reports;

    internal List<( Exception Error, string Origin, string? Path )> Items { get; } = [];

    internal CommandFailureReports( string directory )
    {
        CrashReporting.ApplicationDirectory = Path.Combine( directory, "command-reports" );
        CrashReporting.FallbackDirectory = Path.Combine( directory, "command-reports-fallback" );
    }

    public string? Record( Exception exception, string origin )
    {
        var path = _local.Record( exception, origin );
        Items.Add( ( exception, origin, path ) );
        return path;
    }

    public void Dispose()
    {
        CrashReporting.ApplicationDirectory = _application;
        CrashReporting.FallbackDirectory = _fallback;
    }
}
