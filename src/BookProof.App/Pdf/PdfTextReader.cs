using System.Runtime.InteropServices;

namespace Vipl.BookProof.App.Pdf;

/// <summary>
/// Reads the text layer of a PDF, page by page, through the PDFium library that renders it. PDFium is not thread-safe:
/// PDFtoImage serializes every call it makes on one interned lock string, and this reader takes the same lock for each
/// page, so text reading and background rendering interleave safely.
/// </summary>
internal static partial class PdfTextReader
{
    /// <summary>The interned string on which PDFtoImage locks every PDFium call; interning yields the same object in this process.</summary>
    private static readonly string PdfiumLock = string.Intern( "e362349b-001d-4cb2-bf55-a71606a3e36f" );

    internal static PdfTextLayer Read( ImmutableArray<byte> pdf, CancellationToken ct )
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
        try
        {
            var document = Locked( () => NativeMethods.FPDF_LoadMemDocument( pinned.AddrOfPinnedObject(), bytes.Length, 0 ) );
            if ( document == 0 )
                return new( [] );
            try
            {
                var count = Locked( () => NativeMethods.FPDF_GetPageCount( document ) );
                var pages = ImmutableArray.CreateBuilder<string>( count );
                for ( var index = 0; index < count; index ++ )
                {
                    ct.ThrowIfCancellationRequested();
                    // The locked call runs now; the page it reads is fixed before the loop moves on.
                    var page = index;
                    pages.Add( Locked( () => PageText( document, page ) ) );
                }

                return new( pages.MoveToImmutable() );
            }
            finally
            {
                Locked( () => NativeMethods.FPDF_CloseDocument( document ) );
            }
        }
        finally
        {
            pinned.Free();
        }
    }

    private static T Locked<T>( Func<T> call )
    {
        lock ( PdfiumLock )
        {
            return call();
        }
    }

    private static void Locked( Action call )
    {
        lock ( PdfiumLock )
        {
            call();
        }
    }

    /// <summary>The page's text in reading order, or an empty string for a page without a text layer; the caller holds the lock.</summary>
    private static string PageText( nint document, int index )
    {
        var page = NativeMethods.FPDF_LoadPage( document, index );
        if ( page == 0 )
            return "";
        var text = NativeMethods.FPDFText_LoadPage( page );
        try
        {
            if ( text == 0 )
                return "";
            var characters = NativeMethods.FPDFText_CountChars( text );
            if ( characters <= 0 )
                return "";
            // UTF-16 code units plus the terminating null that PDFium writes.
            var buffer = Marshal.AllocHGlobal( ( characters + 1 ) * sizeof( char ) );
            try
            {
                var written = NativeMethods.FPDFText_GetText( text, 0, characters, buffer );
                return written > 1 ? WellFormed( Marshal.PtrToStringUni( buffer, written - 1 ) ) : "";
            }
            finally
            {
                Marshal.FreeHGlobal( buffer );
            }
        }
        finally
        {
            if ( text != 0 )
            {
                NativeMethods.FPDFText_ClosePage( text );
            }

            NativeMethods.FPDF_ClosePage( page );
        }
    }

    /// <summary>PDFium's mark for a hyphen that breaks a word at the end of a line; it is not a valid character for normalization.</summary>
    private const char LineBreakHyphen = '\uFFFE';

    private const char SoftHyphen = '\u00AD';

    /// <summary>
    /// The text in a form that can be normalized: PDFium's line-break hyphens become soft hyphens, so the broken word joins
    /// again, and unpaired surrogates, which OCR text layers contain, become U+FFFD.
    /// </summary>
    private static string WellFormed( string text )
    {
        if ( !text.Any( character => character == LineBreakHyphen || char.IsSurrogate( character ) ) )
            return text;
        var characters = text.ToCharArray();
        for ( var index = 0; index < characters.Length; index ++ )
        {
            if ( characters[ index ] == LineBreakHyphen )
            {
                characters[ index ] = SoftHyphen;
            }
            else if ( char.IsHighSurrogate( characters[ index ] ) && index + 1 < characters.Length && char.IsLowSurrogate( characters[ index + 1 ] ) )
            {
                index ++;
            }
            else if ( char.IsSurrogate( characters[ index ] ) )
            {
                characters[ index ] = '\uFFFD';
            }
        }

        return new( characters );
    }

    /// <summary>PDFium text imports; their marshalling is generated at compile time.</summary>
    private static partial class NativeMethods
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
        internal static partial nint FPDFText_LoadPage( nint page );

        [ LibraryImport( Library ) ]
        internal static partial void FPDFText_ClosePage( nint text );

        [ LibraryImport( Library ) ]
        internal static partial int FPDFText_CountChars( nint text );

        [ LibraryImport( Library ) ]
        internal static partial int FPDFText_GetText( nint text, int start, int count, nint buffer );
    }
}
