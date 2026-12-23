using System.Runtime.InteropServices;
using PeachDrawing.PDF;

namespace Vipl.BookProof.Print.Pdf;

/// <summary>
/// Takes a part of a print out of its finished PDF (#418: "print ranges", "output same page count/positions as preview"): the
/// pages of the book, or the sides of its sheets, are copied as they were written, with their fonts, images and the links between
/// them, so a part shows exactly what the preview shows of it. A link to a page that is not taken is left out, and so are the
/// entries of the outline that lead to one, except the headings above an entry that stays. A viewer numbers the pages as the whole
/// print does. The copied pages carry no structure tree, so a part of a tagged print is not tagged, which its preflight says.
/// </summary>
internal static class PrintPdfPart
{
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    internal static async Task<ImmutableArray<byte>> WriteAsync( PrintArtifacts print, PrintOutputPart part, CancellationToken cancellationToken )
    {
        var identity = print.PdfIdentity ?? throw new ArgumentException( nameof( PrintArtifacts.PdfIdentity ), nameof( print ) );
        var pdf = ImmutableCollectionsMarshal.AsArray( print.Pdf( part.Surface ) )!;
        var context = new PdfRenderContext();
        using var composer = new PdfComposer( context, part.Surface == PrintPreviewSurface.Sheets
            ? PrintPdfOptions.OfSheets( identity, print.Sheets.Settings.Duplex )
            : PrintPdfOptions.OfPages( identity ) );
        cancellationToken.ThrowIfCancellationRequested();
        PdfOperation.LoadBytes( pdf ).TakePages( Selector( part.Units ) ).AppendTo( composer, context, PdfCopyMode.ObjectCopy );
        if ( part.Surface == PrintPreviewSurface.Pages )
        {
            // The labels of the whole print, which are the places of its pages where the print states none.
            var labels = PdfPageSource.Open( pdf ).GetPageLabels();
            composer.AddPageLabels( part.Units.Select( ( page, index ) => new PdfPageLabelRange( index, PdfPageLabelStyle.None, labels[ page ] ) ) );
        }

        using var written = new MemoryStream();
        await composer.SaveAsync( written, cancellationToken ).ConfigureAwait( false );
        return [ .. written.ToArray() ];
    }

    /// <summary>The units as the engine's page selector names them, from 1.</summary>
    private static string Selector( ImmutableArray<int> units ) => string.Join( ',', units.Select( unit => unit + 1 ) );
}
