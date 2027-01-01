using PeachDrawing.PDF;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// Issues #427 and #450 ("resolve author CSS ... deterministically"; "preserve/override source CSS precisely"): a print joins the documents
// of a book in one flow, and each of them keeps the styles it has by itself: its own stylesheets, and what they ask of its root and body.
public sealed partial class CoreSuite
{
    /// <summary>How far the rules of these tests move a paragraph to the right.</summary>
    private const double StyledIndent = 50;

    private const string StyledBase = "html, body, p { margin: 0; padding: 0 } p { font-size: 10pt }", LinkedBase = "<link rel='stylesheet' href='osnova.css'/>";

    // Every sheet applied to the whole book, so what a cover states for itself, as covers do, centred and moved the chapters behind it.
    [ Theory( DisplayName = "The styles of one document reach no other document of the print" ) ]
    [ InlineData( "<style>body { text-align: center } p { margin-left: 50pt }</style>" ) ]
    [ InlineData( "<link rel='stylesheet' href='korice.css'/>" ) ]
    [ InlineData( "<style>@import url(korice.css);</style>" ) ]
    [ InlineData( "<style>@import 'uvoz.css';</style>" ) ]
    public async Task StylesOfOneDocument( string ownStyle )
    {
        ( string Path, string Css )[] sheets = [ ( "osnova.css", StyledBase ), ( "korice.css", "body { text-align: center } p { margin-left: 50pt }" ), ( "uvoz.css", "@import url( \"korice.css\" );" ) ];
        var plain = await StyledLines( sheets, ( LinkedBase, "", "", "<p>Korice</p>" ), ( LinkedBase, "", "", "<p>Prva</p>" ), ( LinkedBase, "", "", "<p>Druga</p>" ) );
        var styled = await StyledLines( sheets, ( LinkedBase + ownStyle, "", "", "<p>Korice</p>" ), ( LinkedBase, "", "", "<p>Prva</p>" ), ( LinkedBase, "", "", "<p>Druga</p>" ) );

        Assert.True( styled[ 0 ].Place.Left > plain[ 0 ].Place.Left + StyledIndent, $"The style of the first document does not apply to it: {styled[ 0 ]}" );
        Assert.Equal( plain[ 1 .. ], styled[ 1 .. ] );
    }

    // The root of a document was left out of the flow with its class and its ID, and its body became an element of another type, so
    // rules that ask something of either, as the books of Japanese publishers do on the root (html.vrtl), applied to nothing.
    [ Theory( DisplayName = "A rule that asks something of the root or the body applies to the documents whose root and body answer it" ) ]
    [ InlineData( "html.uvucen p" ) ]
    [ InlineData( ".uvucen body > p" ) ]
    [ InlineData( ":root.uvucen p" ) ]
    [ InlineData( "html#koren p" ) ]
    [ InlineData( "body.telo p" ) ]
    [ InlineData( "html.uvucen > body.telo > p" ) ]
    [ InlineData( "body#telo p" ) ]
    [ InlineData( "#telo p" ) ]
    [ InlineData( "body:not(.obicno) p" ) ]
    [ InlineData( "html[lang|='en'] p" ) ]
    public async Task ConditionsOnRootAndBody( string selector )
    {
        Assert.Equal( await Places( "" ), Moved( await Places( $"{selector} {{ margin-left: 50pt }}" ), 0, StyledIndent ) );
        return;

        static Task<StyledLine[]> Places( string css ) => StyledLines( [ ( "osnova.css", StyledBase + css ) ],
            ( LinkedBase, " lang='sr' xml:lang='sr'", " class='obicno'", "<p>Prva</p>" ),
            ( LinkedBase, " id='koren' class='uvucen' lang='en' xml:lang='en'", " id='telo' class='telo'", "<p>Druga</p>" ) );
    }

    // Issue #594 gave an ID that several documents use another name in the flow, which took the rules for that ID from all but one of them.
    [ Fact( DisplayName = "A rule for an ID applies in every document that has the ID, and an ID of a body is a place links lead to" ) ]
    public async Task RulesForRepeatedIds()
    {
        const string chapter = "<p id='uvod'>Uvod</p>";
        var plain = await Print( "" );
        var styled = await Print( " #uvod { margin-left: 50pt }" );

        Assert.Equal( StyledPlaces( plain.Layout ), Moved( StyledPlaces( styled.Layout ), 0, 0, StyledIndent, StyledIndent ) );
        Assert.Equal( 2, Assert.Single( PdfPageSource.Open( [ .. styled.Pdf ] ).GetLinks( 0 ) ).Destination?.PageIndex );
        return;

        static async Task<PrintOutput> Print( string css ) => await PrintOnA6(
            await StyledBook( [ ( "osnova.css", StyledBase + css ) ],
                ( LinkedBase, "", "", "<p>Prva</p><p><a href='c2.xhtml#telo'>veza</a></p>" ), ( LinkedBase, "", "", chapter ), ( LinkedBase, "", " id='telo'", chapter ) ),
            PrintProfileStating() );
    }

    // Issue #594 gave an ID that several documents use another name in the flow, and only the links followed it. A drawing names its gradient, pattern,
    // clip, mask, filter or marker by ID in an attribute, a style or a style element of its own, and programs write the same few IDs and classes into
    // every drawing, so the drawing of a later chapter lost its colours or took those of an earlier one (#450: "preserve/override source CSS precisely").
    [ Theory( DisplayName = "A drawing keeps its own colours, clips and classes where another document uses the same names" ) ]
    [ InlineData( "<rect width='100' height='50' fill='url(#~)'/>" ) ]
    [ InlineData( "<rect width='100' height='50' style='stroke: url( \"#~\" ) green; fill: none; stroke-width: 9'/>" ) ]
    [ InlineData( "<style>.st0 { fill: url(#~) }</style><rect class='st0' width='100' height='50'/>" ) ]
    [ InlineData( "<style>.st~ { fill: COLOUR }</style><rect class='st~' width='100' height='50'/>" ) ]
    [ InlineData( "<clipPath id='k~'><rect width='WIDTH' height='50'/></clipPath><rect width='100' height='50' clip-path='url(#k~)'/>" ) ]
    [ InlineData( "<linearGradient id='d~' xlink:href='#~' x2='0.5'/><rect width='100' height='50' fill='url(#d~)'/>" ) ]
    public async Task NamesOfDrawings( string drawing )
    {
        var apart = await Print( "boja", "druga" );
        var alike = await Print( "boja", "boja" );
        var another = await Print( "boja", "boja", "red" );
        Assert.Equal( apart.Pdf.AsSpan(), alike.Pdf.AsSpan() );
        Assert.False( another.Pdf.SequenceEqual( alike.Pdf ), "The colour of the second drawing is not in the print" );
        return;

        async Task<PrintOutput> Print( string first, string second, string secondColour = "blue" ) => await PrintOnA6(
            await StyledBook( [ ( "osnova.css", StyledBase ) ], ( LinkedBase, "", "", Drawn( first, "red" ) ), ( LinkedBase, "", "", Drawn( second, secondColour ) ) ),
            PrintProfileStating() );

        string Drawn( string id, string colour ) =>
            $"<p>Crtež</p><svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='100' height='50'><linearGradient id='{id}'><stop stop-color='{colour}'/>"
            + $"<stop offset='1' stop-color='white'/></linearGradient>{drawing.Replace( "~", id, StringComparison.Ordinal ).Replace( "COLOUR", colour, StringComparison.Ordinal ).Replace( "WIDTH", colour == "red" ? "20" : "70", StringComparison.Ordinal )}</svg>";
    }

    // The cascade of a document compares the order in which that document states its stylesheets, whichever order another one has.
    [ Fact( DisplayName = "Two documents that state the same stylesheets in opposite order each keep their own" ) ]
    public async Task OrderOfStylesheets()
    {
        const string near = "<link rel='stylesheet' href='blizu.css'/>", far = "<link rel='stylesheet' href='daleko.css'/>";
        Assert.Equal( await Places( "", "", "" ), Moved( await Places( near + far, far + near, near + far ), StyledIndent, 10, StyledIndent ) );
        return;

        static Task<StyledLine[]> Places( params string[] heads ) => StyledLines(
            [ ( "osnova.css", StyledBase ), ( "blizu.css", "p { margin-left: 10pt }" ), ( "daleko.css", "p { margin-left: 50pt }" ) ],
            [ .. heads.Select( head => ( LinkedBase + head, "", "", "<p>Tekst</p>" ) ) ] );
    }

    // Issue #457 (title page in the look of the book): the pages the print adds have no stylesheets of their own; they take those of most documents.
    [ Fact( DisplayName = "A page the print adds has the styles most documents of the book share" ) ]
    public async Task StylesOfAddedPages()
    {
        var plain = await Places( "" );
        var styled = await Places( "body { padding-left: 50pt }" );

        Assert.Equal( 3, plain[ ^ 1 ].Page );
        Assert.Equal( plain.Select( line => line.Place.Left + ( line.Page == 0 ? 0 : StyledIndent ) ), styled.Select( line => line.Place.Left ) );
        return;

        static async Task<StyledLine[]> Places( string css )
        {
            const string own = "<link rel='stylesheet' href='knjiga.css'/>";
            var book = await StyledBook( [ ( "osnova.css", StyledBase ), ( "knjiga.css", css ) ],
                ( LinkedBase, "", "", "<p>Korice</p>" ),
                ( LinkedBase + own, "", "", "<h1>Prva</h1>" ),
                ( LinkedBase + own, "", "", "<h1>Druga</h1>" ) );
            var layout = ( await PrintOnA6( book, PrintProfileStating( ( "tocMode", "generate-from-headings" ), ( "tocPlacement", "end" ) ) ) ).Layout;

            // The page numbers of the contents stand at the right margin, which the rule leaves where it is.
            return [ .. StyledPlaces( layout ).Where( line => !line.Words.All( char.IsAsciiDigit ) ) ];
        }
    }

    // Issue #449 (print of a book in vertical writing): Japanese books state the writing mode for a class of the root.
    [ Fact( DisplayName = "A book whose root has a class for vertical writing is printed in vertical writing" ) ]
    public async Task VerticalWritingOfRootClass()
    {
        var text = string.Concat( Enumerable.Range( 1, VerticalParagraphs ).Select( number => $"<p>Pasus{number} ima nekoliko običnih reči do kraja{number}.</p>" ) );
        var stated = await StyledLines( [ ( "osnova.css", StyledBase + " html { -epub-writing-mode: vertical-rl }" ) ], ( LinkedBase, "", "", text ), ( LinkedBase, "", "", text ) );
        var asked = await StyledLines( [ ( "osnova.css", StyledBase + " html.vrtl { -epub-writing-mode: vertical-rl }" ) ],
            ( LinkedBase, " class='vrtl'", "", text ), ( LinkedBase, " class='vrtl'", "", text ) );

        Assert.Equal( stated, asked );
    }

    /// <summary>A run of text and its place in the print.</summary>
    private sealed record StyledLine( string Words, int Page, PrintRect Place );

    private static async Task<StyledLine[]> StyledLines( ( string Path, string Css )[] sheets,
        params ( string Head, string Root, string Body, string Text )[] documents ) =>
        StyledPlaces( ( await PrintOnA6( await StyledBook( sheets, documents ), PrintProfileStating() ) ).Layout );

    private static StyledLine[] StyledPlaces( PrintLayout layout ) =>
        [ .. layout.Pages.SelectMany( page => page.TextRuns.Select( run => new StyledLine( run.Text, page.Index, Rounded( run.Bounds ) ) ) ) ];

    /// <summary>The lines without the distances a rule is to have moved each of them by.</summary>
    private static StyledLine[] Moved( StyledLine[] lines, params double[] distances ) =>
        [ .. lines.Zip( distances, ( line, distance ) => line with
        {
            Place = Rounded( line.Place, distance )
        } ) ];

    private static PrintRect Rounded( PrintRect place, double moved = 0 ) =>
        new( Math.Round( place.Left - moved, 1 ),
            Math.Round( place.Top, 1 ),
            Math.Round( place.Width, 1 ),
            Math.Round( place.Height, 1 ) );

    /// <summary>A book of documents <c>c0.xhtml</c>, <c>c1.xhtml</c> and so on, each with its head, the attributes of its root and body, and its text, and of stylesheets.</summary>
    private static Task<Book> StyledBook( ( string Path, string Css )[] sheets, params ( string Head, string Root, string Body, string Text )[] documents ) =>
        SpineBook( "stilovi.epub",
            [ .. documents.Select( ( document, index ) => ( $"c{index}.xhtml",
                $"<html xmlns='http://www.w3.org/1999/xhtml'{document.Root}><head><title>Dokument</title>{document.Head}</head><body{document.Body}>{document.Text}</body></html>" ) ) ],
            [],
            sheets );
}
