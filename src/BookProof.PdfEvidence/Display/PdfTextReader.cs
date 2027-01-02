using System.Runtime.InteropServices;
using static Vipl.BookProof.PdfEvidence.PdfiumDocument;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// Reads the text layer of a PDF, page by page, through the PDFium library that renders it (<see cref="PdfiumDocument"/>), taking its lock
/// for each page.
/// </summary>
public static partial class PdfTextReader
{
    public static PdfTextLayer Read( ImmutableArray<byte> pdf, CancellationToken ct )
    {
        return Opened( pdf, new( [] ), Pages );

        PdfTextLayer Pages( PdfiumDocument document )
        {
            var count = document.PageCount;
            var pages = ImmutableArray.CreateBuilder<string>( count );
            for ( var index = 0; index < count; index ++ )
            {
                ct.ThrowIfCancellationRequested();
                // The locked call runs now; the page it reads is fixed before the loop moves on.
                var page = index;
                pages.Add( Locked( () => OnTextPage( document, page, "", ( _, text ) => WellFormed( RawText( text ) ) ) ) );
            }

            return new( pages.MoveToImmutable() );
        }
    }

    /// <summary>
    /// Where runs of the text <see cref="Read"/> gave stand on their pages (#686): for each run, given as its page from 1, where it
    /// starts in that page's text and the run itself, the rectangle that holds its characters, in fractions of the page's width and
    /// height from the top left of the page as it is displayed, so a rotated or cropped page is measured the way it is rendered. A run
    /// gets null rather than a guessed rectangle when the page's text does not hold it at that place, when a character up to its end
    /// lies outside the Basic Multilingual Plane (PDFium then counts text and characters differently), when PDFium knows no box for
    /// one of its characters, or when it lies outside the displayed page.
    /// </summary>
    public static ImmutableArray<Rect?> Rectangles( ImmutableArray<byte> pdf, IReadOnlyList<( int Page, int Start, string Text )> runs, CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( runs );
        var rectangles = new Rect?[ runs.Count ];
        if ( runs.Count == 0 )
            return [];

        return [ .. Opened( pdf, rectangles, Measured ) ];

        Rect?[] Measured( PdfiumDocument document )
        {
            var count = document.PageCount;
            var pages = Enumerable.Range( 0, runs.Count )
                .Where( index => runs[ index ].Page >= 1 && runs[ index ].Page <= count )
                .GroupBy( index => runs[ index ].Page );
            foreach ( var page in pages )
            {
                ct.ThrowIfCancellationRequested();
                Locked( () => OnTextPage( document, page.Key - 1, false, ( handle, text ) => MeasuredOn( handle, text, page ) ) );
            }

            return rectangles;
        }

        // The runs asked for on one page, whose text is read once.
        bool MeasuredOn( nint page, nint text, IEnumerable<int> asked )
        {
            var raw = RawText( text );
            var read = WellFormed( raw );
            foreach ( var index in asked )
            {
                rectangles[ index ] = Rectangle( page, text, raw, read, runs[ index ].Start, runs[ index ].Text );
            }

            return true;
        }
    }

    /// <summary>
    /// The index in the text <see cref="Read"/> gave for a page, counted from 1, of the character shown at a point, given in fractions of
    /// the page's width and height from its top left as it is displayed; null where no character stands, and after one outside the Basic
    /// Multilingual Plane, as for <see cref="Rectangles"/>.
    /// </summary>
    public static int? IndexAt( ImmutableArray<byte> pdf, int page, Point point, CancellationToken ct )
    {
        return Opened( pdf, null, Found );

        int? Found( PdfiumDocument document )
        {
            ct.ThrowIfCancellationRequested();
            return page < 1 || page > document.PageCount ? null : Locked( () => OnTextPage<int?>( document,
                page - 1,
                null,
                ( handle, text ) =>
            {
                var ( x, y ) = ( ( int ) Math.Round( point.X * FractionScale ), ( int ) Math.Round( point.Y * FractionScale ) );
                if ( NativeMethods.FPDF_DeviceToPage( handle, 0, 0, FractionScale, FractionScale, 0, x, y, out var pageX, out var pageY ) == 0 )
                    return null;
                var character = NativeMethods.FPDFText_GetCharIndexAtPos( text, pageX, pageY, PointTolerance, PointTolerance );
                var index = character < 0 ? - 1 : NativeMethods.FPDFText_GetTextIndexFromCharIndex( text, character );
                return index < 0 || index >= RawText( text ).Length || RawText( text ).AsSpan( 0, index + 1 ).IndexOfAnyInRange( FirstSurrogate, LastSurrogate ) >= 0 ? null : index;
            } ) );
        }
    }

    /// <summary>A point this many page units beside a glyph, such as one between two words or two lines, still means that glyph.</summary>
    private const double PointTolerance = 6;

    /// <summary>
    /// Runs <paramref name="read"/> on the PDF opened from its own bytes, or answers <paramref name="unreadable"/> when PDFium cannot
    /// open it. The reader takes the lock for each call it makes on the document.
    /// </summary>
    private static T Opened<T>( ImmutableArray<byte> pdf, T unreadable, Func<PdfiumDocument, T> read )
    {
        using var document = Open( pdf );
        return document is null ? unreadable : read( document );
    }

    /// <summary>
    /// What <paramref name="read"/> answers for the page and its text, or <paramref name="missing"/> for a page PDFium cannot load or
    /// one without text; the caller holds the lock.
    /// </summary>
    private static T OnTextPage<T>( PdfiumDocument document, int index, T missing, Func<nint, nint, T> read )
    {
        var page = PdfiumDocument.NativeMethods.FPDF_LoadPage( document.Handle, index );
        if ( page == 0 )
            return missing;
        var text = NativeMethods.FPDFText_LoadPage( page );
        try
        {
            return text == 0 ? missing : read( page, text );
        }
        finally
        {
            if ( text != 0 )
            {
                NativeMethods.FPDFText_ClosePage( text );
            }

            PdfiumDocument.NativeMethods.FPDF_ClosePage( page );
        }
    }

    /// <summary>The page's text in reading order exactly as PDFium gives it, or an empty string for a page without a text layer.</summary>
    private static string RawText( nint text )
    {
        var characters = NativeMethods.FPDFText_CountChars( text );
        if ( characters <= 0 )
            return "";
        // UTF-16 code units plus the terminating null that PDFium writes.
        var buffer = Marshal.AllocHGlobal( ( characters + 1 ) * sizeof( char ) );
        try
        {
            var written = NativeMethods.FPDFText_GetText( text, 0, characters, buffer );
            return written > 1 ? Marshal.PtrToStringUni( buffer, written - 1 ) : "";
        }
        finally
        {
            Marshal.FreeHGlobal( buffer );
        }
    }

    /// <summary>
    /// A side of the square the page is mapped onto to measure a rectangle: its corners are exact to a ten-thousandth of the page,
    /// which is finer than a pixel of the page image at any size it is shown.
    /// </summary>
    private const int FractionScale = 10_000;

    /// <summary>
    /// The rectangle of <paramref name="run"/> at <paramref name="start"/> of the page's text, <paramref name="raw"/> as PDFium gave
    /// it and <paramref name="read"/> as <see cref="Read"/> answered it, or null where <see cref="Rectangles"/> states none.
    /// </summary>
    private static Rect? Rectangle( nint page, nint text, string raw, string read, int start, string run )
    {
        if ( start < 0 || run.Length == 0 || run.Length > read.Length - start || !read.AsSpan( start, run.Length ).SequenceEqual( run ) )
            return null;
        // Up to the run's end a text index is also a UTF-16 index only while every character is one code unit.
        var end = start + run.Length;
        if ( raw.AsSpan( 0, end ).IndexOfAnyInRange( FirstSurrogate, LastSurrogate ) >= 0 )
            return null;

        var left = double.MaxValue;
        var bottom = double.MaxValue;
        var right = double.MinValue;
        var top = double.MinValue;
        for ( var index = start; index < end; index ++ )
        {
            // A space between words is often generated by PDFium and has no glyph of its own.
            if ( char.IsWhiteSpace( raw[ index ] ) )
                continue;

            var character = NativeMethods.FPDFText_GetCharIndexFromTextIndex( text, index );
            if ( character < 0 || NativeMethods.FPDFText_GetCharBox( text, character, out var boxLeft, out var boxRight, out var boxBottom, out var boxTop ) == 0 )
                return null;

            left = Math.Min( left, boxLeft );
            bottom = Math.Min( bottom, boxBottom );
            right = Math.Max( right, boxRight );
            top = Math.Max( top, boxTop );
        }

        if ( right <= left || top <= bottom
            || NativeMethods.FPDF_PageToDevice( page, 0, 0, FractionScale, FractionScale, 0, left, top, out var firstX, out var firstY ) == 0
            || NativeMethods.FPDF_PageToDevice( page, 0, 0, FractionScale, FractionScale, 0, right, bottom, out var secondX, out var secondY ) == 0 )
        {
            return null;
        }

        // A rotated page turns the corners, so the two opposite ones are ordered again.
        const double scale = FractionScale;
        var shown = new Rect( Math.Min( firstX, secondX ) / scale,
            Math.Min( firstY, secondY ) / scale,
            Math.Abs( secondX - firstX ) / scale,
            Math.Abs( secondY - firstY ) / scale )
            .Intersect( new( 0, 0, 1, 1 ) );
        return shown is { Width: > 0, Height: > 0 } ? shown : null;
    }

    /// <summary>PDFium's mark for a hyphen that breaks a word at the end of a line; it is not a valid character for normalization.</summary>
    private const char LineBreakHyphen = '\uFFFE';

    private const char SoftHyphen = '\u00AD';

    /// <summary>The first and the last UTF-16 surrogate code unit.</summary>
    private const char FirstSurrogate = '\uD800';

    private const char LastSurrogate = '\uDFFF';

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
        public static partial nint FPDFText_LoadPage( nint page );

        [ LibraryImport( Library ) ]
        public static partial void FPDFText_ClosePage( nint text );

        [ LibraryImport( Library ) ]
        public static partial int FPDFText_CountChars( nint text );

        [ LibraryImport( Library ) ]
        public static partial int FPDFText_GetText( nint text, int start, int count, nint buffer );

        /// <summary>The character that the text at this index of <see cref="FPDFText_GetText"/>'s result belongs to, or -1.</summary>
        [ LibraryImport( Library ) ]
        public static partial int FPDFText_GetCharIndexFromTextIndex( nint text, int textIndex );

        /// <summary>The index in <see cref="FPDFText_GetText"/>'s result of a character, or -1.</summary>
        [ LibraryImport( Library ) ]
        public static partial int FPDFText_GetTextIndexFromCharIndex( nint text, int index );

        /// <summary>The character at or near a point of the page, or a negative number.</summary>
        [ LibraryImport( Library ) ]
        public static partial int FPDFText_GetCharIndexAtPos( nint text, double x, double y, double toleranceX, double toleranceY );

        /// <summary>The glyph's box in page units, whose vertical axis points up; zero when the character has none.</summary>
        [ LibraryImport( Library ) ]
        public static partial int FPDFText_GetCharBox( nint text, int index, out double left, out double right, out double bottom, out double top );

        /// <summary>The page's point shown at a point of a display area of the given size; zero on failure.</summary>
        [ LibraryImport( Library ) ]
        public static partial int FPDF_DeviceToPage( nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int deviceX, int deviceY, out double pageX, out double pageY );

        /// <summary>A point of the page on a display area of the given size, as the page is rendered onto it; zero on failure.</summary>
        [ LibraryImport( Library ) ]
        public static partial int FPDF_PageToDevice( nint page, int startX, int startY, int sizeX, int sizeY, int rotate, double pageX, double pageY, out int deviceX, out int deviceY );
    }
}
