namespace Vipl.BookProof.App;

// The output of the Print workspace (#418, #461): the PDF of the print the preview shows, its preflight and the report
// of that preflight. Each reads the revision with its drafts and the project's profile; none changes them.
public sealed partial class StudioWindow
{
    private readonly LatestOperation _printOutput = new();

    /// <summary>
    /// The print of the revision as it stands now: the one the preview shows when that is current, otherwise a new one laid
    /// out in the background. Null when the work was replaced, the window closed or the session changed meanwhile.
    /// </summary>
    private async Task<( PrintArtifacts Print, PrintProfile Profile )?> CurrentPrintAsync()
    {
        var session = Session;
        var profile = PrintSettings.Profile;
        var source = PrintSourceStamp();
        if ( PrintPreviewOffered && source == _printPreviewSource )
        {
            await PrintPreviewTask.ConfigureAwait(false);
            if ( !_closed && source == _printPreviewSource && source == PrintSourceStamp() && PrintPreview is { Stale: false, Artifacts: { } shown } )
                return ( shown, profile );
        }

        PrintArtifacts? print = null;
        GlobalStatus.Text = UiText.PrintOutputPreparing;
        await _printOutput.RunAsync( async work =>
        {
            var snapshot = await session.CaptureRevisionWithDraftsAsync( work.Token ).ConfigureAwait(false);
            var rendered = await PrintEngine.RenderAsync( snapshot, profile, work.Token ).ConfigureAwait(false);
            if ( work.IsCurrent && !_closed && ReferenceEquals( Session, session ) )
            {
                print = rendered;
            }
        } ).ConfigureAwait(false);
        return print is null ? null : ( print, profile );
    }

    /// <summary>The preflight of the current print for the surface the preview shows; null with the reason in the status when there is no print.</summary>
    internal async Task<PrintPreflightReport?> PreflightPrintAsync()
    {
        if ( Refused( PrintPreviewUnavailable() ) )
            return null;
        try
        {
            return await CurrentPrintAsync().ConfigureAwait(false) is { } current ? PrintPreflightReport.Create( current.Print, current.Profile, PrintPreview.View.Surface ) : null;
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
                if ( await SaveLivePathAsync( FilePatterns.PrintPdfFileName( Session.Project.After?.Name ), FilePatterns.Pdf ).ConfigureAwait(false) is { } pdf && !_closed )
                {
                    await ExportPrintPdfToAsync( pdf ).ConfigureAwait(false);
                }

                break;
            case PrintOutputCommand.Preflight:
                if ( await PreflightPrintAsync().ConfigureAwait(false) is { } report && !_closed && await Dialogs.PrintPreflightAsync( this, report ).ConfigureAwait(false) )
                {
                    await SavePrintReportAsync( report ).ConfigureAwait(false);
                }

                break;
            default:
                await SavePrintReportAsync( null ).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>
    /// Writes the PDF the preview's surface shows: the pages of the book, or the sides of its sheets. A print that cannot
    /// be written as stated is refused with its reasons and the destination stays as it was.
    /// </summary>
    internal async Task ExportPrintPdfToAsync( string path )
    {
        if ( await PreflightPrintAsync().ConfigureAwait(false) is not { } report || _closed )
            return;
        if ( !report.CanWrite )
        {
            GlobalStatus.Text = UiText.Format( UiText.PrintPdfNotExported, report.Blocking );
            return;
        }

        if ( !await WritePrintOutputAsync( () => Storage.WritePrintPdfAsync( report.Pdf, path, ProtectedFileInputs() ), UiText.PrintPdfNotExported ).ConfigureAwait(false) )
            return;
        var written = UiText.Format( report.Surface == PrintPreviewSurface.Sheets ? UiText.PrintPdfExportedSheets : UiText.PrintPdfExportedPages, report.OutputPages, Path.GetFileName( path ) );
        GlobalStatus.Text = report.Warnings == 0 ? written : written + " " + UiText.Format( UiText.PrintOutputWarnings, report.Warnings );
    }

    private async Task SavePrintReportAsync( PrintPreflightReport? report )
    {
        if ( await SaveLivePathAsync( FilePatterns.PrintReportFileName, FilePatterns.PrintReportPattern ).ConfigureAwait(false) is { } path && !_closed )
        {
            await ExportPrintReportToAsync( path, report ).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the preflight of the current print as text.</summary>
    internal async Task ExportPrintReportToAsync( string path, PrintPreflightReport? report = null )
    {
        report ??= await PreflightPrintAsync().ConfigureAwait(false);
        if ( report is null || _closed )
            return;
        if ( await WritePrintOutputAsync( () => Storage.WritePrintReportAsync( report.ToText(), path, ProtectedFileInputs() ), UiText.PrintReportNotExported ).ConfigureAwait(false) )
        {
            GlobalStatus.Text = UiText.Format( UiText.PrintReportExported, Path.GetFileName( path ) );
        }
    }

    /// <summary>Writes one output file; a refused or failed write is explained in the status and reported as false.</summary>
    private async Task<bool> WritePrintOutputAsync( Func<Task> write, string failureFormat )
    {
        try
        {
            await write().ConfigureAwait(false);
            return true;
        }
        catch ( Exception refused ) when ( refused is BookOperationRefusedException or InvalidDataException or IOException or UnauthorizedAccessException )
        {
            GlobalStatus.Text = UiText.Format( failureFormat, refused.Message );
            return false;
        }
    }
}
