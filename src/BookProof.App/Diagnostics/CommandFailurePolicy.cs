using System.Xml;

namespace Vipl.BookProof.App.Diagnostics;

internal interface ICrashReports
{
    string? Record( Exception exception, string origin );
}

internal sealed class LocalCrashReports : ICrashReports
{
    public string? Record( Exception exception, string origin ) => CrashReporting.Record( exception, origin, false );
}

/// <summary>One classification and reporting policy for commands and asynchronous workspace operations.</summary>
internal sealed class CommandFailurePolicy( ICrashReports reports )
{
    internal static bool IsExpected( Exception error ) => error is InvalidDataException or IOException or UnauthorizedAccessException or
        XmlException or System.Text.DecoderFallbackException or System.Text.RegularExpressions.RegexParseException or
        System.Text.RegularExpressions.RegexMatchTimeoutException or BookOperationRefusedException or OperationCanceledException;

    internal string? Describe( Exception error, string operation, string? expectedContext = null )
    {
        if ( error is OperationCanceledException )
            return null;
        if ( IsExpected( error ) )
        {
            return expectedContext is null ? UiText.Format( UiText.CommandFailedMessage, operation, error.Message ) : UiText.Format( expectedContext, error.Message );
        }

        var report = reports.Record( error, "Workspace operation: " + operation );
        return report is null ? UiText.Format( UiText.UnexpectedCommandFailureWithoutReport, operation ) :
            UiText.Format( UiText.UnexpectedCommandFailureWithReport, operation, report );
    }
}
