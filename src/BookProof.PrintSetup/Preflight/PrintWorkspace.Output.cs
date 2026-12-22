using System.Diagnostics;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PrintSetup;

public sealed partial class PrintWorkspace
{
    // Session: kept, an export captures its session when it starts and writes only what it captured.
    private readonly LatestOperation _printOutput = new();

    /// <summary>
    /// The print of the revision as it stands now: the one the preview shows when that is current, the one laid out last when
    /// nothing changed since, otherwise a new one laid out in the background, which the preview then shows too. Null when the
    /// work was replaced, the window closed or the print inputs changed meanwhile.
    /// </summary>
    private async Task<( PrintArtifacts Print, PrintProfile Profile )?> CurrentPrintAsync()
    {
        var session = Session;
        var profile = PrintSettings.Profile;
        var source = PrintSourceStamp();
        if ( PrintPreviewOffered && source == _printPreviewSource )
        {
            await PrintPreviewTask;
            if ( !host.Closed && source == _printPreviewSource && source == PrintSourceStamp() && PrintPreview is { Stale: false, Artifacts: { } shown } )
                return ( shown, profile );
        }

        if ( host.Closed || !ReferenceEquals( Session, session ) )
            return null;
        if ( source != PrintSourceStamp() )
        {
            host.Report( PrintSetupText.PrintOutputSourceChanged );
            return null;
        }

        if ( _laidOutPrint is { } laidOut && laidOut.Source == source )
            return ( laidOut.Print, profile );

        PrintArtifacts? print = null;
        host.Report( PrintSetupText.PrintOutputPreparing );
        await _printOutput.RunAsync( async work =>
        {
            var snapshot = await session.CaptureRevisionWithDraftsAsync( work.Token );
            var rendered = await host.RenderAsync( snapshot, profile, work.Token );
            if ( !work.IsCurrent || host.Closed || !ReferenceEquals( Session, session ) )
                return;
            if ( source != PrintSourceStamp() )
            {
                host.Report( PrintSetupText.PrintOutputSourceChanged );
                return;
            }
            print = rendered;
            _laidOutPrint = ( source, rendered );
        } );
        return print is null ? null : ( print, profile );
    }

    /// <summary>The preflight of the current print for the surface the preview shows; null with the reason in the status when there is no print.</summary>
    private async Task<PrintPreflightReport?> PreflightPrintAsync()
    {
        if ( PrintPreviewUnavailable() is { } reason )
        {
            host.Report( reason );
            return null;
        }

        var surface = PrintPreview.View.Surface;
        return await FromCurrentPrintAsync( ( print, profile ) =>
        {
            if ( surface == PrintPreview.View.Surface )
                return PrintPreflightReport.Create( print, profile, surface );

            host.Report( PrintSetupText.PrintOutputSourceChanged );
            return null;
        } );
    }

    /// <summary>Reads something from the current print; null with the reason in the status when there is no print or it cannot be read.</summary>
    private async Task<T?> FromCurrentPrintAsync<T>( Func<PrintArtifacts, PrintProfile, T?> read ) where T : class
    {
        try
        {
            return await CurrentPrintAsync() is { } current && !host.Closed ? read( current.Print, current.Profile ) : null;
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            host.Report( ControlsText.Format( PrintSetupText.PrintPreviewFailed, error.Message ) );
            return null;
        }
    }

    public async Task RunPrintOutputCommandAsync( PrintOutputCommand command )
    {
        if ( host.Closed )
            return;
        if ( PrintPreviewUnavailable() is { } reason )
        {
            host.Report( reason );
            return;
        }

        switch ( command )
        {
            case PrintOutputCommand.ExportPdf:
                if ( await PickCurrentPrintPathAsync( PrintDestination.Pdf ) is { } pdf )
                {
                    await ExportPrintPdfToAsync( pdf );
                }

                break;
            case PrintOutputCommand.Preflight:
                await ShowPrintPreflightAsync();
                break;
            case PrintOutputCommand.Report:
                if ( await PickCurrentPrintPathAsync( PrintDestination.Report ) is { } reportPath )
                {
                    await ExportPrintReportToAsync( reportPath );
                }

                break;
            case PrintOutputCommand.Changes:
                await InspectChangesAsync();
                break;
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>Shows what preparing the current print changed in the book (#427), and lists it below the pages of the preview when the reader goes on there.</summary>
    private async Task InspectChangesAsync()
    {
        if ( await FromCurrentPrintAsync( ( print, _ ) => print ) is not { } inspected || await host.InspectChangesAsync( inspected ) is not { } choice || host.Closed )
            return;

        await host.ShowPreviewAsync();
        await PrintPreviewTask;
        if ( host.Closed )
            return;
        PrintPreview.Change( ( view, _ ) => view with
        {
            Changes = true
        } );
        if ( choice.Selected is { } change )
        {
            PrintPreview.Changes.Select( change );
        }

        ReportView();
    }

    /// <summary>Opens the first block of a change in the Revision, as long as the print still shows the text the block was read from; a block that only the print has says so.</summary>
    private void OpenChangeSource( PrintPreparationChange change )
    {
        if ( change.Before is not [ var block, .. ] )
        {
            host.Report( PrintSetupText.PrintChangesAdded );
            return;
        }

        if ( PrintPreview.Stale || _printPreviewSource != PrintSourceStamp() )
        {
            host.Report( PrintSetupText.PrintOutputSourceChanged );
            return;
        }

        host.OpenSource( block );
    }

    private async Task<string?> PickCurrentPrintPathAsync( PrintDestination destination )
    {
        var current = CapturePrintOutputGuard( PrintPreview.View.Surface );
        var path = await host.SavePathAsync( destination );
        return path is not null && current() ? path : null;
    }

    /// <summary>Saves the report the reader reviewed only while the print and surface it describes are still current.</summary>
    private async Task ShowPrintPreflightAsync()
    {
        if ( await PreflightPrintAsync() is not { } report || host.Closed )
            return;

        var current = CapturePrintOutputGuard( report.Surface );
        if ( !current() )
            return;
        var choice = await host.ReviewAsync( report );
        if ( choice.Action == PrintPreflightAction.Close || !current() )
            return;

        var diagnostics = choice.Action == PrintPreflightAction.SaveDiagnostics;
        var path = diagnostics
            ? await host.SavePathAsync( PrintDestination.Diagnostics )
            : await host.SavePathAsync( PrintDestination.Report );
        if ( path is null || !current() )
            return;

        if ( diagnostics )
        {
            await ExportPrintDiagnosticsToAsync( path, choice.IncludesBookText, report );
        }
        else
        {
            await ExportPrintReportToAsync( path, report );
        }
    }

    /// <summary>Checks that a pending output still has the source and surface that opened its dialog.</summary>
    private Func<bool> CapturePrintOutputGuard( PrintPreviewSurface surface )
    {
        var source = PrintSourceStamp();

        return () =>
        {
            if ( host.Closed )
                return false;
            if ( source == PrintSourceStamp() && surface == PrintPreview.View.Surface )
                return true;
            host.Report( PrintSetupText.PrintOutputSourceChanged );
            return false;
        };
    }

    /// <summary>
    /// Writes the PDF the preview's surface shows: the pages of the book, or the sides of its sheets. A print that cannot
    /// be written as stated is refused with its reasons and the destination stays as it was.
    /// </summary>
    public async Task ExportPrintPdfToAsync( string path )
    {
        if ( await PreflightPrintAsync() is not { } report || host.Closed )
            return;
        if ( !report.CanWrite )
        {
            host.Report( ControlsText.Format( PrintSetupText.PrintPdfNotExported, report.Blocking ) );
            return;
        }

        if ( !await WritePrintOutputAsync( () => host.WritePdfAsync( report.Pdf, path ), PrintSetupText.PrintPdfNotExported ) )
            return;
        var written = ControlsText.Format( report.Surface == PrintPreviewSurface.Sheets ? PrintSetupText.PrintPdfExportedSheets : PrintSetupText.PrintPdfExportedPages, report.OutputPages, Path.GetFileName( path ) );
        host.Report( report.Warnings == 0 ? written : written + " " + ControlsText.Format( PrintSetupText.PrintOutputWarnings, report.Warnings ) );
    }

    /// <summary>Writes the preflight of the current print as text.</summary>
    public async Task ExportPrintReportToAsync( string path, PrintPreflightReport? report = null )
    {
        report ??= await PreflightPrintAsync();
        if ( report is null || host.Closed )
            return;
        if ( await WritePrintOutputAsync( () => host.WriteReportAsync( report.ToText(), path ), PrintSetupText.PrintReportNotExported ) )
        {
            host.Report( ControlsText.Format( PrintSetupText.PrintReportExported, Path.GetFileName( path ) ) );
        }
    }

    /// <summary>
    /// Writes the diagnostics of the current print (#596): without the book's text unless the user included it, with the
    /// stages <c>debugStages</c> kept and the detail <c>verbose</c> asks for.
    /// </summary>
    public async Task ExportPrintDiagnosticsToAsync( string path, bool includesBookText, PrintPreflightReport? report = null )
    {
        report ??= await PreflightPrintAsync();
        if ( report is null || host.Closed )
            return;
        if ( await WritePrintOutputAsync( () => host.WriteDiagnosticsAsync( report.Diagnostics( includesBookText ), path ), PrintSetupText.PrintDiagnosticsNotExported ) )
        {
            host.Report( ControlsText.Format( PrintSetupText.PrintDiagnosticsExported, Path.GetFileName( path ) ) );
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
            host.Report( ControlsText.Format( failureFormat, refused.Message ) );
            return false;
        }
    }
}
