namespace Vipl.BookProof.Core;

/// <summary>
/// The files a print is written to (#418, #461): its PDF and the report of its preflight. Each is written whole or not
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
        if ( pdf.IsDefaultOrEmpty )
        {
            throw new BookOperationRefusedException( ErrorText.ThePrintHasNothingToWrite );
        }

        return OutputFile.WriteBytesAsync( destination, PdfExtension, pdf.AsMemory(), protectedPaths, ErrorText.ChoosePrintPdfDestination, ErrorText.ThePrintPdfMustUseADifferentPath, ct );
    }

    /// <summary>Writes the text of a preflight report.</summary>
    public static Task WriteReportAsync( string report, string destination, IEnumerable<string?> protectedPaths, CancellationToken ct = default )
        => OutputFile.WriteTextAsync( destination, ReportExtension, report, protectedPaths, ErrorText.ChoosePrintReportDestination, ErrorText.ThePrintReportMustUseADifferentPath, ct );
}
