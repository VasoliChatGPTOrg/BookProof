#if BROWSER_PRINT
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Vipl.BookProof.Core;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Print;

/// <summary>
/// Printing in the browser (#418): a page may not list the printers, so the browser shows the PDF with its own viewer and opens its print
/// dialog, which asks for the printer, the copies and everything else.
/// </summary>
[ SupportedOSPlatform( "browser" ) ]
internal sealed partial class BrowserPrinters : IPrinters
{
    private const string Module = "bookproof-print";

    /// <summary>The script of the browser head, seen from the folder of the runtime that loads it.</summary>
    private const string Script = "../print.js";

    public PrinterAccess Access => PrinterAccess.PlatformDialog;

    public async Task PrintAsync( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken )
    {
        await JSHost.ImportAsync( Module, Script, cancellationToken );
        if ( !await PrintPdfAsync( new( ImmutableCollectionsMarshal.AsArray( pdf )! ), job.Title ) )
            throw new BookOperationRefusedException( PrintModelText.BrowserDoesNotPrint );
    }

    /// <summary>Opens the browser's print dialog for a PDF; false where the browser lets neither this page nor a new tab show it.</summary>
    [ JSImport( "printPdf", Module ) ]
    private static partial Task<bool> PrintPdfAsync( [ JSMarshalAs<JSType.MemoryView> ] ArraySegment<byte> pdf, string title );
}
#endif
