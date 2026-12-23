using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;
// Issue #689, its open point about a note that the book hides with `display: none`; the ticket asks that no note is lost without a word (#594).
// Books hide the notes that reading systems open in a window of their own. A print has no such window, so the notes it moves are printed.
public sealed partial class CoreSuite
{
    // The ways books hide them: a rule for the semantic type, a class, the style attribute, the hidden attribute, and a hidden section around all notes.
    public static TheoryData<string, string> HiddenNotes { get; } = new()
    {
        {
            "@namespace epub 'http://www.idpf.org/2007/ops'; aside[epub|type~='footnote'] { display: none }", ""
        },
        {
            ".skriveno { display: none !important }", "class='skriveno'"
        },
        {
            "", "style='display:none'"
        },
        {
            "", "hidden='hidden'"
        },
        {
            "section { display: none }", ""
        }
    };

    [ Theory( DisplayName = "A footnote the book hides is printed wherever the profile sets the notes, and stays hidden where the notes stay at their source" ) ]
    [ MemberData( nameof( HiddenNotes ) ) ]
    public async Task HiddenFootnotes( string css, string attributes )
    {
        var body = $"<h1>Glava</h1><p>Poziv<a id='p' href='#n' epub:type='noteref'>1</a> tekst.</p><section><aside id='n' epub:type='footnote' {attributes}><p>Skrivena napomena.</p></aside></section><p>Kraj.</p>";
        var book = await PrintBodyBook( css, "", body );
        var before = ResourceBytes( book );
        foreach ( var placement in new[] { null, "end-of-chapter", "end-of-book" } )
        {
            var output = await PrintNoteBook( book, placement );
            var printed = string.Concat( PdfPageTexts( output ) );
            Assert.Equal( 2, printed.Split( "Skrivena napomena." ).Length );
            Assert.True( placement is not null || printed.StartsWith( "Glava\nPoziv1 tekst.\nKraj.\nSkrivena napomena.", StringComparison.Ordinal ), "The note is not under the text of its page: " + printed );
            Assert.DoesNotContain( output.Layout.Findings, finding => finding.Kind == PrintFindingKind.FootnoteNotPrinted );
        }

        // The style attributes of a book print only where the profile asks for its inline CSS.
        var atSource = await PrintOnA6( book, PrintProfileStating( ( "footnotePlacement", "at-source" ), ( "sourceCss", true ) ) );
        Assert.DoesNotContain( "Skrivena", string.Concat( PdfPageTexts( atSource ) ), StringComparison.Ordinal );
        Assert.True( PrintLeftBook( book, before ), "Printing hidden footnotes changed the book" );
    }

    // Issue #689: the text of a page is read in the order of the book, also where a list, a table or a quotation stands between plain paragraphs. The
    // engine used to write those blocks first, which search and copying in the PDF then showed.
    [ Fact( DisplayName = "The text of a page is in the order of the book around lists, tables and quotations" ) ]
    public async Task PageTextInBookOrder()
    {
        const string body = "<h1>Glava</h1><p>Prvi.</p><ul><li><p>Drugi.</p></li></ul><p>Treći.</p><table><tr><td><p>Četvrti.</p></td></tr></table>"
            + "<p>Peti.</p><blockquote><p>Šesti.</p></blockquote><p>Sedmi.</p>";
        var output = await PrintNoteBook( await PrintBodyBook( "", "", body ), null );
        var printed = string.Concat( PdfPageTexts( output ) );
        int[] positions = [ .. new[]
        {
            "Glava", "Prvi.", "Drugi.", "Treći.", "Četvrti.", "Peti.", "Šesti.", "Sedmi."
        }
            .Select( text => printed.IndexOf( text, StringComparison.Ordinal ) ) ];

        Assert.DoesNotContain( - 1, positions );
        Assert.Equal( positions.Order(), positions );
    }
}
