using Vipl.BookProof.BookModel.Localization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Diagnostics;

public interface ICrashReports
{
    string? Record( Exception exception, string origin );
}

/// <summary>One classification and reporting policy for commands and asynchronous workspace operations.</summary>
public sealed class CommandFailurePolicy( ICrashReports reports )
{
    public static bool IsExpected( Exception error ) => error is InvalidDataException or IOException or UnauthorizedAccessException or
        XmlException or DecoderFallbackException or RegexParseException or
        RegexMatchTimeoutException or BookOperationRefusedException or OperationCanceledException;

    public string? Describe( Exception error, string operation, string? expectedContext = null )
    {
        if ( error is OperationCanceledException )
            return null;
        if ( IsExpected( error ) )
        {
            return expectedContext is null ? ControlsText.Format( ShellText.CommandFailedMessage, operation, FailureReason.Of( error ) ) : ControlsText.Format( expectedContext, FailureReason.Of( error ) );
        }

        var report = reports.Record( error, "Workspace operation: " + operation );
        return report is null ? ControlsText.Format( ShellText.UnexpectedCommandFailureWithoutReport, operation ) :
            ControlsText.Format( ShellText.UnexpectedCommandFailureWithReport, operation, report );
    }
}
