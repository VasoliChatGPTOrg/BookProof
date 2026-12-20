using System.Runtime.CompilerServices;
using System.Text;

namespace Vipl.BookProof.Shell.Diagnostics;

/// <summary>
/// Last-chance local reporting. Terminating failures write crash reports; failures the application recovered from write
/// error reports grouped by <see cref="RepeatedErrorReports"/>. Reporting failures must never replace the original exception.
/// </summary>
public sealed class DiagnosticReports( Func<string> version, Func<IEnumerable<string>> directories ) : ICrashReports
{
    private const string CrashReportPrefix = "BookProof-crash-";
    private const string ErrorReportPrefix = "BookProof-error-";

    /// <summary>A rewritten report is written beside the current one first, so a failed rewrite keeps the earlier report.</summary>
    private const string PendingRewriteSuffix = ".pending";

    private sealed record SavedReport( string Path, bool Terminating );

    private readonly Lock _gate = new();
    private readonly ConditionalWeakTable<Exception, SavedReport> _reports = new();
    private readonly RepeatedErrorReports _repeats = new();
    private string? _lastReportPath;

    public string? LastReportPath => Volatile.Read( ref _lastReportPath );

    string? ICrashReports.Record( Exception exception, string origin ) => Record( exception, origin, false );

    public string? Record( Exception exception, string origin, bool terminating )
    {
        try
        {
            lock ( _gate )
            {
                // One exception may reach several handlers; only its escalation to a terminating failure writes again.
                if ( _reports.TryGetValue( exception, out var previous ) && ( previous.Terminating || !terminating ) )
                    return previous.Path;
                var path = terminating ? WriteCrashReport( exception, origin ) : RecordRecoveredError( exception, origin );
                if ( path is not null )
                {
                    _reports.AddOrUpdate( exception, new( path, terminating ) );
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
    public void WriteRepeatedErrors()
    {
        try
        {
            lock ( _gate )
            {
                foreach ( var repeated in _repeats.Unwritten )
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

    private string? WriteCrashReport( Exception exception, string origin )
    {
        var now = DateTimeOffset.UtcNow;
        return WriteNewReport( CrashReportPrefix, now, CrashReportText.Create( exception, origin, true, now, version() ), true );
    }

    private string? RecordRecoveredError( Exception exception, string origin )
    {
        var now = DateTimeOffset.UtcNow;
        var signature = exception.ToString();
        if ( _repeats.Find( origin, signature ) is { } repeated )
        {
            if ( repeated.Recur( now ) )
            {
                Rewrite( repeated );
            }

            Volatile.Write( ref _lastReportPath, repeated.Path );
            return repeated.Path;
        }

        var text = CrashReportText.Create( exception, origin, false, now, version(), new( 1, now, now ) );
        var path = WriteNewReport( ErrorReportPrefix, now, text, false );
        if ( path is not null )
        {
            _repeats.Add( signature, new( exception, origin, path, now ) );
        }

        return path;
    }

    private string? WriteNewReport( string prefix, DateTimeOffset now, string text, bool terminating )
    {
        var name = $"{prefix}{now:yyyyMMdd-HHmmss-fff}-{Environment.ProcessId}-{Guid.NewGuid():N}.txt";
        foreach ( var directory in directories().Distinct( StringComparer.Ordinal ) )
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
    private void Rewrite( RepeatedError repeated )
    {
        try
        {
            var count = repeated.Count;
            var text = CrashReportText.Create( repeated.First, repeated.Origin, false, repeated.FirstOccurrence, version(), repeated.Occurrences );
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
