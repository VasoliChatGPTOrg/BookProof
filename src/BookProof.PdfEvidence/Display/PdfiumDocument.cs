using System.Runtime.InteropServices;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// A PDF opened by PDFium from its own bytes. PDFium is not thread-safe: PDFtoImage serializes every call it makes on one interned lock
/// string, and every call made here takes the same lock, so text reading, printing and background rendering interleave safely.
/// </summary>
public sealed partial class PdfiumDocument : IDisposable
{
    /// <summary>The interned string on which PDFtoImage locks every PDFium call; interning yields the same object in this process.</summary>
    private static readonly string PdfiumLock = string.Intern( "e362349b-001d-4cb2-bf55-a71606a3e36f" );

    /// <summary>PDFium renders for paper instead of a screen, so that text is not hinted to pixels.</summary>
    private const int ForPrinting = 0x800;

    private GCHandle _bytes;

    private PdfiumDocument( nint handle, GCHandle bytes )
    {
        Handle = handle;
        _bytes = bytes;
    }

    /// <summary>The document as PDFium's functions take it; a call with it holds the lock (<see cref="Locked{T}"/>).</summary>
    internal nint Handle { get; private set; }

    /// <summary>The PDF, or null when PDFium cannot open it.</summary>
    public static PdfiumDocument? Open( ImmutableArray<byte> pdf )
    {
        // PDFium reads the scan's own bytes in place. A browser tab has 2 GiB for everything, and the three copies this
        // reader used to make of a large scan exhausted it (#572); PDFium never writes to the buffer.
        var bytes = ImmutableCollectionsMarshal.AsArray( pdf ) ?? [];
        // Any PDFtoImage call loads and initializes PDFium once per process.
        using ( var probe = new MemoryStream( bytes, false ) )
        {
            PdfRasterizer.PageCount( probe );
        }

        var pinned = GCHandle.Alloc( bytes, GCHandleType.Pinned );
        var handle = Locked( () => NativeMethods.FPDF_LoadMemDocument( pinned.AddrOfPinnedObject(), bytes.Length, 0 ) );
        if ( handle != 0 )
            return new( handle, pinned );

        pinned.Free();
        return null;
    }

    public int PageCount => Locked( () => NativeMethods.FPDF_GetPageCount( Handle ) );

    /// <summary>The width and height of a page, counted from zero, in points.</summary>
    public Size PageSize( int index )
    {
        double width = 0, height = 0;
        Locked( () => NativeMethods.FPDF_GetPageSizeByIndex( Handle, index, out width, out height ) );
        return new( width, height );
    }

    /// <summary>
    /// Draws a page on a Windows device, such as a printer (#418): text and drawings go to it as such and only what the device cannot draw is
    /// turned into an image. PDFium has this function on Windows alone.
    /// </summary>
    /// <param name="index">The page, counted from zero.</param>
    /// <param name="device">The device context.</param>
    /// <param name="place">Where the page stands, in pixels of the device, as it lies after turning.</param>
    /// <param name="turned">Whether the page is turned a quarter clockwise.</param>
    public void Draw( int index, nint device, PixelRect place, bool turned ) => Locked( () =>
    {
        var page = NativeMethods.FPDF_LoadPage( Handle, index );
        if ( page == 0 )
        {
            throw new InvalidDataException();
        }

        NativeMethods.FPDF_RenderPage( device, page, place.X, place.Y, place.Width, place.Height, turned ? 1 : 0, ForPrinting );
        NativeMethods.FPDF_ClosePage( page );
    } );

    public void Dispose()
    {
        if ( Handle == 0 )
            return;
        Locked( () => NativeMethods.FPDF_CloseDocument( Handle ) );
        Handle = 0;
        _bytes.Free();
    }

    internal static T Locked<T>( Func<T> call )
    {
        lock ( PdfiumLock )
        {
            return call();
        }
    }

    internal static void Locked( Action call )
    {
        lock ( PdfiumLock )
        {
            call();
        }
    }

    /// <summary>PDFium's document and page functions; their marshalling is generated at compile time.</summary>
    internal static partial class NativeMethods
    {
        private const string Library = "pdfium";

        [ LibraryImport( Library ) ]
        internal static partial nint FPDF_LoadMemDocument( nint data, int size, nint password );

        [ LibraryImport( Library ) ]
        internal static partial int FPDF_GetPageCount( nint document );

        [ LibraryImport( Library ) ]
        internal static partial void FPDF_CloseDocument( nint document );

        [ LibraryImport( Library ) ]
        internal static partial nint FPDF_LoadPage( nint document, int index );

        [ LibraryImport( Library ) ]
        internal static partial void FPDF_ClosePage( nint page );

        [ LibraryImport( Library ) ]
        internal static partial int FPDF_GetPageSizeByIndex( nint document, int index, out double width, out double height );

        [ LibraryImport( Library ) ]
        internal static partial void FPDF_RenderPage( nint device, nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags );
    }
}
