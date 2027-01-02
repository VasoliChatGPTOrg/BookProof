using System.Text.RegularExpressions;
using PeachDrawing.PDF;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // #765. A raised backlink followed by bare text in a styled aside was reduced to a sliver below the
    // divider. Use synthetic words so the layout and PDF must agree on each line, including continuations.
    [ Theory( DisplayName = "A footnote without an inner paragraph fits its raised backlink and every line above the page margin" ) ]
    [ InlineData( 2, false ), InlineData( 14, null ), InlineData( 180, true ) ]
    public async Task BareFootnoteFitsTextArea( int length, bool? continues )
    {
        const string css = """
            p.keep-with-footnote {
                break-inside: avoid; page-break-inside: avoid; break-after: avoid; page-break-after: avoid;
            }
            aside.footnote {
                margin-top: .8em; margin-bottom: 1em; margin-left: 3em; font-size: .8em; text-indent: 0;
                page-break-before: avoid; break-before: avoid; display: footnote; text-align: justify;
                break-inside: avoid; page-break-inside: avoid;
            }
            """;
        var passage = string.Concat( Enumerable.Repeat( "Duža rečenica sa nekoliko reči u istom pasusu. ", 14 ) );
        var markers = Enumerable.Range( 1, length ).Select( index => $"glyph{index:D3}" ).ToArray();
        var chapter = $"""
            <p class="keep-with-footnote">{passage}Poziv<a class="footnote" id="fn10" href="#n10" epub:type="noteref"><sup>10</sup></a></p>
            <aside class="footnote" id="n10" epub:type="footnote"><a href="#fn10"><sup>10</sup></a>
            {string.Join( " ", markers )}</aside>
            <h3>Nastavak</h3><p>Završetak.</p>
            """;
        var book = await PrintBodyBook( css, "", chapter, rootAttributes: " xmlns:epub='http://www.idpf.org/2007/ops'" );
        var output = await PrintOnA6( book, PrintProfileStating( ( "sourceCss", true ), ( "header", "none" ), ( "footer", "none" ) ) );
        var pdf = PdfPageSource.Open( [ .. output.Pdf ] );
        var pages = Enumerable.Range( 0, pdf.PageCount ).Select( pdf.GetText ).ToArray();
        const string marker = @"glyph\d{3}";
        Assert.Equal( markers, pages.SelectMany( page => Regex.Matches( page.Text, marker ) ).Select( match => match.Value ) );
        Assert.Equal( output.Layout.PageCount, pdf.PageCount );
        var call = Assert.Single( pages, page => page.Text.Contains( "Poziv", StringComparison.Ordinal ) );
        Assert.Contains( markers[ 0 ], call.Text, StringComparison.Ordinal );
        if ( continues is { } expected )
        {
            Assert.Equal( expected, pages.Any( page => page != call && Regex.IsMatch( page.Text, marker ) ) );
        }
        Assert.Single( pages, page => page.Text.Contains( "Nastavak", StringComparison.Ordinal ) );
        Assert.DoesNotContain( output.Layout.Findings, finding => finding.Kind is PrintFindingKind.FootnoteNotPrinted or PrintFindingKind.FootnoteOnDifferentPage );

        const double glyphTolerance = 0.5;
        foreach ( var page in output.Layout.Pages )
        {
            var printed = pages[ page.Index ];
            var words = Regex.Matches( printed.Text, marker );
            var runs = page.TextRuns.Where( run => Regex.IsMatch( run.Text, marker ) ).ToArray();
            Assert.Equal( words.Select( word => word.Value ), runs.SelectMany( run => Regex.Matches( run.Text, marker ) ).Select( match => match.Value ) );
            if ( words.Count == 0 )
                continue;

            var bottom = page.TextArea.Top + page.TextArea.Height;
            Assert.All( runs, run => Assert.InRange( run.Bounds.Top + run.Bounds.Height, page.TextArea.Top, bottom + PrintMeasureTolerance ) );
            var boxes = words.SelectMany( word => printed.GetBounds( word.Index, word.Length ) ).ToArray();
            Assert.All( boxes, box => Assert.InRange( box.Y + box.Height, page.TextArea.Top, bottom + glyphTolerance ) );
            var first = boxes.Min( box => box.Y );
            if ( printed == call )
            {
                var labels = Regex.Matches( printed.Text, @"(?<!\d)10(?!\d)" );
                var positions = labels.Select( label => Assert.Single( printed.GetBounds( label.Index, label.Length ) ) ).OrderBy( box => box.Y );
                Assert.Collection( positions, reference => Assert.True( reference.Y < first ),
                    backlink => Assert.InRange( backlink.Y + backlink.Height, first - glyphTolerance, bottom + glyphTolerance ) );
            }
            var body = Regex.Matches( printed.Text, "Poziv|Nastavak|Završetak" );
            Assert.All( body.SelectMany( word => printed.GetBounds( word.Index, word.Length ) ),
                box => Assert.True( box.Y + box.Height <= first + glyphTolerance, $"The first note line overlaps the body on page {page.Index + 1}" ) );
        }
    }
}
