namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The files a print is written to (#418, #461, #596): its PDF, the report of its preflight and its diagnostics. Each is written whole or not
/// at all, never over a file the project reads, and only under its own extension.
/// </summary>
public static class PrintOutputFiles
{
    public const string PdfExtension = ".pdf";

    public const string ReportExtension = ".txt";

    /// <summary>Writes the PDF of a print. A print without content is refused and the destination stays as it was.</summary>
    /// <exception cref="BookOperationRefusedException">The print is empty, or the destination is a file the project reads.</exception>
    /// <exception cref="InvalidDataException">The destination is not a PDF file.</exception>
    public static Task WritePdfAsync( ImmutableArray<byte> pdf, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
    {
        return pdf.IsDefaultOrEmpty
            ? throw new BookOperationRefusedException( PrintModelText.ThePrintHasNothingToWrite )
            : OutputFile.WriteBytesAsync( destination, PdfExtension, pdf.AsMemory(), protectedPaths, PrintModelText.ChoosePrintPdfDestination, PrintModelText.ThePrintPdfMustUseADifferentPath, ct );
    }

    /// <summary>Writes the text of a preflight report.</summary>
    public static Task WriteReportAsync( string report, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, ReportExtension, report, protectedPaths, PrintModelText.ChoosePrintReportDestination, PrintModelText.ThePrintReportMustUseADifferentPath, ct );

    /// <summary>Writes the diagnostics of a print (#596) as the ZIP file <see cref="PrintDiagnostics.Write"/> made.</summary>
    public static Task WriteDiagnosticsAsync( byte[] diagnostics, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteBytesAsync( destination, PrintDiagnostics.Extension, diagnostics.AsMemory(), protectedPaths, PrintModelText.ChoosePrintDiagnosticsDestination,
            PrintModelText.ThePrintDiagnosticsMustUseADifferentPath, ct );
}
