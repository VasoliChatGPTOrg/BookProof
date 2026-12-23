using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The printers of a Windows computer (#418). Windows has no queue that takes a PDF, so PDFium draws each page on the printer: text and
/// drawings as such, and only what the printer cannot draw as an image.
/// </summary>
[ SupportedOSPlatform( "windows" ) ]
public sealed class WindowsPrinters : IPrinters
{
    public PrinterAccess Access => PrinterAccess.Listed;

    public Task<ImmutableArray<Printer>> ListAsync( CancellationToken cancellationToken ) => Task.Run( List, cancellationToken );

    public Task<PrinterCapabilities> CapabilitiesAsync( Printer printer, CancellationToken cancellationToken ) => Task.Run( () => Capabilities( printer.Id ), cancellationToken );

    public Task PrintAsync( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken ) => Task.Run( () =>
    {
        try
        {
            Print( job, pdf, cancellationToken );
        }
        catch ( Win32Exception refused )
        {
            throw new BookOperationRefusedException( ErrorText.Format( PrintModelText.PrinterRefusedJob, refused.Message ) );
        }
    },
        cancellationToken );

    private static ImmutableArray<Printer> List()
    {
        var standard = new char[ 1024 ];
        var length = standard.Length;
        var chosen = WindowsPrinting.GetDefaultPrinter( standard, ref length ) && length > 0 ? new string( standard, 0, length - 1 ) : null;

        WindowsPrinting.EnumPrinters( WindowsPrinting.LocalAndConnected, null, WindowsPrinting.NamesOnly, 0, 0, out var needed, out _ );
        if ( needed == 0 )
            return [];

        // The names stand behind the rows that point to them, so both are read before the block is given back.
        var rows = Marshal.AllocHGlobal( needed );
        try
        {
            if ( !WindowsPrinting.EnumPrinters( WindowsPrinting.LocalAndConnected, null, WindowsPrinting.NamesOnly, rows, needed, out _, out var count ) )
                return [];

            // A row has two pointers and a number, which the alignment makes as long as a third one.
            return
            [
                .. Enumerable.Range( 0, count )
                    .Select( row => Marshal.PtrToStringUni( Marshal.ReadIntPtr( rows, row * 3 * nint.Size ) ) )
                    .OfType<string>()
                    .Select( name => new Printer( name, name, name == chosen ) )
                    .OrderByDescending( printer => printer.IsDefault )
                    .ThenBy( printer => printer.Name, StringComparer.CurrentCultureIgnoreCase )
            ];
        }
        finally
        {
            Marshal.FreeHGlobal( rows );
        }
    }

    private static PrinterCapabilities Capabilities( string printer )
    {
        var numbers = WindowsPrinting.Values<short>( printer, WindowsPrinting.PaperNumbers, 1 );
        var sizes = WindowsPrinting.Values<int>( printer, WindowsPrinting.PaperSizes, 2 );
        var names = WindowsPrinting.Values<char>( printer, WindowsPrinting.PaperNames, WindowsPrinting.PaperNameLength );
        if ( numbers.Length == 0 || sizes.Length < 2 * numbers.Length || names.Length < numbers.Length * WindowsPrinting.PaperNameLength )
            return PrinterCapabilities.Unknown;

        try
        {
            var mode = WindowsPrinting.Mode( printer );
            var loaded = PrinterDriverMode.PaperOf( mode );
            var papers = numbers.Select( ( number, index ) => new PrinterPaper( number.ToString( CultureInfo.InvariantCulture ),
                PrinterMediaSize.Of( Micrometers( sizes[ 2 * index ] ), Micrometers( sizes[ 2 * index + 1 ] ) ),
                number == loaded )
            {
                Name = new string( names, index * WindowsPrinting.PaperNameLength, WindowsPrinting.PaperNameLength ).Split( '\0' )[ 0 ]
            } );
            return new( [ .. papers.Where( paper => paper.Size.WidthMicrometers > 0 ) ],
                numbers.Contains( ( short ) PrinterDriverMode.PaperByItsSize ),
                WindowsPrinting.DeviceCapabilities( printer, null, WindowsPrinting.TurnsPaper, null, 0 ) == 1 )
            {
                UnprintableEdge = EdgeOf( printer, mode )
            };
        }
        catch ( Win32Exception )
        {
            return PrinterCapabilities.Unknown;
        }

        static long Micrometers( int tenths ) => tenths * 100L;
    }

    private static long EdgeOf( string printer, byte[] mode )
    {
        var device = WindowsPrinting.CreateDeviceContext( WindowsPrinting.Spooler, printer, null, mode );
        if ( device == 0 )
        {
            throw new Win32Exception();
        }
        try
        {
            return WindowsPrinting.Device( device ).UnprintableEdge;
        }
        finally
        {
            _ = WindowsPrinting.DeleteDeviceContext( device );
        }
    }

    private static void Print( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken )
    {
        if ( job.Printer is not { } printer || PdfiumDocument.Open( pdf ) is not { } document )
        {
            throw new BookOperationRefusedException( PrintModelText.ThePrintHasNothingToWrite );
        }
        using ( document )
        {
            var count = document.PageCount;
            var first = document.PageSize( 0 );
            var mode = WindowsPrinting.Mode( printer.Id, mode => PrinterDriverMode.Apply( mode, job, first.Width > first.Height ) );
            var device = WindowsPrinting.CreateDeviceContext( WindowsPrinting.Spooler, printer.Id, null, mode );
            if ( device == 0 )
            {
                throw new Win32Exception();
            }
            try
            {
                WindowsPrinting.Start( device, job.Title );
                try
                {
                    Draw( document, device, job, count, cancellationToken );
                    WindowsPrinting.Check( WindowsPrinting.EndDoc( device ) );
                }
                catch
                {
                    _ = WindowsPrinting.AbortDoc( device );
                    throw;
                }
            }
            finally
            {
                _ = WindowsPrinting.DeleteDeviceContext( device );
            }
        }
    }

    private static void Draw( PdfiumDocument document, nint device, PrintJob job, int count, CancellationToken cancellationToken )
    {
        var paper = WindowsPrinting.Device( device );
        foreach ( var page in PrinterDriverMode.Pages( count, job ) )
        {
            cancellationToken.ThrowIfCancellationRequested();
            WindowsPrinting.Check( WindowsPrinting.StartPage( device ) );
            if ( page is { } drawn )
            {
                var ( place, turned ) = paper.Place( document.PageSize( drawn ), job.FitsPaper );
                document.Draw( drawn, device, place, turned );
            }

            WindowsPrinting.Check( WindowsPrinting.EndPage( device ) );
        }
    }
}
