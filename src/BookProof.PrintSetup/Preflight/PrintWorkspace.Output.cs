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
            using var running = host.BeginWork( PrintWork.LayingOut, PrintSetupText.PrintWorkLayingOut, _printOutput.Cancel );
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

    /// <summary>
    /// The preflight of what an output of the current print writes: on the surface the preview shows, the pages the profile names (#418).
    /// Null with the reason in the status when there is no print, or when it is no longer the one that was asked for.
    /// </summary>
    private async Task<PrintPreflightReport?> PreflightPrintAsync()
    {
        if ( PrintPreviewUnavailable() is { } reason )
        {
            host.Report( reason );
            return null;
        }

        var current = CapturePrintOutputGuard();
        return await FromCurrentPrintAsync( async ( print, profile ) =>
        {
            if ( !current() )
                return null;
            var part = PrintOutputRange.Read( profile ).Of( print, OutputView( print ) );
            return await PartPdfAsync( print, part ) is { } pdf && current() ? PrintPreflightReport.Create( print, profile, part, pdf ) : null;
        } );
    }

    /// <summary>
    /// Where the output of a print stands, which is what its current page means (#418): where the preview does or, in another workspace,
    /// on the page with the reader's place in the Revision.
    /// </summary>
    private PrintPreviewView OutputView( PrintArtifacts print )
    {
        var view = PrintPreview.View;
        return !PrintPreviewOffered && print.PageFor( EditorPosition( Session ) ) is { } page ? PrintPreviewPlan.Create( print.PageCount, print.Sheets ).GoToPage( view, page ) : view;
    }

    /// <summary>The PDF an output writes: the finished one for a whole print, a part taken out of it, or none where the part cannot be written; null when newer work replaced it.</summary>
    private async Task<ImmutableArray<byte>?> PartPdfAsync( PrintArtifacts print, PrintOutputPart part )
    {
        var whole = print.Pdf( part.Surface );
        if ( part.Whole || whole.IsDefaultOrEmpty )
            return whole;
        if ( part.Problem is not null || part.Units.IsEmpty )
            return ImmutableArray<byte>.Empty;

        ImmutableArray<byte>? taken = null;
        await _printOutput.RunAsync( async work =>
        {
            var pdf = await host.TakeAsync( print, part, work.Token );
            if ( work.IsCurrent )
            {
                taken = pdf;
            }
        } );
        return taken;
    }

    /// <summary>Reads something from the current print; null with the reason in the status when there is no print or it cannot be read.</summary>
    private async Task<T?> FromCurrentPrintAsync<T>( Func<PrintArtifacts, PrintProfile, Task<T?>> read ) where T : class
    {
        try
        {
            return await CurrentPrintAsync() is { } current && !host.Closed ? await read( current.Print, current.Profile ) : null;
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
            // A range that names no pages is known before there is a print, so nobody is asked where to write it.
            case PrintOutputCommand.ExportPdf when PrintOutputRange.Read( PrintSettings.Profile ).Problem is { } problem:
                host.Report( ControlsText.Format( PrintSetupText.PrintPdfNotExported, problem ) );
                break;
            case PrintOutputCommand.ExportPdf:
                if ( await PickCurrentPrintPathAsync( PrintDestination.Pdf ) is { } pdf )
                {
                    await ExportPrintPdfToAsync( pdf );
                }

                break;
            case PrintOutputCommand.Print:
                await PrintAsync();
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
        if ( await FromCurrentPrintAsync( ( print, _ ) => Task.FromResult<PrintArtifacts?>( print ) ) is not { } inspected || await host.InspectChangesAsync( inspected ) is not { } choice || host.Closed )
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
        var current = CapturePrintOutputGuard();
        var path = await host.SavePathAsync( destination );
        return path is not null && current() ? path : null;
    }

    /// <summary>Saves the report the reader reviewed only while the print and the output it describes are still current.</summary>
    private async Task ShowPrintPreflightAsync()
    {
        if ( await PreflightPrintAsync() is not { } report || host.Closed )
            return;

        var current = CapturePrintOutputGuard();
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

    /// <summary>Checks that a pending output is still the one that was asked for: of the same book and drafts, with the same profile, its range included, and on the same surface.</summary>
    private Func<bool> CapturePrintOutputGuard()
    {
        var asked = Asked();

        return () =>
        {
            if ( host.Closed )
                return false;
            if ( asked == Asked() )
                return true;
            host.Report( PrintSetupText.PrintOutputSourceChanged );
            return false;
        };

        ( ( EditingSession?, Book?, long, long, int, string? ) Source, string? Profile, PrintPreviewSurface Surface ) Asked() =>
            ( PrintSourceStamp(), Session.Workspace.PrintProfile, PrintPreview.View.Surface );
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
        var written = Written( report, Path.GetFileName( path ) );
        host.Report( report.Warnings == 0 ? written : written + " " + ControlsText.Format( PrintSetupText.PrintOutputWarnings, report.Warnings ) );
    }

    /// <summary>What was written where: how many pages or sides of a whole print, or the pages or sheets of a part by their numbers.</summary>
    private static string Written( PrintPreflightReport report, string file )
    {
        var sheets = report.Surface == PrintPreviewSurface.Sheets;
        return report.Part.Whole
            ? ControlsText.Format( sheets ? PrintSetupText.PrintPdfExportedSheets : PrintSetupText.PrintPdfExportedPages, report.OutputPages, file )
            : ControlsText.Format( sheets ? PrintSetupText.PrintPdfExportedSheetRange : PrintSetupText.PrintPdfExportedPageRange, report.Part.Numbers, file );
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
