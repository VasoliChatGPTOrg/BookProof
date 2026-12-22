using PeachDrawing.PDF;
using Xunit;

namespace Vipl.BookProof.Tests;
// Issue #688 (follow-up to #592 and #597; "Test font licensing/subsetting/embedding, WOFF2/installed font fallback"): what becomes
// of the font files a book brings when the print sets its text in them. The fonts are the test assets CoreSuite.PrintFontRights.cs
// describes.
public sealed partial class CoreSuite
{
    private const string PrintTestFace = "@font-face { font-family: 'Probni 688'; src: url(fonts/probni.ttf) } body { font-family: 'Probni 688', serif }";

    // Issue #688 (the title's "advanced output fidelity"): a book that brings only the upright face of its font has its italic and bold
    // simulated. The PDF used to hold a kerned word in the simulated italic, and the first one after it, at the font's plain widths, and
    // a kerned word in the simulated bold without the width layout adds to it, so the gaps beside them came out wrong.
    [ Fact( DisplayName = "The letters of a word in a simulated italic stand as far apart as in the upright face, before and after it, and those in a simulated bold wider by the same amount each" ) ]
    public async Task SimulatedStylesKeepTheirKerning()
    {
        const string words = "AVATAR To.";
        var book = await PrintFontBook( PrintTestFace, $"<p>{words} <em>{words}</em> {words}</p><p>{words} <strong>{words}</strong></p>", PrintTestFont( "SourceSans3-Regular.ttf" ) );
        var output = await PrintOnA6( book, PrintProfileStating() );
        var page = PdfPageSource.Open( [ .. output.Pdf ] ).GetText( 0 );
        var placed = page.Find( words ).Select( range => Distances( range.Start ) ).ToArray();
        Assert.True( UsesTestFont( output ) && placed.Length == 5, "The words were not set in the font of the book: " + page.Text );
        var upright = placed[ 0 ];
        Assert.All( placed[ 1 .. 4 ], distances => Assert.Equal( upright, distances, NearlyEqual ) );
        var emboldened = placed[ 4 ].Zip( upright, ( bold, plain ) => bold - plain ).ToArray();
        Assert.True( emboldened[ 0 ] > 0.1 );
        Assert.All( emboldened, added => Assert.Equal( emboldened[ 0 ], added, NearlyEqual ) );
        return;

        // From the start of each letter to the start of the next. The slant of an italic moves both by the same amount.
        double[] Distances( int start ) => [ .. Enumerable.Range( start, words.Length - 1 ).Select( index => Left( index + 1 ) - Left( index ) ) ];

        double Left( int index ) => page.GetBounds( index, 1 )[ 0 ].X;

        static bool NearlyEqual( double expected, double actual ) => Math.Abs( expected - actual ) < 0.02;
    }
}
