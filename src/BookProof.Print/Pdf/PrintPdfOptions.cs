using PeachDrawing.PDF;

namespace Vipl.BookProof.Print.Pdf;

/// <summary>
/// What the PDFs of one print say of themselves: its pages, the sheets imposed from them (#419) and a part taken out of either
/// (#418). All of them state the document information, the creation date and the XMP metadata of the output (#593, #688), claim the
/// PDF/A level the profile states and give the same bytes for the same print.
/// </summary>
internal static class PrintPdfOptions
{
    private const string Creator = "BookProof";

    /// <summary>The options of the pages of the book, whole or a part of them. A book bound on its right edge tells a viewer that shows two pages at once (#618).</summary>
    internal static PdfComposerOptions OfPages( PrintPdfIdentity identity )
    {
        var options = Of( identity );
        if ( identity.Settings.ReadsRightToLeft )
        {
            options.Viewer = new()
            {
                ReadsRightToLeft = true
            };
        }

        return options;
    }

    /// <summary>
    /// The options of the imposed sheets, all or some of them. The pages stand on them where the plan puts them, so a viewer is asked
    /// to print them at their own size and to turn the paper over at the edge the plan counts on; fronts and backs that are printed
    /// apart, for a printer whose paper is turned by hand, are each printed on one side.
    /// </summary>
    internal static PdfComposerOptions OfSheets( PrintPdfIdentity identity, PrintSheetDuplex duplex )
    {
        var options = Of( identity );
        options.Viewer = new()
        {
            PrintScaling = PdfPrintScaling.None,
            Duplex = duplex switch
            {
                PrintSheetDuplex.LongEdge => PdfDuplex.FlipLongEdge,
                PrintSheetDuplex.ShortEdge => PdfDuplex.FlipShortEdge,
                _ => PdfDuplex.Simplex
            }
        };
        return options;
    }

    private static PdfComposerOptions Of( PrintPdfIdentity identity )
    {
        var ( metadata, settings ) = identity;
        var options = new PdfComposerOptions
        {
            Title = metadata.Title,
            Author = Stated( metadata.Author ),
            Subject = Stated( metadata.Description ),
            Keywords = Stated( metadata.Tags ),
            Language = Stated( metadata.Language ),
            Creator = Creator,
            // The same book and profile give the same PDF bytes: no random document ID or font subset tag, no clock time.
            Deterministic = true,
            CompressContentStreams = settings.Compresses,
            // Finished pages keep their images as they are (#596); the engine would otherwise reduce them to the resolution of a screen.
            DownscaleImages = false
        };
        if ( settings.IsPdfA )
        {
            options.Conformance = settings.Format == PrintPdfFormat.PdfA2U ? PdfAConformance.PdfA2U : PdfAConformance.PdfA2B;
        }

        // The publication date dates the PDF, and the fields the document information has no place for go to its XMP metadata (#593).
        PrintMatterOutput.Describe( options, metadata, settings );
        if ( metadata.Producer.Length > 0 )
        {
            options.Producer = metadata.Producer;
        }

        return options;

        static string? Stated( string field ) => field.Length > 0 ? field : null;
    }
}
