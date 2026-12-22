using System.Text.RegularExpressions;
using PeachDrawing.PDF;
using Xunit;

namespace Vipl.BookProof.Tests;

// Where a print puts the letters of a text (#688): the vowel points of a right-to-left word, the words of a line with text of
// both directions, and the labels of a drawing. The expected places are those of UAX #9, of the font's own tables and of SVG,
// and a browser has the text there too.
public sealed partial class CoreSuite
{
    private const string PlacementFont = "LiberationSerif-Regular.woff", PlacementFontFile = "fonts/" + PlacementFont;

    private const string PlacementRules = "@font-face { font-family: 'Probni 688'; src: url(" + PlacementFontFile + ") } body, p, text { font-family: 'Probni 688' } p { font-size: 12pt; margin: 0 }";

    // Issue #688 (the title's "advanced output fidelity"): the tables of a font name the letters of Hebrew in the order they are read,
    // and the print gave them to it backwards. The points then stood under the letter after their own.
    [ Fact( DisplayName = "The vowel points of a printed Hebrew word stand at their own letters" ) ]
    public async Task HebrewPoints()
    {
        const string word = "\u05E9\u05C1\u05B8\u05DC\u05D5\u05B9\u05DD";
        var page = await PlacedText( $"<p dir='rtl'>{word}</p>" );
        Assert.All( word, letter => Assert.Single( page.Find( letter.ToString() ) ) );

        // The shin with its dot and the vav with its holam are one glyph each in this font, and the qamats has its anchor under the shin.
        var shin = Extent( "\u05E9\u05C1" );
        Assert.Equal( 0.75 * 16 * 600 / 2048, Extent( "\u05B8" ).Left - shin.Left, NearlyEqual );
        var vav = Extent( "\u05D5\u05B9" );
        Assert.InRange( vav.Left, Extent( "\u05DD" ).Right - 0.02, Extent( "\u05DC" ).Left );
        Assert.True( vav.Right - vav.Left < 4, $"The holam stands off its letter: {vav}" );
        return;

        ( double Left, double Right ) Extent( string letters )
        {
            var bounds = letters.Select( letter => page.GetBounds( page.Text.IndexOf( letter, StringComparison.Ordinal ), 1 )[ 0 ] ).ToArray();
            return ( bounds.Min( box => box.X ), bounds.Max( box => box.X + box.Width ) );
        }
    }

    // Issue #688 (the title's "advanced output fidelity"): in a line with text of both directions UAX #9 says where every word,
    // number and name stands, and the spaces are between them. The print put a year on the wrong side of the Latin word after it
    // and the space beside a Latin phrase at its other end, so that two words ran together, and the page number after a leader
    // backwards. A capital letter is a Hebrew one here, and the seen line is written from its left.
    [ Theory( DisplayName = "A printed line with text of both directions has every word, number and space where the text has them" ) ]
    [ InlineData( "rtl", "AB 1711 abc CD", "DC abc 1711 BA" ) ]
    [ InlineData( "rtl", "AB abc de CD", "DC abc de BA" ) ]
    [ InlineData( "rtl", "AB 17 18 CD", "DC 18 17 BA" ) ]
    [ InlineData( "rtl", "AB <bdi>abc</bdi> <bdi>de</bdi> CD", "DC de abc BA" ) ]
    [ InlineData( "ltr", "ab AB 17 CD cd", "ab DC 17 BA cd" ) ]
    [ InlineData( "ltr", "ab <span dir='rtl'>AB cd</span> ef", "ab cd BA ef" ) ]
    [ InlineData( "rtl", "<span class='entry'>AB</span>", "128…BA" ) ]
    public async Task LinesOfBothDirections( string direction, string text, string seen )
    {
        var hebrew = Regex.Replace( text, "[A-Z]", letter => ( ( char ) ( '\u05D0' + ( letter.Value[ 0 ] - 'A' ) ) ).ToString() );
        var page = await PlacedText( $"<p dir='{direction}'>{hebrew}</p>", " .entry::after { content: leader('.') '128' }" );
        var top = page.GetBounds( page.Text.IndexOf( '\u05D0', StringComparison.Ordinal ), 1 )[ 0 ].Y;
        var letters = Enumerable.Range( 0, page.Length )
            .Where( index => !char.IsWhiteSpace( page.Text[ index ] ) )
            .Select( index => ( Letter: page.Text[ index ], Box: page.GetBounds( index, 1 )[ 0 ] ) )
            .Where( letter => NearlyEqual( top, letter.Box.Y ) )
            .OrderBy( letter => letter.Box.X )
            .ToArray();
        var line = new StringBuilder();
        var end = letters[ 0 ].Box.X;
        foreach ( var ( letter, box ) in letters )
        {
            // A space of this font is 3 points wide.
            line.Append( ' ', ( int ) Math.Round( ( box.X - end ) / 3 ) );
            line.Append( letter is >= '\u05D0' and <= '\u05EA' ? ( char ) ( 'A' + ( letter - '\u05D0' ) ) : letter );
            end = box.X + box.Width;
        }

        Assert.Equal( seen, Regex.Replace( line.ToString(), @"\.{2,}", "…" ) );
    }

    // Issue #688 (the title's "advanced output fidelity"): charts state the anchor of their labels on the group around them and write
    // the lines of a text as tspans with an x of their own. The print ignored the one, so the labels stood beside their marks, and
    // began every such line with a space; and a label was centered without its kerning.
    [ Fact( DisplayName = "The labels of a printed drawing are centered on their place when the group around them says so, and each line of a text begins at its own place" ) ]
    public async Task LabelsOfDrawings()
    {
        const string labels = "<text x='100' y='20' text-anchor='middle'>Wave</text><g text-anchor='middle'><text x='100' y='40'>Wave</text></g>";
        const string lines = "<text x='50' y='60'>\n<tspan x='50' dy='0'>one</tspan>\n<tspan x='50' dy='14'>one</tspan>\n</text>";
        var page = await PlacedText( $"<svg xmlns='http://www.w3.org/2000/svg' width='200' height='90' viewBox='0 0 200 90' font-size='12'>{labels}{lines}</svg>" );
        var starts = page.Find( "one" ).Select( range => page.GetBounds( range.Start, range.Length )[ 0 ].X ).ToArray();
        Assert.Equal( 2, starts.Length );
        Assert.Equal( starts[ 0 ], starts[ 1 ], NearlyEqual );

        // A unit of the drawing is three quarters of a point.
        var center = starts[ 0 ] + 0.75 * 50;
        var centers = page.Find( "Wave" )
            .Select( range => page.GetBounds( range.Start, range.Length )[ 0 ] )
            .Select( box => box.X + box.Width / 2 )
            .ToArray();
        Assert.Equal( 2, centers.Length );
        Assert.All( centers, middle => Assert.Equal( center, middle, NearlyEqual ) );
    }

    /// <summary>The text of the first page of a book with that body, printed in a font that has Hebrew letters and their points.</summary>
    private static async Task<PdfPageText> PlacedText( string body, string rules = "" )
    {
        var book = await PrintBodyBook( PlacementRules + rules, "", body, font: ( PlacementFontFile, "font/woff", PrintTestFont( PlacementFont ) ) );
        var output = await PrintOnA6( book, PrintProfileStating() );
        Assert.Contains( output.Layout.Fonts, used => used.Face.Contains( "Liberation Serif", StringComparison.Ordinal ) );
        return PdfPageSource.Open( [ .. output.Pdf ] ).GetText( 0 );
    }
}
