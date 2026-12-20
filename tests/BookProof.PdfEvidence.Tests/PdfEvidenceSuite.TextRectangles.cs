using System.Collections.Immutable;
using System.Text;
using Avalonia;
using SkiaSharp;
using Xunit;

namespace Vipl.BookProof.PdfEvidence.Tests;

// Issue #686 ("Implement scan rectangle evidence"; docs/design/reference-coordinates.md, "Scan rectangle evidence (#686)"): a label read
// from a scan page that has a text layer is shown with the rectangle it stands in, as a label read by OCR is. The rectangle comes from
// PDFium's character boxes, so these checks read a real PDF and hold the result against the page's stated layout and its rendered ink.
public sealed partial class PdfEvidenceSuite
{
    /// <summary>
    /// A real PDF in the standard Helvetica font at 11 points. Page 1 is upright, 612 by 792 points, with its first baseline at
    /// (56, 760) and the next one 16 points below; page 2 holds only <c>B 23</c> at (100, 700) and is displayed turned by 90 degrees
    /// inside a crop box inset by 36 points. The source keeps no trailing spaces, so the cross-reference entries get their two-byte
    /// line ends when the bytes are made.
    /// </summary>
    private const string LaidOutText = """
        %PDF-1.4
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [ 4 0 R 6 0 R ] /Count 2 >>
        endobj
        3 0 obj
        << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>
        endobj
        4 0 obj
        << /Type /Page /Parent 2 0 R /MediaBox [ 0 0 612 792 ] /Resources << /Font << /F1 3 0 R >> >> /Contents 5 0 R >>
        endobj
        5 0 obj
        << /Length 84 >>
        stream
        BT /F1 11 Tf 16 TL 56 760 Td (See A 17 here) Tj T* (and A 18 on the next line) Tj ET
        endstream
        endobj
        6 0 obj
        << /Type /Page /Parent 2 0 R /MediaBox [ 0 0 612 792 ] /CropBox [ 36 36 576 756 ] /Rotate 90 /Resources << /Font << /F1 3 0 R >> >> /Contents 7 0 R >>
        endobj
        7 0 obj
        << /Length 36 >>
        stream
        BT /F1 11 Tf 100 700 Td (B 23) Tj ET
        endstream
        endobj
        xref
        0 8
        0000000000 65535 f
        0000000009 00000 n
        0000000058 00000 n
        0000000123 00000 n
        0000000220 00000 n
        0000000348 00000 n
        0000000482 00000 n
        0000000648 00000 n
        trailer
        << /Size 8 /Root 1 0 R >>
        startxref
        734
        %%EOF
        """;

    /// <summary>Helvetica advances in thousandths of the font size: the capitals S, A and B 667, e and the digits 556, a space 278.</summary>
    private const double PointsPerAdvanceUnit = 11 / 1000.0;

    /// <summary>A glyph's box differs from its advance box by its side bearings and from the cap height by its own outline: under two points.</summary>
    private const double GlyphTolerance = 2 / 612.0;

    /// <summary>Anti-aliased ink at 144 dpi lies within three pixels of the glyph boxes on a page 1080 pixels high.</summary>
    private const double InkTolerance = 3 / 1080.0;

    private static ImmutableArray<byte> LaidOutPdf() =>
        [ .. Encoding.ASCII.GetBytes( LaidOutText.ReplaceLineEndings( "\n" ).Replace( " f\n", " f \n" ).Replace( " n\n", " n \n" ) + "\n" ) ];

    [ Fact( DisplayName = "A run of a PDF text layer is measured where its glyphs stand on the page, and a run that is not there gets no rectangle" ) ]
    public void MeasuresTextRuns()
    {
        var pdf = LaidOutPdf();
        var page = PdfTextReader.Read( pdf, CancellationToken.None ).Pages[ 0 ];
        var first = page.IndexOf( "A 17", StringComparison.Ordinal );
        var second = page.IndexOf( "A 18", StringComparison.Ordinal );
        Assert.True( first > 0 && second > first, page );

        var rectangles = PdfTextReader.Rectangles( pdf,
            [ ( 1, first, "A 17" ),
                ( 1, second, "A 18" ),
                ( 1, first + 1, "A 17" ),
                ( 1, first, "" ),
                ( 1, page.Length - 1, "long" ),
                ( 0, 0, "See" ),
                ( 3, 0, "B" ) ],
            CancellationToken.None );

        // "See " before the run and "A 17" itself each advance by 667 + 556 + 556 + 278 units; a capital is 718 units high.
        const double advance = ( 667 + 556 + 556 + 278 ) * PointsPerAdvanceUnit;
        const double capHeight = 718 * PointsPerAdvanceUnit;
        Assert.True( rectangles[ 0 ] is { } run
            && Math.Abs( run.Left - ( 56 + advance ) / 612 ) < GlyphTolerance
            && Math.Abs( run.Right - ( 56 + 2 * advance ) / 612 ) < GlyphTolerance
            && Math.Abs( run.Top - ( 792 - 760 - capHeight ) / 792 ) < GlyphTolerance
            && Math.Abs( run.Bottom - ( 792 - 760 ) / 792.0 ) < GlyphTolerance,
            $"{rectangles[ 0 ]}" );
        // "and " advances by 556 * 3 + 278 units, and the second line stands 16 points lower.
        Assert.True( rectangles[ 1 ] is { } next
            && Math.Abs( next.Left - ( 56 + ( 556 * 3 + 278 ) * PointsPerAdvanceUnit ) / 612 ) < GlyphTolerance
            && Math.Abs( next.Bottom - ( 792 - 744 ) / 792.0 ) < GlyphTolerance,
            $"{rectangles[ 1 ]}" );

        // The text is not at that place, the run is empty or runs past the page's text, and the PDF has no such page.
        Assert.Equal( 7, rectangles.Length );
        Assert.All( rectangles.Skip( 2 ), Assert.Null );
        Assert.Empty( PdfTextReader.Rectangles( pdf, [], CancellationToken.None ) );
    }

    [ Fact( DisplayName = "A run on a turned and cropped page is measured where the rendered page shows its ink" ) ]
    public void MeasuresRunsAsThePageIsRendered()
    {
        var pdf = LaidOutPdf();
        var page = PdfTextReader.Read( pdf, CancellationToken.None ).Pages[ 1 ];
        var at = page.IndexOf( "B 23", StringComparison.Ordinal );
        Assert.True( at >= 0, page );

        var rectangle = Assert.Single( PdfTextReader.Rectangles( pdf, [ ( 2, at, "B 23" ) ], CancellationToken.None ) );
        using var image = SKBitmap.Decode( PdfRasterizer.RenderPagePng( pdf, 1, 144 ) );
        var ink = InkBounds( image );

        // The crop box is 540 by 720 points, shown turned: twice as many pixels at 144 dpi, wider than high.
        Assert.Equal( ( 1440, 1080 ), ( image.Width, image.Height ) );
        Assert.True( rectangle is { } run
            && Math.Abs( run.Left - ink.Left ) < InkTolerance
            && Math.Abs( run.Top - ink.Top ) < InkTolerance
            && Math.Abs( run.Right - ink.Right ) < InkTolerance
            && Math.Abs( run.Bottom - ink.Bottom ) < InkTolerance,
            $"{rectangle} against ink {ink}" );
        // Read upright the line runs from left to right; turned, it runs down the page and is higher than wide.
        Assert.True( rectangle is { Width: > 0 } turned && turned.Height * image.Height > turned.Width * image.Width, $"{rectangle}" );
    }

    /// <summary>The rectangle that holds every pixel darker than mid grey, in fractions of the image.</summary>
    private static Rect InkBounds( SKBitmap image )
    {
        const int midGrey = 128;
        var left = image.Width;
        var top = image.Height;
        var right = - 1;
        var bottom = - 1;
        for ( var y = 0; y < image.Height; y ++ )
        {
            for ( var x = 0; x < image.Width; x ++ )
            {
                if ( image.GetPixel( x, y ).Red >= midGrey )
                    continue;

                left = Math.Min( left, x );
                top = Math.Min( top, y );
                right = Math.Max( right, x );
                bottom = Math.Max( bottom, y );
            }
        }

        Assert.True( right >= left && bottom >= top, "The page image has no ink." );
        return new( ( double ) left / image.Width,
            ( double ) top / image.Height,
            ( right + 1.0 - left ) / image.Width,
            ( bottom + 1.0 - top ) / image.Height );
    }
}
