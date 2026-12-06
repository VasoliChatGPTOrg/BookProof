using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// Where a print sets the footnotes of a book (#460, setting footnotePlacement): where the book has them, at the foot of
// the page of their call, behind their chapter or behind the book, without changing the book.
internal sealed partial class CoreSuite
{
    private async Task PrintNoteChecks()
    {
        const string first = "<h1>Prva glava</h1><p>Tekst prve<a id='p1' href='#n1' epub:type='noteref'>1</a> i dalje<a id='p2' href='#n2' epub:type='noteref'>2</a>.</p>"
            + "<aside id='n1' epub:type='footnote'><p>Prva napomena.</p></aside><aside id='n2' epub:type='footnote'><p>Druga napomena.</p></aside>"
            + "<p>Kraj prve glave<a href='#e1' epub:type='noteref'>a</a>.</p><aside id='e1' epub:type='endnote'><p>Završna napomena.</p></aside>";
        const string second = "<h1>Druga glava</h1><aside id='n3' role='doc-footnote'><p>Трећа напомена.</p></aside><p>Tekst druge<a href='#n3' role='doc-noteref'>3</a>"
            + " i opet<a href='#n3' epub:type='noteref'>3</a>.</p><p>Kraj druge glave.</p>";
        var book = await PrintMatterBook( PrintMatterMetadata, first, second ).ConfigureAwait( false );

        // Issue #460 ("print placement at page/section/end according to profile"; mockup field footnotePlacement with At
        // source, Bottom of page, End of chapter, End of book): the profile's choice is read as one placement; a profile
        // that states none keeps the placement at the foot of the page that #522 introduced and its tests describe.
        await Test( "The footnote placement of a print profile is read as one of four placements, and an unstated profile keeps footnotes at the foot of the page",
            () =>
            {
                ( string? Stated, PrintNotePlacement Placement )[] cases =
                [
                    ( null, PrintNotePlacement.Unstated ), ( "at-source", PrintNotePlacement.AtSource ), ( "bottom-of-page", PrintNotePlacement.BottomOfPage ),
                    ( "end-of-chapter", PrintNotePlacement.EndOfChapter ), ( "end-of-book", PrintNotePlacement.EndOfBook )
                ];
                foreach ( var ( stated, placement ) in cases )
                {
                    var profile = stated is null ? PrintProfileStating() : PrintProfileStating( ( "footnotePlacement", stated ) );
                    Check( PrintNotePlacements.Read( profile ) == placement, $"The placement {stated ?? "(unstated)"} was not read as {placement}" );
                }

                Check( PrintSettingsAreKnown( [ "footnotePlacement" ] ) && PrintSettingRegistry.Find( "footnotePlacement" )!.Choices.SequenceEqual( [ "at-source", "bottom-of-page", "end-of-chapter", "end-of-book" ] ),
                    "The registry does not offer the four placements this reader knows" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #460 ("preserve source anchors and footnote/endnote links, print placement at page/section/end according
        // to profile"; "reuse semantic references and notes; no canonical modifications"; "test ... moved notes"): the
        // footnotes stand where the profile says, in the order of their first calls; an endnote and the text never move;
        // a moved note keeps the source anchors of its text; the book keeps every byte.
        await Test( "Footnotes are printed where the book has them, at the foot of the page, behind their chapter or behind the book, in the order of their calls and with their source anchors",
            async () =>
            {
                var before = ResourceBytes( book );
                var atSource = ( await Print( book, "at-source" ).ConfigureAwait( false ) ).Layout;
                Check( Flow( atSource ) == "Prva glava Tekst prve 1 i dalje 2 . Prva napomena. Druga napomena. Kraj prve glave a . Završna napomena. | Druga glava Трећа напомена. Tekst druge 3 i opet 3 . Kraj druge glave.",
                    "Notes printed at their source are not where the book has them: " + Flow( atSource ) );

                var unstated = ( await Print( book, null ).ConfigureAwait( false ) ).Layout;
                var bottom = ( await Print( book, "bottom-of-page" ).ConfigureAwait( false ) ).Layout;
                Check( Flow( bottom ) == "Prva glava Tekst prve 1 i dalje 2 . Kraj prve glave a . Završna napomena. | Druga glava Tekst druge 3 i opet 3 . Kraj druge glave." && PrintPagesText( unstated ) == PrintPagesText( bottom ),
                    "Footnotes at the foot of the page did not leave the text with the endnote in place, or an unstated profile did otherwise: " + Flow( bottom ) );

                var chapter = ( await Print( book, "end-of-chapter" ).ConfigureAwait( false ) ).Layout;
                Check( Flow( chapter ) == "Prva glava Tekst prve 1 i dalje 2 . Kraj prve glave a . Završna napomena. Prva napomena. Druga napomena. | Druga glava Tekst druge 3 i opet 3 . Kraj druge glave. Трећа напомена.",
                    "The footnotes do not follow the text of their chapter in the order of their calls: " + Flow( chapter ) );

                var end = ( await Print( book, "end-of-book" ).ConfigureAwait( false ) ).Layout;
                Check( Flow( end ) == "Prva glava Tekst prve 1 i dalje 2 . Kraj prve glave a . Završna napomena. | Druga glava Tekst druge 3 i opet 3 . Kraj druge glave. | Prva napomena. Druga napomena. Трећа напомена.",
                    "The footnotes of the book do not follow its last chapter on a page of their own: " + Flow( end ) );

                foreach ( var word in new[] { "Prva napomena", "Druga napomena", "Трећа" } )
                {
                    Check( AnchorOf( atSource, word ) is { } anchor && AnchorOf( chapter, word ) == anchor && AnchorOf( end, word ) == anchor, "A moved footnote lost the source anchor of its text: " + word );
                }

                Check( ( await Print( book, "end-of-book" ).ConfigureAwait( false ) ).Pdf.SequenceEqual( ( await Print( book, "end-of-book" ).ConfigureAwait( false ) ).Pdf ) && end.Findings.All( finding => finding.Kind == PrintFindingKind.MissingGlyph ),
                    "The same placement did not give the same PDF, or moving notes was reported as a problem" );
                Check( PrintLeftBook( book, before ), "Placing footnotes changed the book" );
                return;

                static StructureAnchor? AnchorOf( PrintLayout layout, string text ) => layout.Pages.SelectMany( page => page.TextRuns ).First( run => run.Text.Contains( text, StringComparison.Ordinal ) ).Source;
            } ).ConfigureAwait( false );

        // Issue #460 ("handle long notes and overflow"; "test notes crossing page"): a footnote longer than a page breaks
        // across pages with every line printed once, behind its chapter and behind the book; at the foot of the page the
        // text of the chapter is still complete and the layout ends.
        await Test( "A footnote longer than a page is printed whole across pages wherever it is placed, and the text around it stays complete",
            async () =>
            {
                var lines = string.Join( "<br/>", Enumerable.Range( 1, 70 ).Select( number => "n" + number ) );
                var longNote = await PrintMatterBook( PrintMatterMetadata, $"<h1>Glava</h1><p>Poziv<a href='#d' epub:type='noteref'>1</a> tekst.</p><aside id='d' epub:type='footnote'><p>{lines}</p></aside><p>Posle napomene.</p>",
                    "<h1>Druga</h1><p>Kraj.</p>" ).ConfigureAwait( false );
                string[] expected = [ .. Enumerable.Range( 1, 70 ).Select( number => "n" + number ) ];

                foreach ( var placement in new[] { "at-source", "end-of-chapter", "end-of-book" } )
                {
                    var layout = ( await Print( longNote, placement ).ConfigureAwait( false ) ).Layout;
                    Check( NoteLines( layout ).SequenceEqual( expected ) && layout.PageCount >= 3, $"A long footnote placed {placement} was not printed whole across pages: {layout.PageCount} pages, {NoteLines( layout ).Length} lines" );
                }

                var foot = ( await Print( longNote, "bottom-of-page" ).ConfigureAwait( false ) ).Layout;
                Check( Flow( foot ).Replace( " | ", " ", StringComparison.Ordinal ).Contains( "Poziv 1 tekst. Posle napomene.", StringComparison.Ordinal ) && Flow( foot ).EndsWith( "Druga Kraj.", StringComparison.Ordinal )
                    && foot.PageCount >= 2,
                    "A long footnote at the foot of the page broke the text of its chapter: " + Flow( foot ) );
                return;

                static string[] NoteLines( PrintLayout layout ) =>
                [ .. layout.Pages
                    .SelectMany( page => page.TextRuns )
                    .Select( run => run.Text.Trim() )
                    .Where( text => text.Length > 1 && text[ 0 ] == 'n' && char.IsDigit( text[ 1 ] ) ) ];
            } ).ConfigureAwait( false );
        return;

        static Task<PrintOutput> Print( Book source, string? placement ) =>
            PrintOnA6( source, placement is null ? PrintProfileStating() : PrintProfileStating( ( "footnotePlacement", placement ) ) );

        static string Flow( PrintLayout layout ) => string.Join( " | ", PrintPageTexts( layout ) );
    }
}
