using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.PrintModel.Localization;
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
        var placed = await LetterDistances( words, $"<p>{words} <em>{words}</em> {words}</p><p>{words} <strong>{words}</strong></p>", "", PrintTestFont( "SourceSans3-Regular.ttf" ) );
        Assert.Equal( 5, placed.Length );
        var upright = placed[ 0 ];
        Assert.All( placed[ 1 .. 4 ], distances => Assert.Equal( upright, distances, NearlyEqual ) );
        var emboldened = placed[ 4 ].Zip( upright, ( bold, plain ) => bold - plain ).ToArray();
        Assert.True( emboldened[ 0 ] > 0.1 );
        Assert.All( emboldened, added => Assert.Equal( emboldened[ 0 ], added, NearlyEqual ) );
    }

    // Issue #688 (the title's "advanced output fidelity"): many older TrueType fonts, and the ones word processors embed, have their
    // kerning only in the kern table, which GPOS replaced. The print set their text without any, so a line was wider than in a browser and
    // could break elsewhere. DejaVu Serif states the same kerning in both tables: without the newer one it has to print the same distances.
    [ Fact( DisplayName = "A font that has its kerning only in the old kern table prints kerned like one with a GPOS table, and without kerning where the book turns it off" ) ]
    public async Task OldKerningTable()
    {
        const string words = "AVATAR To.";
        const string body = $"<p>{words}</p><h6>{words}</h6>", unkerned = " p, h6 { font: 12pt 'Probni 688' } h6 { font-kerning: none }";
        var font = PrintTestFont( "DejaVuSerif-Italic.ttf" );
        const string face = "DejaVu Serif Italic";
        var stated = await LetterDistances( words, body, unkerned, font, face );
        var old = await LetterDistances( words, body, unkerned, WithoutTable( font, "GPOS" ), face );
        Assert.True( stated is [ var kerned, var plain ] && kerned[ 0 ] < plain[ 0 ] - 0.3, "The font kerns no pair of the text" );
        Assert.All( stated.Zip( old ), pair => Assert.Equal( pair.First, pair.Second, NearlyEqual ) );
    }

    // Issue #688 (the title's "advanced output fidelity"): a book may write an accented letter as the letter and an accent, as files made
    // on macOS do. Most fonts have the accented letters and no accent alone (Noto Sans Thai has š and ž and no caron), and in them the
    // print lost every such accent: "što žena" came out as "sto zena". Where the accent is a glyph of its own, as over a stressed
    // Cyrillic letter, letter spacing pushed it off its letter, while CSS Text 3, section 1.4, spaces both as one character.
    [ Fact( DisplayName = "A letter written with a separate accent prints as the accented letter of the font, and an accent that is a glyph of its own stays on its letter in spaced text" ) ]
    public async Task SeparateAccents()
    {
        const string words = "što žena", stressed = "ка\u0301ко", spaced = " p, h6 { font: 12pt 'Probni 688' } h6 { letter-spacing: 3pt }";
        var separate = words.Normalize( NormalizationForm.FormD );
        var font = PrintTestFont( "NotoSansThaiSubset.ttf" );
        const string face = "Noto Sans Thai Regular";
        var stated = Assert.Single( await LetterDistances( words, $"<p>{words}</p>", "", font, face ) );
        var printed = Assert.Single( await LetterDistances( separate, $"<p>{separate}</p>", "", font, face ) );

        // Both characters read back from the one glyph of the accented letter, each from a half of its width.
        double[] expected = [ stated[ 0 ] / 2,
            stated[ 0 ] / 2,
            .. stated[ 1 .. 4 ],
            stated[ 4 ] / 2,
            stated[ 4 ] / 2,
            .. stated[ 5 .. ] ];
        Assert.Equal( expected, printed, NearlyEqual );

        var placed = await LetterDistances( stressed, $"<p>{stressed}</p><h6>{stressed}</h6>", spaced, PrintTestFont( "SourceSans3-Regular.ttf" ) );
        Assert.Equal( 2, placed.Length );
        Assert.Equal( [ 3, 0, 3, 3 ], placed[ 1 ].Zip( placed[ 0 ], ( wide, narrow ) => wide - narrow ), NearlyEqual );
    }

    /// <summary>
    /// For each place of the words on the first page of a book in that font and with those rules, the distances from the start of each letter
    /// to the start of the next, in points. The slant of an italic moves both by the same amount.
    /// </summary>
    private static async Task<double[][]> LetterDistances( string words, string body, string rules, byte[] font, string? face = null )
    {
        var output = await PrintOnA6( await PrintFontBook( PrintTestFace + rules, body, font ), PrintProfileStating() );
        var page = PdfPageSource.Open( [ .. output.Pdf ] ).GetText( 0 );
        Assert.Contains( output.Layout.Fonts, used => face is null ? IsTestFont( used ) : used.Face == face );
        return [ .. page.Find( words ).Select( range => Enumerable.Range( range.Start, words.Length - 1 ).Select( index => Left( index + 1 ) - Left( index ) ).ToArray() ) ];

        double Left( int index ) => page.GetBounds( index, 1 )[ 0 ].X;
    }

    private static bool NearlyEqual( double expected, double actual ) => Math.Abs( expected - actual ) < 0.02;

    // Issue #688 (the title's "advanced output fidelity"; #592 "Test font licensing/subsetting/embedding"): an OpenType font with
    // PostScript outlines, which most .otf files are, used to go into the PDF whole, and as a kind of font ISO 32000-1 (Table 126) does
    // not allow for such outlines. The PDF holds only the glyphs of the text now, and the text still reads back.
    [ Fact( DisplayName = "An OpenType font with PostScript outlines goes into the PDF with only the glyphs the text uses, and the text reads back" ) ]
    public async Task PostScriptOutlinesAreSubset()
    {
        var font = PrintTestFont( "SourceCodePro-Regular.otf" );
        var output = await PrintOnA6( await PrintFontBook( PrintTestFace, PrintMixedScripts, font ), PrintProfileStating() );
        Assert.Contains( output.Layout.Fonts, used => used.Face == "Source Code Pro" );
        Assert.True( PdfHoldsText( output.Pdf, "/CIDFontType0C" ) && output.Pdf.Length < font.Length / 4, $"A PDF of {output.Pdf.Length} bytes holds more than the glyphs of its text" );
        Assert.Contains( "Štampa kurzivom i Друго поглавље.", PdfText( output ), StringComparison.Ordinal );
    }

    // Issue #688 ("Test font licensing/subsetting/embedding"): a font the book ships obfuscated (EPUB 3.3, section 4.4) prints in its own
    // face, under the license it states once it is opened. The print named no reason when it fell back for such a font, and claimed to
    // use a damaged one whose rights it could not read; now it names every font file that gave no face, unless another file of the same
    // rule did. The book keeps the bytes it was opened with.
    [ Fact( DisplayName = "A font the book ships obfuscated prints in its own face and by its own license, and a font file that gives no face is reported unless another file of its rule stands in" ) ]
    public async Task ObfuscatedAndDamagedFonts()
    {
        var font = PrintTestFont( "SourceSans3-Regular.ttf" );
        var restricted = WithFsType( font, FontEmbeddingRights.RestrictedLicense );
        var ( notLoaded, forbidden ) = ( ( PrintFindingKind.BookFontNotLoaded, ErrorText.Format( PrintText.PrintBookFontNotLoaded, PrintTestFontPath ) ),
            ( PrintFindingKind.FontLicenseForbidsEmbedding,
                ErrorText.Format( PrintText.PrintBookFontNotEmbedded, ErrorText.Format( PrintModelText.PrintFontLicenseForbidsEmbedding, PrintTestFontPath, $"0x{FontEmbeddingRights.RestrictedLicense:X4}" ) ) ) );
        ( string Source, byte[] Font, bool Listed, ( PrintFindingKind, string )[] Findings )[] cases = [ ( "url(fonts/probni.ttf)", Obfuscated( font ), true, [] ),
            ( "url(fonts/probni.ttf)", Obfuscated( restricted ), true, [ forbidden ] ),
            ( "url(fonts/probni.ttf)", Obfuscated( font ), false, [ notLoaded ] ),
            ( "url(fonts/probni.ttf)", font[ .. 3000 ], false, [ notLoaded ] ),
            ( "url(fonts/probni.ttf) format('embedded-opentype')", font, false, [ notLoaded ] ),
            ( "url(fonts/probni.ttf), url(fonts/drugi.ttf)", font[ .. 3000 ], false, [] ) ];
        foreach ( var ( source, bytes, listed, findings ) in cases )
        {
            var book = await PrintFontBook( $"@font-face {{ font-family: 'Probni 688'; src: {source} }} body {{ font-family: 'Probni 688', serif }}", PrintMixedScripts, bytes );
            book.Resources[ "OEBPS/fonts/drugi.ttf" ] = [ .. font ];
            if ( listed )
            {
                book.Resources[ "META-INF/encryption.xml" ] = [ .. Encoding.UTF8.GetBytes( PrintEncryptionFile ) ];
            }

            var before = ResourceBytes( book );
            var output = await PrintOnA6( book, PrintProfileStating() );
            var described = $"{source}, {bytes.Length} bytes, listed as obfuscated: {listed}";
            Assert.True( UsesTestFont( output ) == ( findings.Length == 0 ), $"{described}: the print set the text in {Faces( output )}" );
            Assert.Equal( findings,
                output.Layout.Findings.Where( finding => finding.Kind is PrintFindingKind.BookFontNotLoaded or PrintFindingKind.FontEmbeddingRightsUnknown or PrintFindingKind.FontLicenseForbidsEmbedding )
                    .Select( finding => ( finding.Kind, finding.Message ) ) );
            Assert.True( SameResources( book, before ), $"{described}: printing changed the resources of the book" );
        }
    }

    private const string PrintEncryptionFile = """
        <encryption xmlns="urn:oasis:names:tc:opendocument:xmlns:container" xmlns:enc="http://www.w3.org/2001/04/xmlenc#">
          <enc:EncryptedData>
            <enc:EncryptionMethod Algorithm="http://www.idpf.org/2008/embedding"/>
            <enc:CipherData><enc:CipherReference URI="OEBPS/fonts/probni.ttf"/></enc:CipherData>
          </enc:EncryptedData>
        </encryption>
        """;

    /// <summary>The font obfuscated for the print fixture, whose package identifier is "stilovi": its SHA-1, as sha1sum gives it, over the first 1040 bytes.</summary>
    private static byte[] Obfuscated( byte[] font )
    {
        var key = Convert.FromHexString( "692c1352d0ce0f2c15a86dc613575fc9ef7cf5bf" );
        return [ .. font.Select( ( value, index ) => index < 1040 ? ( byte ) ( value ^ key[ index % key.Length ] ) : value ) ];
    }
}
