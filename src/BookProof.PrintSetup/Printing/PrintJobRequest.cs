namespace Vipl.BookProof.PrintSetup;

/// <summary>What the print dialog (#418) is opened with.</summary>
/// <param name="Printers">The platform's printers, which it asks what the chosen one can do.</param>
/// <param name="Installed">The printers to choose from; none where only a PDF can be made.</param>
/// <param name="Report">The preflight of the pages or sheets to print.</param>
/// <param name="Title">The name of the job in the printer's queue.</param>
public sealed record PrintJobRequest( IPrinters Printers, ImmutableArray<Printer> Installed, PrintPreflightReport Report, string Title )
{
    /// <summary>A PDF states its pages in hundredths of a point, about 4 µm, so a size read from it is told in hundredths of a millimeter.</summary>
    private const decimal PageSizeStep = 10m;

    /// <summary>The size of the first page or sheet; every page of a print has the same one.</summary>
    public PrinterMediaSize? PageSize => Report.Inspection?.Pages is [ var first, .. ]
        ? PrinterMediaSize.Of( Micrometers( first.Shown.Width ), Micrometers( first.Shown.Height ) )
        : null;

    private static long Micrometers( double points ) =>
        ( long ) ( Math.Round( PaperUnits.ToMicrometers( ( decimal ) points, PaperUnit.Point ) / PageSizeStep ) * PageSizeStep );
}

/// <summary>The answer of the print dialog: the job to print, or none to save the same output as a PDF instead.</summary>
public sealed record PrintJobChoice( PrintJob? Job );
