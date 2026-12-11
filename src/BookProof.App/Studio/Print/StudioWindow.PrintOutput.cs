using System.Diagnostics;

namespace Vipl.BookProof.App;

// The output of the Print workspace (#418, #461, #596): the PDF of the print the preview shows, its preflight, the report
// of that preflight and its diagnostics. Each reads the revision with its drafts and the project's profile; none changes them.
public sealed partial class StudioWindow
{
    // Session: kept, an export captures its session when it starts and writes only what it captured.
    private readonly LatestOperation _printOutput = new();

    /// <summary>
    /// The print of the revision as it stands now: the one the preview shows when that is current, otherwise a new one laid
    /// out in the background. Null when the work was replaced, the window closed or the print inputs changed meanwhile.
    /// </summary>
    private async Task<( PrintArtifacts Print, PrintProfile Profile )?> CurrentPrintAsync()
    {
        var session = Session;
        var profile = PrintSettings.Profile;
        var source = PrintSourceStamp();
        if ( PrintPreviewOffered && source == _printPreviewSource )
        {
            await PrintPreviewTask;
            if ( !_closed && source == _printPreviewSource && source == PrintSourceStamp() && PrintPreview is { Stale: false, Artifacts: { } shown } )
                return ( shown, profile );
        }

        if ( _closed || !ReferenceEquals( Session, session ) )
            return null;
        if ( source != PrintSourceStamp() )
        {
            GlobalStatus.Text = UiText.PrintOutputSourceChanged;
            return null;
        }

        PrintArtifacts? print = null;
        GlobalStatus.Text = UiText.PrintOutputPreparing;
        await _printOutput.RunAsync( async work =>
        {
            var snapshot = await session.CaptureRevisionWithDraftsAsync( work.Token );
            var rendered = await PrintEngine.RenderAsync( snapshot, profile, work.Token );
            if ( !work.IsCurrent || _closed || !ReferenceEquals( Session, session ) )
                return;
            if ( source != PrintSourceStamp() )
            {
                GlobalStatus.Text = UiText.PrintOutputSourceChanged;
                return;
            }
            print = rendered;
        } );
        return print is null ? null : ( print, profile );
    }

    /// <summary>The preflight of the current print for the surface the preview shows; null with the reason in the status when there is no print.</summary>
    private async Task<PrintPreflightReport?> PreflightPrintAsync()
    {
        if ( Refused( PrintPreviewUnavailable() ) )
            return null;
        try
        {
            return await CurrentPrintAsync() is { } current ? PrintPreflightReport.Create( current.Print, current.Profile, PrintPreview.View.Surface ) : null;
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            GlobalStatus.Text = UiText.Format( UiText.PrintPreviewFailed, error.Message );
            return null;
        }
    }

    private async Task RunPrintOutputCommandAsync( PrintOutputCommand command )
    {
        switch ( command )
        {
            case PrintOutputCommand.ExportPdf:
                if ( await SaveLivePathAsync( FilePatterns.PrintPdfFileName( Session.Project.After?.Name ), FilePatterns.Pdf ) is { } pdf && !_closed )
                {
                    await ExportPrintPdfToAsync( pdf );
                }

                break;
            case PrintOutputCommand.Preflight:
                if ( await PreflightPrintAsync() is not { } report || _closed )
                    break;

                var choice = await Dialogs.PrintPreflightAsync( this, report );
                if ( choice.Action == PrintPreflightAction.SaveReport )
                {
                    await SavePrintReportAsync( report );
                }
                else if ( choice.Action == PrintPreflightAction.SaveDiagnostics && await SaveLivePathAsync( FilePatterns.PrintDiagnosticsFileName, FilePatterns.PrintDiagnosticsPattern ) is { } path
                                                                             && !_closed )
                {
                    await ExportPrintDiagnosticsToAsync( path, choice.IncludesBookText, report );
                }

                break;
            case PrintOutputCommand.Report:
                await SavePrintReportAsync( null );
                break;
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>
    /// Writes the PDF the preview's surface shows: the pages of the book, or the sides of its sheets. A print that cannot
    /// be written as stated is refused with its reasons and the destination stays as it was.
    /// </summary>
    internal async Task ExportPrintPdfToAsync( string path )
    {
        if ( await PreflightPrintAsync() is not { } report || _closed )
            return;
        if ( !report.CanWrite )
        {
            GlobalStatus.Text = UiText.Format( UiText.PrintPdfNotExported, report.Blocking );
            return;
        }

        if ( !await WritePrintOutputAsync( () => Storage.WritePrintPdfAsync( report.Pdf, path, ProtectedFileInputs() ), UiText.PrintPdfNotExported ) )
            return;
        var written = UiText.Format( report.Surface == PrintPreviewSurface.Sheets ? UiText.PrintPdfExportedSheets : UiText.PrintPdfExportedPages, report.OutputPages, Path.GetFileName( path ) );
        GlobalStatus.Text = report.Warnings == 0 ? written : written + " " + UiText.Format( UiText.PrintOutputWarnings, report.Warnings );
    }

    private async Task SavePrintReportAsync( PrintPreflightReport? report )
    {
        if ( await SaveLivePathAsync( FilePatterns.PrintReportFileName, FilePatterns.PrintReportPattern ) is { } path && !_closed )
        {
            await ExportPrintReportToAsync( path, report );
        }
    }

    /// <summary>Writes the preflight of the current print as text.</summary>
    internal async Task ExportPrintReportToAsync( string path, PrintPreflightReport? report = null )
    {
        report ??= await PreflightPrintAsync();
        if ( report is null || _closed )
            return;
        if ( await WritePrintOutputAsync( () => Storage.WritePrintReportAsync( report.ToText(), path, ProtectedFileInputs() ), UiText.PrintReportNotExported ) )
        {
            GlobalStatus.Text = UiText.Format( UiText.PrintReportExported, Path.GetFileName( path ) );
        }
    }

    /// <summary>
    /// Writes the diagnostics of the current print (#596): without the book's text unless the user included it, with the
    /// stages <c>debugStages</c> kept and the detail <c>verbose</c> asks for.
    /// </summary>
    internal async Task ExportPrintDiagnosticsToAsync( string path, bool includesBookText, PrintPreflightReport? report = null )
    {
        report ??= await PreflightPrintAsync();
        if ( report is null || _closed )
            return;
        if ( await WritePrintOutputAsync( () => Storage.WritePrintDiagnosticsAsync( report.Diagnostics( includesBookText ), path, ProtectedFileInputs() ), UiText.PrintDiagnosticsNotExported ) )
        {
            GlobalStatus.Text = UiText.Format( UiText.PrintDiagnosticsExported, Path.GetFileName( path ) );
        }
    }

    /// <summary>Writes one output file; a refused or failed write is explained in the status and reported as false.</summary>
    private async Task<bool> WritePrintOutputAsync( Func<Task> write, string failureFormat )
    {
        try
        {
            await write();
            return true;
        }
        catch ( Exception refused ) when ( refused is BookOperationRefusedException or InvalidDataException or IOException or UnauthorizedAccessException )
        {
            GlobalStatus.Text = UiText.Format( failureFormat, refused.Message );
            return false;
        }
    }
}
