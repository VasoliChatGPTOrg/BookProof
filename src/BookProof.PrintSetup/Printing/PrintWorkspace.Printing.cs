using Vipl.BookProof.Modules;

namespace Vipl.BookProof.PrintSetup;

public sealed partial class PrintWorkspace
{
    // Session: kept, a job prints only the PDF it was given, whatever is opened meanwhile.
    private readonly LatestOperation _printing = new();

    /// <summary>
    /// Prints what Export PDF would write (#418): the pages or sheets the preview shows, or the part of them the profile names. A print that
    /// cannot be written as stated is refused before a printer is chosen, and one whose book or profile changed meanwhile is not printed.
    /// </summary>
    private async Task PrintAsync()
    {
        if ( _printing.IsRunning )
        {
            host.Report( PrintSetupText.PrintJobBusy );
            return;
        }

        if ( PrintOutputRange.Read( PrintSettings.Profile ).Problem is { } problem )
        {
            host.Report( ControlsText.Format( PrintSetupText.PrintJobNotPrinted, problem ) );
            return;
        }

        if ( await PreflightPrintAsync() is not { } report || host.Closed )
            return;
        if ( !report.CanWrite )
        {
            host.Report( ControlsText.Format( PrintSetupText.PrintJobNotPrinted, report.Blocking ) );
            return;
        }

        var current = CapturePrintOutputGuard();
        if ( await ChooseJobAsync( report ) is not { } choice || !current() )
            return;
        if ( choice.Job is { } job )
        {
            await SendAsync( job, report );
        }
        else
        {
            await RunPrintOutputCommandAsync( PrintOutputCommand.ExportPdf );
        }
    }

    /// <summary>The job as the person who prints wants it; a platform with a print dialog of its own asks for everything there.</summary>
    private async Task<PrintJobChoice?> ChooseJobAsync( PrintPreflightReport report )
    {
        var title = Session.Project.After?.Name ?? PrintSetupText.PrintCommandDocument;
        if ( host.Printers.Access == PrinterAccess.PlatformDialog )
            return new( PrintJob.ForPlatformDialog( title ) );

        var installed = host.Printers.Access == PrinterAccess.None ? [] : await host.Printers.ListAsync( CancellationToken.None );
        return host.Closed ? null : await host.ChoosePrinterAsync( new( host.Printers, installed, report, title ) );
    }

    private Task SendAsync( PrintJob job, PrintPreflightReport report ) => _printing.RunAsync( async work =>
    {
        using var running = host.BeginWork( PrintWork.Printing, PrintSetupText.PrintWorkPrinting, _printing.Cancel );
        try
        {
            await host.Printers.PrintAsync( job, report.Pdf, work.Token );
            if ( host.Closed )
                return;

            host.Report( job.Printer is { } printer
                ? ControlsText.Format( PrintSetupText.PrintJobSent, printer.Name )
                : PrintSetupText.PrintJobHandedOver );
        }
        catch ( BookOperationRefusedException refused )
        {
            host.Report( ControlsText.Format( PrintSetupText.PrintJobNotPrinted, refused.Message ) );
        }
    } );
}
