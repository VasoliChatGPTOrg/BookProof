using System.Globalization;
using System.Text.RegularExpressions;
using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// Where a print sets the footnotes of a book (#460, setting footnotePlacement): where the book has them, at the foot of
// the page of their call, behind their chapter or behind the book, without changing the book. Issue #594 completes the
// collected notes: the default placement, their heading, backlinks, numbering per chapter, warnings and long notes.
public sealed partial class CoreSuite
{
    // Issue #460 ("print placement at page/section/end according to profile"; mockup field footnotePlacement with At
    // source, Bottom of page, End of chapter, End of book). Issue #594 ("resolve at-source registry vs existing unstated
    // bottom-of-page behavior by explicit spec decision before modifying tests"): the decision keeps the placement #522
    // specified, so the registry's default is now bottom-of-page and an unstated profile reads as that placement;
    // at-source applies only where stated. The numbering and the notes heading of the collected notes are read with it.
    [ Fact( DisplayName = "An unstated profile sets footnotes at the foot of the page, which the registry names as its default, and the placement, numbering and notes heading are read as stated" ) ]
    public void DefaultNotes()
    {
        ( string? Stated, PrintNotePlacement Placement )[] placements = [ ( null, PrintNotePlacement.BottomOfPage ), ( "at-source", PrintNotePlacement.AtSource ), ( "bottom-of-page", PrintNotePlacement.BottomOfPage ), ( "end-of-chapter", PrintNotePlacement.EndOfChapter ), ( "end-of-book", PrintNotePlacement.EndOfBook ) ];
        foreach ( var ( stated, placement ) in placements )
        {
            var profile = stated is null ? PrintProfileStating() : PrintProfileStating( ( "footnotePlacement", stated ) );
            Assert.True( PrintNoteSettings.Read( profile ).Placement == placement, $"The placement {stated ?? "(unstated)"} was not read as {placement}" );
        }

        Assert.True( PrintNoteSettings.Read( PrintProfileStating() ) == new PrintNoteSettings( PrintNotePlacement.BottomOfPage, PrintNoteNumbering.Source, "Notes" )
            && PrintNoteSettings.Read( PrintProfileStating( ( "footnoteNumbering", "per-chapter" ), ( "footnoteTitle", " Napomene " ) ) ) is { Numbering: PrintNoteNumbering.PerChapter, Title: "Napomene" }
            && PrintNoteSettings.Read( PrintProfileStating( ( "footnoteNumbering", "continuous" ), ( "footnoteTitle", "" ) ) ) is { Numbering: PrintNoteNumbering.Continuous, Title: "" },
            "The numbering or the notes heading was not read as stated" );
        Assert.True( PrintSettingsAreKnown( PrintNoteSettings.SettingKeys )
            && PrintSettingRegistry.Find( "footnotePlacement" ) is { Default.Text: "bottom-of-page" } placementSetting
            && placementSetting.Choices.SequenceEqual( [ "at-source", "bottom-of-page", "end-of-chapter", "end-of-book" ] )
            && PrintSettingRegistry.Find( "footnoteNumbering" ) is { Default.Text: "source" } numbering
            && numbering.Choices.SequenceEqual( [ "source", "per-chapter", "continuous" ] ),
            "The registry does not name the decided default or does not offer the placements and numberings this reader knows" );
    }

    // Issue #689 ("localized headings", transferred from the #594 open point "the Notes heading default is not
    // localized"; "Unicode/Serbian labels"): the contents, index and notes headings a profile leaves unstated are those of
    // the output language, not of the interface, so a print reads the same in every interface language. A Serbian tag
    // without a script takes CLDR's likely script, a language the catalog lacks or no tag keeps the registry's English,
    // and a stated title, an empty one included, is kept as stated.
    [ Fact( DisplayName = "The headings of generated contents, index and notes follow the output language unless the profile states them" ) ]
    public void GeneratedNoteHeadings()
    {
        ( string? Language, string Contents, string Index, string Notes )[] languages = [ ( "sr-Latn", "Sadržaj", "Registar", "Napomene" ),
            ( "sr-Latn-RS", "Sadržaj", "Registar", "Napomene" ),
            ( "sr-Cyrl", "Садржај", "Регистар", "Напомене" ),
            ( "sr", "Садржај", "Регистар", "Напомене" ),
            ( "sr-RS", "Садржај", "Регистар", "Напомене" ),
            ( "sr-ME", "Sadržaj", "Registar", "Napomene" ),
            ( "en-GB", "Contents", "Index", "Notes" ),
            ( "de", "Contents", "Index", "Notes" ),
            ( null, "Contents", "Index", "Notes" ),
            ( "not a tag!", "Contents", "Index", "Notes" ) ];
        var unstated = PrintProfileStating();
        foreach ( var ( language, contents, index, notes ) in languages )
        {
            var read = ( PrintMatterHeadings.Localize( PrintContentsSettings.Read( unstated ), unstated, language ).Title, PrintMatterHeadings.Localize( PrintIndex.None, unstated, language ).Title, PrintMatterHeadings.Localize( PrintNoteSettings.Read( unstated ), unstated, language ).Title );
            Assert.True( read == ( contents, index, notes ), $"The headings of {language ?? "(no language)"} are {read}" );
        }

        var stated = PrintProfileStating( ( "tocTitle", "Pregled" ), ( "indexTitle", "" ), ( "footnoteTitle", "Beleške" ) );
        Assert.True( PrintMatterHeadings.Localize( PrintContentsSettings.Read( stated ), stated, "sr-Cyrl" ).Title == "Pregled"
            && PrintMatterHeadings.Localize( PrintIndex.None, stated, "sr-Cyrl" ).Title == ""
            && PrintMatterHeadings.Localize( PrintNoteSettings.Read( stated ), stated, "sr-Cyrl" ).Title == "Beleške",
            "A stated heading did not stay as the profile states it" );
    }

    // Issue #460 ("preserve source anchors and footnote/endnote links, print placement at page/section/end according
    // to profile"; "reuse semantic references and notes; no canonical modifications"; "test ... moved notes"): the
    // footnotes stand where the profile says, in the order of their first calls; an endnote and the text never move;
    // a moved note keeps the source anchors of its text; the book keeps every byte. Issue #594 ("collected-note
    // headings, backlinks"; "endnotes semantics"): collected notes stand under the notes heading, behind the book also
    // under the title of their chapter, and each starts with a link back to its call showing the call's label.
    // Issue #689 (transferred #594 open point "the Notes heading default is not localized"): the heading a profile
    // leaves unstated is the output language's, so this sr-Latn book prints "Napomene" where it printed "Notes".
    [ Fact( DisplayName = "Footnotes are printed where the book has them, at the foot of the page, behind their chapter or behind the book, in the order of their calls and with their source anchors" ) ]
    public async Task FootnotePlacement()
    {
        const string first = "<h1>Prva glava</h1><p>Tekst prve<a id='p1' href='#n1' epub:type='noteref'>1</a> i dalje<a id='p2' href='#n2' epub:type='noteref'>2</a>.</p>" + "<aside id='n1' epub:type='footnote'><p>Prva napomena.</p></aside><aside id='n2' epub:type='footnote'><p>Druga napomena.</p></aside>" + "<p>Kraj prve glave<a href='#e1' epub:type='noteref'>a</a>.</p><aside id='e1' epub:type='endnote'><p>Završna napomena.</p></aside>";
        const string second = "<h1>Druga glava</h1><aside id='n3' role='doc-footnote'><p>Трећа напомена.</p></aside><p>Tekst druge<a href='#n3' role='doc-noteref'>3</a>" + " i opet<a href='#n3' epub:type='noteref'>3</a>.</p><p>Kraj druge glave.</p>";
        var book = await PrintMatterBook( PrintMatterMetadata, first, second );
        var before = ResourceBytes( book );
        var atSource = ( await PrintNoteBook( book, "at-source" ) ).Layout;
        Assert.True( PrintFlowText( atSource ) == "Prva glava Tekst prve 1 i dalje 2 . Prva napomena. Druga napomena. Kraj prve glave a . Završna napomena. | Druga glava Трећа напомена. Tekst druge 3 i opet 3 . Kraj druge glave.", "Notes printed at their source are not where the book has them: " + PrintFlowText( atSource ) );
        // Issue #689 (transferred #594 open point "footnote text is missing from the layout text runs"): the page text now
        // holds the footnotes too, after the page's content where the footnote area sets them, not between the paragraphs
        // as at their source; the endnote still stays in the text.
        var unstated = ( await PrintNoteBook( book, null ) ).Layout;
        var bottom = ( await PrintNoteBook( book, "bottom-of-page" ) ).Layout;
        Assert.True( PrintFlowText( bottom ) == "Prva glava Tekst prve 1 i dalje 2 . Kraj prve glave a . Završna napomena. Prva napomena. Druga napomena. | Druga glava Tekst druge 3 i opet 3 . Kraj druge glave. Трећа напомена."
            && PrintPagesText( unstated ) == PrintPagesText( bottom ), "Footnotes at the foot of the page did not leave the text with the endnote in place, or an unstated profile did otherwise: " + PrintFlowText( bottom ) );
        var chapter = ( await PrintNoteBook( book, "end-of-chapter" ) ).Layout;
        Assert.True( PrintFlowText( chapter ) == "Prva glava Tekst prve 1 i dalje 2 . Kraj prve glave a . Završna napomena. Napomene 1 Prva napomena. 2 Druga napomena. | Druga glava Tekst druge 3 i opet 3 . Kraj druge glave. Napomene 3 Трећа напомена.", "The footnotes do not follow the text of their chapter in the order of their calls: " + PrintFlowText( chapter ) );
        var end = ( await PrintNoteBook( book, "end-of-book" ) ).Layout;
        Assert.True( PrintFlowText( end ) == "Prva glava Tekst prve 1 i dalje 2 . Kraj prve glave a . Završna napomena. | Druga glava Tekst druge 3 i opet 3 . Kraj druge glave. | Napomene Prva glava 1 Prva napomena. 2 Druga napomena. Druga glava 3 Трећа напомена.", "The footnotes of the book do not follow its last chapter on a page of their own: " + PrintFlowText( end ) );
        foreach ( var word in new[] { "Prva napomena", "Druga napomena", "Трећа" }

        )
        {
            Assert.True( AnchorOf( atSource, word ) is { } anchor
                && AnchorOf( chapter, word ) == anchor
                && AnchorOf( end, word ) == anchor, "A moved footnote lost the source anchor of its text: " + word );
        }

        Assert.True( ( await PrintNoteBook( book, "end-of-book" ) ).Pdf.SequenceEqual( ( await PrintNoteBook( book, "end-of-book" ) ).Pdf )
            && end.Findings.All( finding => finding.Kind == PrintFindingKind.MissingGlyph ),
            "The same placement did not give the same PDF, or moving notes was reported as a problem" );
        Assert.True( PrintLeftBook( book, before ), "Placing footnotes changed the book" );
        return;
        static StructureAnchor? AnchorOf( PrintLayout layout, string text ) => layout.Pages.SelectMany( page => page.TextRuns ).First( run => run.Text.Contains( text, StringComparison.Ordinal ) ).Source;
    }

    // Issue #460 ("handle long notes and overflow"; "test notes crossing page"): a footnote longer than a page breaks
    // across pages with every line printed once, behind its chapter and behind the book; at the foot of the page the
    // text of the chapter is still complete and the layout ends. Issue #594 ("long-note/overflow text-layer
    // verification"): the PDF's text layer holds every line of the long note once wherever the note may break across
    // pages. Issue #418 (comment 8129101561, "oversize notes need real continuation across pages, with the first lines on
    // the call page") supersedes what was expected at the foot of the page, where such a note was left out and reported:
    // it begins on the page of its call and goes on at the foot of the next pages, every line once, in order and apart
    // from the text of the page.
    // Issue #688 (transferred #596 acceptance "verify tagged output/PDF-UA claims"; #461 "Do not claim ... PDF/UA without
    // tags"): veraPDF reported the footnote divider as the one untagged content of a PDF/UA-1 print (ISO 14289-1 7.1).
    // PeachPDF 3b3c0713 paints it as an artifact; every page of a PDF/UA-1 print with footnotes now paints nothing
    // outside marked content, so no content is left neither tagged nor an artifact.
    [ Fact( DisplayName = "A PDF/UA-1 print with footnotes paints every page's content inside marked content, the footnote divider as an artifact" ) ]
    public async Task AccessibleNotes()
    {
        const string first = "<h1>Prva glava</h1><p>Tekst prve<a id='p1' href='#n1' epub:type='noteref'>1</a> i dalje<a id='p2' href='#n2' epub:type='noteref'>2</a>.</p>" + "<aside id='n1' epub:type='footnote'><p>Prva napomena.</p></aside><aside id='n2' epub:type='footnote'><p>Druga napomena.</p></aside>" + "<p>Kraj prve glave<a href='#e1' epub:type='noteref'>a</a>.</p><aside id='e1' epub:type='endnote'><p>Završna napomena.</p></aside>";
        const string second = "<h1>Druga glava</h1><aside id='n3' role='doc-footnote'><p>Трећа напомена.</p></aside><p>Tekst druge<a href='#n3' role='doc-noteref'>3</a>" + " i opet<a href='#n3' epub:type='noteref'>3</a>.</p><p>Kraj druge glave.</p>";
        var book = await PrintMatterBook( PrintMatterMetadata, first, second );
        var output = await PrintOnA6( book, PrintProfileStating( ( "pdfFormat", "pdf-ua-1" ), ( "pdfCompress", false ) ) );
        var pdf = Encoding.Latin1.GetString( output.Pdf.AsSpan() );
        var pages = PageContents( pdf ).ToArray();
        Assert.True( pages.Length >= output.Layout.PageCount
            && pages.Any( content => content.Contains( "/Artifact BMC", StringComparison.Ordinal ) )
            && pages.All( content => UnmarkedPainting( content ) == 0 ),
            "A page of the PDF/UA-1 print paints content outside marked content: " + string.Join( ", ", pages.Select( UnmarkedPainting ) ) );
        return;
        static IEnumerable<string> PageContents( string file ) => Regex.Matches( file, @"stream\r?\n(.*?)endstream", RegexOptions.Singleline ).Select( match => match.Groups[ 1 ].Value ).Where( content => content.Contains( "BDC", StringComparison.Ordinal ) );
        static int UnmarkedPainting( string content )
        {
            var depth = 0;
            var unmarked = 0;
            foreach ( var line in content.Split( '\n', StringSplitOptions.TrimEntries ) )
            {
                if ( line.EndsWith( "BDC", StringComparison.Ordinal ) || line.EndsWith( "BMC", StringComparison.Ordinal ) )
                {
                    depth ++;
                }
                else if ( line == "EMC" )
                {
                    depth --;
                }
                else if ( depth == 0 && Regex.IsMatch( line, @"(?:^|\s)(?:f\*?|S|B\*?|Tj|TJ|Do|sh)$" ) )
                {
                    unmarked ++;
                }
            }

            return unmarked;
        }
    }

    [ Fact( DisplayName = "A footnote longer than a page is printed whole across pages wherever it can break, and at the foot of the page it begins beside its call and the text around it stays complete" ) ]
    public async Task LongFootnote()
    {
        var lines = string.Join( "<br/>", Enumerable.Range( 1, 70 ).Select( number => "n" + number ) );
        var longNote = await PrintMatterBook( PrintMatterMetadata, $"<h1>Glava</h1><p>Poziv<a href='#d' epub:type='noteref'>1</a> tekst.</p><aside id='d' epub:type='footnote'><p>{lines}</p></aside><p>Posle napomene.</p>", "<h1>Druga</h1><p>Kraj.</p>" );
        string[] expected = [ .. Enumerable.Range( 1, 70 ).Select( number => "n" + number ) ];
        foreach ( var placement in new[] { "at-source", "end-of-chapter", "end-of-book" }

        )
        {
            var output = await PrintNoteBook( longNote, placement );
            var layout = output.Layout;
            Assert.True( NoteLines( layout.Pages.SelectMany( page => page.TextRuns ).Select( run => run.Text ) ).SequenceEqual( expected )
                && layout.PageCount >= 3,
                $"A long footnote placed {placement} was not printed whole across pages: {layout.PageCount} pages" );
            Assert.True( NoteLines( PdfPageTexts( output ) ).SequenceEqual( expected )
                && layout.Findings.All( finding => finding.Kind != PrintFindingKind.FootnoteNotPrinted ), $"The PDF text of a long footnote placed {placement} does not hold every line once, or a printed note was reported missing" );
        }

        var foot = await PrintNoteBook( longNote, "bottom-of-page" );
        var text = Regex.Replace( PrintFlowText( foot.Layout ).Replace( " | ", " ", StringComparison.Ordinal ), @"n\d+ ", "" );
        Assert.True( text.Contains( "Poziv 1 tekst. Posle napomene.", StringComparison.Ordinal )
            && text.EndsWith( "Druga Kraj.", StringComparison.Ordinal )
            && foot.Layout.PageCount >= 2,
            "A long footnote at the foot of the page broke the text of its chapter: " + PrintFlowText( foot.Layout ) );

        // The layout names the lines of the note on the page they are on, those that go on as well, each with its place in the book (comment 8129101561).
        var noteRuns = foot.Layout.Pages.SelectMany( page => page.TextRuns ).Where( run => NoteLines( [ run.Text ] ).Length > 0 ).ToArray();
        Assert.Equal( expected, NoteLines( noteRuns.Select( run => run.Text ) ) );
        Assert.All( noteRuns, run => Assert.NotNull( run.Source ) );
        var pages = PdfPageTexts( foot ).ToArray();
        Assert.Equal( expected, NoteLines( pages ) );
        Assert.True( pages.Single( page => page.Contains( "Poziv", StringComparison.Ordinal ) ) is var callPage && NoteLines( [ callPage ] ) is [ "n1", "n2", .. ],
            "The footnote does not begin on the page of its call: " + string.Join( " | ", pages ) );
        Assert.DoesNotContain( foot.Layout.Findings, finding => finding.Kind is PrintFindingKind.FootnoteNotPrinted or PrintFindingKind.FootnoteOnDifferentPage );
        AssertLinesApart( foot );
        return;
        static string[] NoteLines( IEnumerable<string> texts ) => [ .. texts.SelectMany( text => text.Split( ( char[]? )null, StringSplitOptions.RemoveEmptyEntries ) ).Where( text => text.Length > 1
            && text[ 0 ] == 'n'
            && text[ 1 .. ].All( char.IsAsciiDigit ) ) ];
    }

    // Issue #418 (comment 8129101561: "every line exactly once, in order, without body overlap"): a book whose notes are of every length, from one line to
    // several pages, some of them two on a line, called at every height of a page and at the end of chapters that begin on a page of their own.
    [ Theory( DisplayName = "Footnotes of every length are printed line by line at the foot of the pages, apart from the text, and no page is empty" ) ]
    [ InlineData( 1 ) ]
    [ InlineData( 2 ) ]
    [ InlineData( 3 ) ]
    public async Task FootnotesOfEveryLength( int seed )
    {
        var random = ( uint ) seed;
        List<string> words = [], notes = [];
        var chapters = Enumerable.Range( 1, 6 ).Select( Chapter ).ToArray();
        var output = await PrintOnA6( await PrintMatterBook( PrintMatterMetadata, string.Concat( chapters[ .. 3 ] ), string.Concat( chapters[ 3 .. ] ) ),
            PrintProfileStating( ( "footer", "none" ), ( "header", "none" ), ( "sourceCss", true ) ) );

        var pages = PdfPageTexts( output ).ToArray();
        Assert.Equal( words, Printed( @"w\d{4}" ) );
        Assert.Equal( notes, Printed( @"n\d{5}" ) );
        Assert.All( pages, page => Assert.Matches( @"[wn]\d{4}|Glava", page ) );
        Assert.Equal( 6, pages.Count( page => page.TrimStart().StartsWith( "Glava", StringComparison.Ordinal ) ) );
        Assert.DoesNotContain( output.Layout.Findings, finding => finding.Kind is PrintFindingKind.FootnoteNotPrinted or PrintFindingKind.FootnoteOnDifferentPage );
        AssertLinesApart( output );
        return;

        IEnumerable<string> Printed( string pattern ) => pages.SelectMany( page => Regex.Matches( page, pattern ) ).Select( match => match.Value );

        string Chapter( int number )
        {
            var asides = new StringBuilder();
            var text = string.Concat( Enumerable.Range( 0, 12 ).Select( _ => "<p>" + string.Join( ' ', Enumerable.Range( 0, 8 + Next( 60 ) ).Select( _ => Word( asides ) ) ) + "</p>" ) );
            return $"<h1 style='break-before:page'>Glava {number}</h1>{text}{asides}";
        }

        string Word( StringBuilder asides )
        {
            words.Add( $"w{words.Count:D4}" );
            if ( Next( 45 ) != 0 )
                return words[ ^ 1 ];

            var length = Next( 4 ) switch
            {
                0 => 150 + Next( 250 ),
                1 => 40 + Next( 60 ),
                _ => 2 + Next( 12 )
            };
            string[] note = [ .. Enumerable.Range( notes.Count, length ).Select( index => $"n{index:D5}" ) ];
            notes.AddRange( note );
            asides.Append( CultureInfo.InvariantCulture, $"<aside id='{note[ 0 ]}' epub:type='footnote'><p>{string.Join( ' ', note )}</p></aside>" );
            return $"{words[ ^ 1 ]}<a href='#{note[ 0 ]}' epub:type='noteref'>*</a>";
        }

        int Next( int below )
        {
            random = random * 1664525u + 1013904223u;
            return ( int ) ( random >> 16 ) % below;
        }
    }

    // Issue #418 ("continuation-aware placement findings"): the parts of a footnote on pages one after the other are the whole footnote; a missing, repeated or
    // misplaced part is not. The end of a part may read like the page number behind it.
    [ Fact( DisplayName = "A footnote that goes on over pages counts as printed only when the pages hold all of it in order" ) ]
    public void ContinuedFootnote()
    {
        const string letters = "prvired1drugired2trecired3";
        var note = new PrintPlacedFootnote( "OEBPS/prva.xhtml", "call", "note", "Prvi red", letters );
        string[] continued = [ "tekst", "poziv" + letters[ .. 8 ] + "2", "jos" + letters[ 8 .. 17 ] + "3", "kraj" + letters[ 17 .. ] + "4" ];
        Assert.Equal( 1, PrintFootnotes.FirstPageOfContinued( letters, continued ) );
        Assert.Null( Finding( continued, 1, 1 ) );
        Assert.Equal( PrintFindingKind.FootnoteOnDifferentPage, Finding( continued, 0, 1 )?.Kind );

        string[] missing = [ "tekst", continued[ 1 ], continued[ 3 ] ];
        string[] swapped = [ "tekst", continued[ 2 ], continued[ 1 ], continued[ 3 ] ];
        string[] interrupted = [ continued[ 1 ], "tekst", continued[ 2 ], continued[ 3 ] ];
        Assert.All( [ missing, swapped, interrupted ], pages => Assert.Equal( PrintFindingKind.FootnoteNotPrinted, Finding( pages, 1, 1 )?.Kind ) );
        return;
        PrintFinding? Finding( string[] pages, int call, int target ) => PrintFootnotes.Finding( note, string.Concat( pages ), pages, ( call, target ) );
    }

    // Issue #418. A second call inside emphasis sent prose and notes to the cover. Keeping the entire
    // paragraph with its notes also left empty pages. Check the actual PDF with synthetic text.
    [ Fact( DisplayName = "A long paragraph with two footnotes and nested emphasis leaves the cover and subsequent pages intact" ) ]
    public async Task NestedFootnoteCalls()
    {
        var markers = Enumerable.Range( 1, 200 ).Select( index => $"Word{index:D3}" ).ToArray();
        var chapter = $"""
                       <p style="break-inside:avoid;break-after:avoid">
                       Startcall<a href="#one" epub:type="noteref">1</a>
                       {string.Join( " ", markers[ .. 70 ] )}
                       <i id="phrase">Middle <strong>Nextcall<a href="#two" epub:type="noteref">2</a> Aftercall</strong> Tail</i>
                       {string.Join( " ", markers[ 70 .. ] )}</p>
                       <aside id="one" epub:type="footnote"><p>Firstnote.</p></aside>
                       <aside id="two" epub:type="footnote"><p>Secondnote.</p></aside>
                       <p>Lastword.</p>
                       """;
        var book = await PrintMatterBook( PrintMatterMetadata, "<p>Cover</p>", chapter );
        var output = await PrintOnA6( book, PrintProfileStating( ( "footer", "none" ), ( "header", "none" ) ) );
        var pages = PdfPageTexts( output ).ToArray();
        Assert.Contains( "Cover", pages[ 0 ], StringComparison.Ordinal );
        Assert.DoesNotMatch( "call|note|Word", pages[ 0 ] );
        Assert.All( pages, page => Assert.False( string.IsNullOrWhiteSpace( page ) ) );
        var text = string.Join( " ", pages.Skip( 1 ) );
        Assert.Equal( markers, Regex.Matches( text, @"Word\d{3}" ).Select( match => match.Value ) );
        foreach ( var word in new[]
        {
            "Startcall", "Firstnote", "Middle", "Nextcall", "Secondnote", "Aftercall", "Tail", "Lastword"
        } )
        {
            Assert.Single( Regex.Matches( text, word ) );
        }
    }

    // Issue #702. Reflowing a long chapter for footnotes must preserve each translated inline
    // exactly once, including the text after the last call. Use synthetic prose, not the reported EPUB.
    [ Fact( DisplayName = "Footnote reflow preserves translated inline text across a long chapter" ) ]
    public async Task TranslatedTextSurvivesFootnoteReflow()
    {
        var paragraph = string.Concat( Enumerable.Repeat( "Prva reč i još nekoliko reči u pasusu. ", 12 ) );
        var markers = Enumerable.Range( 1, 32 ).Select( number => $"Marker{number:D3}" ).ToArray();
        var chapter = string.Concat( markers.Select( marker => $"<p style='position:relative;top:2pt'>{paragraph}<i>{marker}</i></p>" ) );
        var book = await PrintMatterBook( PrintMatterMetadata, "<p>Uvod</p>",
            $"{chapter}<p>Poziv<a href='#note' epub:type='noteref'>*</a> kraj.</p><aside id='note' epub:type='footnote'><p>Napomena.</p></aside><p>Završetak.</p>" );

        var output = await PrintNoteBook( book, null );
        var pages = PdfPageTexts( output ).ToArray();
        var text = string.Join( " ", pages );
        Assert.Equal( markers, Regex.Matches( text, @"Marker\d{3}" ).Select( match => match.Value ) );
        Assert.Contains( pages, page => page.Contains( "Poziv", StringComparison.Ordinal ) && page.Contains( "Napomena.", StringComparison.Ordinal ) );
        Assert.Contains( "Završetak.", pages[ ^ 1 ], StringComparison.Ordinal );
    }

    // Issue #594 ("existing unstated bottom-of-page behavior"; Core tests that read the PDF) with #522 ("footnotes on
    // the page of their call"): a footnote at the foot of the page stands in the PDF on the page its call lands on, also
    // when that is a later page of its chapter or a page of a later chapter, and the engine's own number shows nowhere.
    [ Fact( DisplayName = "A footnote at the foot of the page is printed on the page of its call, also on a later page and in a later chapter" ) ]
    public async Task FirstFootnote()
    {
        var filler = string.Concat( Enumerable.Range( 1, 12 ).Select( number => $"<p>Pasus {number} sa dovoljno teksta da popuni stranu.</p>" ) );
        var later = await PrintMatterBook( PrintMatterMetadata, $"<h1>Glava</h1>{filler}<p>Poziv<a href='#d' epub:type='noteref'>*</a> tekst.</p><aside id='d' epub:type='footnote'><p>Prva fusnota.</p></aside>", $"<h1>Druga</h1>{filler}<p>Kraj<a href='#x' epub:type='noteref'>†</a>.</p><aside id='x' epub:type='footnote'><p>Druga fusnota.</p></aside>{filler}" );
        var output = await PrintNoteBook( later, null );
        var pages = PdfPageTexts( output ).ToArray();
        Assert.True( NotePage( "Prva fusnota" ) is > 0 and var firstPage
            && pages[ firstPage ].Contains( "Poziv*", StringComparison.Ordinal )
            && NotePage( "Druga fusnota" ) is var secondPage
            && secondPage > firstPage
            && pages[ secondPage ].Contains( "Kraj†", StringComparison.Ordinal )
            && output.Layout.Findings.All( finding => finding.Kind != PrintFindingKind.FootnoteNotPrinted ),
            "A footnote is not on the page of its call: " + string.Join( " | ", pages ) );
        return;
        int NotePage( string text ) => Array.FindIndex( pages, page => page.Contains( text, StringComparison.Ordinal ) );
    }

    // Issue #689 ("collected-note overflow", "test actual PDF text"): the text of a page ends above its footnotes, and each note is on the page of its
    // call. A print of a long book had text over the notes of one page in twelve, and of one in six where a chapter begins on a new page: the room for the
    // notes was decided for the whole book at once and did not settle.
    [ Fact( DisplayName = "The text of every page of a book with many footnotes ends above them, and each note is on the page of its call" ) ]
    public async Task TextEndsAboveFootnotes()
    {
        const int noteCount = 60;
        var number = 0;
        var chapters = Enumerable.Range( 1, 6 ).Select( chapter => $"<h1>Glava {chapter}</h1>" + string.Concat( Enumerable.Range( 1, noteCount / 6 ).Select( Paragraphs ) ) ).ToArray();
        var book = await PrintMatterBook( PrintMatterMetadata, string.Concat( chapters[ .. 3 ] ), string.Concat( chapters[ 3 .. ] ) );
        var output = await PrintOnA6( book, PrintProfileStating( ( "footer", "none" ), ( "header", "none" ) ) );

        var pdf = PdfPageSource.Open( [ .. output.Pdf ] );
        List<string> printed = [];
        for ( var index = 0; index < pdf.PageCount; index ++ )
        {
            var page = pdf.GetText( index );
            var notes = Regex.Matches( page.Text, @"Napomena(\d{3})" );
            Assert.Equal( Regex.Matches( page.Text, @"Poziv(\d{3})" ).Select( call => call.Groups[ 1 ].Value ), notes.Select( note => note.Groups[ 1 ].Value ) );
            printed.AddRange( notes.Select( note => note.Groups[ 1 ].Value ) );
            if ( notes.Count == 0 )
                continue;

            var top = page.GetBounds( notes[ 0 ].Index, 1 )[ 0 ].Y;
            var text = Regex.Matches( page.Text, @"(?:Poziv\d{3}|reč\w*)" ).Select( word => page.GetBounds( word.Index, 1 )[ 0 ] );
            Assert.All( text,
                word => Assert.True( word.Y + word.Height <= top + 0.5, $"Page {index + 1}: a line ends at {word.Y + word.Height:0.#}, the notes begin at {top:0.#}" ) );
        }

        Assert.Equal( Enumerable.Range( 1, noteCount ).Select( note => $"{note:D3}" ), printed );
        return;

        // Of lengths that put the calls at every height of a page.
        string Paragraphs( int place )
        {
            number ++;
            var words = string.Concat( Enumerable.Repeat( "reč ", 9 + number * 37 % 41 ) );
            var before = string.Concat( Enumerable.Repeat( "reč ", number * 13 % 29 ) );
            return $"<p>{before}Poziv{number:D3}<a href='#n{number}' epub:type='noteref'>*</a> {words}</p><aside id='n{number}' epub:type='footnote'><p>Napomena{number:D3} u dnu strane.</p></aside>"
                + ( place % 3 == 0 ? $"<p>{words}</p>" : "" );
        }
    }

    // Issue #588 (footnotes in columns): verify that the two calls really land in different columns of the same
    // page, then read the emitted PDF. Layout text runs omit footnote bodies, so they cannot establish this behavior.
    // Build 1162: the following sentence can wrap within that page. Its words and punctuation must still be present in order.
    [ Fact( DisplayName = "Footnotes called in both columns appear once on the page of their calls in the PDF" ) ]
    public async Task NoteCallOrder()
    {
        var filler = string.Join( "<br/>", Enumerable.Range( 1, 28 ).Select( line => $"Line {line}." ) );
        var chapter = $"""
                    <p>Leftcall<a id="left-call" href="#left-note" epub:type="noteref">1</a>.</p>
                    <aside id="left-note" epub:type="footnote"><p>Leftnotetext.</p></aside>
                    <p>{filler}</p><p>Rightcall<a id="right-call" href="#right-note" epub:type="noteref">2</a>.</p>
                    <aside id="right-note" epub:type="footnote"><p>Rightnotetext.</p></aside><p>After both notes.</p>
                    """;
        var columns = await PrintMatterBook( PrintMatterMetadata, chapter, "<p>Next chapter.</p>" );
        var before = ResourceBytes( columns );
        var output = await PrintOnA6( columns, PrintProfileStating( ( "columns", 2 ), ( "noParaSpace", true ), ( "exactLine", 13 ) ) );
        var callPage = output.Layout.Pages.Single( page => page.TextRuns.Any( run => run.Text.Contains( "Rightcall", StringComparison.Ordinal ) ) );
        var left = callPage.TextRuns.Single( run => run.Text.Contains( "Leftcall", StringComparison.Ordinal ) );
        var right = callPage.TextRuns.Single( run => run.Text.Contains( "Rightcall", StringComparison.Ordinal ) );
        Assert.True( right.Bounds.Left > left.Bounds.Left + left.Bounds.Width, "The two calls did not occupy separate columns of the same page" );
        var pages = PdfPageTexts( output ).ToArray();
        var pageEvidence = string.Join( " | ", pages );
        Assert.True( PrintedOnceOnCallPage( "Leftnotetext" ), "The left footnote was not printed once on its call page: " + pageEvidence );
        Assert.True( PrintedOnceOnCallPage( "Rightnotetext" ), "The right footnote was not printed once on its call page: " + pageEvidence );
        var callPageText = pages[ callPage.Index ].ReplaceLineEndings( " " );
        Assert.True( callPageText.Contains( "After both notes.", StringComparison.Ordinal ), "The text after the two calls is missing from their page: " + pageEvidence );
        Assert.True( output.Layout.Findings.All( finding => finding.Kind is not ( PrintFindingKind.FootnoteNotPrinted or PrintFindingKind.FootnoteOnDifferentPage ) ), "Unexpected footnote placement findings: " + string.Join( " | ", output.Layout.Findings ) );
        Assert.True( PrintLeftBook( columns, before ), "Printing column footnotes changed the book" );
        return;
        bool PrintedOnceOnCallPage( string note ) => pages[ callPage.Index ].IndexOf( note, StringComparison.Ordinal ) is >= 0 and var offset
            && pages[ callPage.Index ].LastIndexOf( note, StringComparison.Ordinal ) == offset
            && pages.Count( page => page.Contains( note, StringComparison.Ordinal ) ) == 1;
    }

    // Issue #588: a link to a different page is insufficient on its own. The emitted PDF must also hold one
    // unambiguous occurrence of the footnote on that physical page. Missing footnotes retain the #594 finding.
    [ Fact( DisplayName = "A displaced footnote is reported only when its link and PDF text agree on where it printed" ) ]
    public void DisplacedFootnote()
    {
        const string path = "OEBPS/prva.xhtml";
        const string excerpt = "\U00010400–\U00020000 \U0001D7D9.";
        // Issues #588 and #594: the PDF comparison keeps supplementary letters and normalizes compatibility digits.
        var letters = PrintFootnotes.LettersAndDigits( excerpt );
        Assert.True( letters == "𐐨𠀀1", "Normalizing footnote text dropped supplementary characters" );
        var note = new PrintPlacedFootnote( path, "call", "note", excerpt, letters );
        string[] displaced = [ "firstcall", PrintFootnotes.LettersAndDigits( "\U00010428 \U00020000, 1" ) ];
        var finding = PrintFootnotes.Finding( note, string.Concat( displaced ), displaced, ( 0, 1 ) );
        Assert.True( finding is { Kind: PrintFindingKind.FootnoteOnDifferentPage, PageIndex: 1, DocumentPath: path }
            && finding.Message == ErrorText.Format( PrintText.PrintFootnoteOnDifferentPage, excerpt, path, 2, 1 ), "The warning did not identify the note's physical PDF page, the call page and the source document" );
        Assert.True( PrintFootnotes.Finding( note, string.Concat( displaced ), displaced, null ) is null, "A note whose first call could not be located was reported as displaced" );
        Assert.True( PrintFootnotes.Finding( note, string.Concat( displaced ), displaced, ( 1, 1 ) ) is null, "A note on the same page as its first call was reported as displaced" );
        string[] repeated = [ "firstcall", letters, letters ];
        Assert.True( PrintFootnotes.Finding( note, string.Concat( repeated ), repeated, ( 0, 1 ) ) is null, "Text repeated elsewhere was treated as proof of a note's location" );
        string[] inconsistent = [ "firstcall", "othercontent", letters ];
        Assert.True( PrintFootnotes.Finding( note, string.Concat( inconsistent ), inconsistent, ( 0, 1 ) ) is null, "PDF text on a page different from the link's destination was treated as proof of a note's location" );
        Assert.True( PrintFootnotes.Finding( note, "firstcall", [ "firstcall", "" ], ( 0, 1 ) ) is { Kind: PrintFindingKind.FootnoteNotPrinted }, "A missing footnote did not retain the missing-footnote finding" );
    }

    /// <summary>Checks in the PDF that no line of a page stands over another, neither of the text nor of the notes.</summary>
    private static void AssertLinesApart( PrintOutput output )
    {
        var pdf = PdfPageSource.Open( [ .. output.Pdf ] );
        for ( var index = 0; index < pdf.PageCount; index ++ )
        {
            var page = pdf.GetText( index );
            var words = Regex.Matches( page.Text, @"[wn]\d+" )
                .Select( word => page.GetBounds( word.Index, 1 )[ 0 ] )
                .OrderBy( word => word.Y )
                .ToArray();
            Assert.All( words.Zip( words.Skip( 1 ) ),
                pair => Assert.True( pair.Second.Y - pair.First.Y < 0.5 || pair.Second.Y + 1.5 >= pair.First.Y + pair.First.Height,
                    $"Page {index + 1}: a line ends at {pair.First.Y + pair.First.Height:0.#}, the next one begins at {pair.Second.Y:0.#}" ) );
        }
    }

    private static Task<PrintOutput> PrintNoteBook( Book source, string? placement ) => PrintOnA6( source, placement is null ? PrintProfileStating() : PrintProfileStating( ( "footnotePlacement", placement ) ) );
    /// <summary>The checks of the collected notes of #594: numbering per chapter, links and backlinks in the PDF, and warnings.</summary>
     // Issue #594 ("per-chapter numbering"; "backlinks"; "collected-note headings"; "preserve source IDs and anchors, no
    // canonical mutations"; Core tests that read the PDF): numbered per chapter, the calls of each chapter count from
    // one, a note called twice keeps one number, the author's backlink shows the same number and a symbol stays; the
    // notes stand behind the book under the stated heading and the title of each chapter. In the PDF every call links to
    // its own chapter's note although both chapters use one ID, every backlink returns to the page of its call, and the
    // moved text keeps its source anchor. Numbered on through the book, the second chapter counts on. Issue #689: the
    // unstated heading of this sr-Latn book is "Napomene".
    [ Fact( DisplayName = "Notes collected behind the book are numbered per chapter under the title of each chapter, and in the PDF each call links to its note and each backlink to its call" ) ]
    public async Task CollectedNotes()
    {
        // The book numbers its calls wrongly, and both chapters use the IDs n1 and r1, as books that number their notes per
        // chapter do. The second chapter also calls a note that is not there, a note whose ID two notes carry, an endnote,
        // and a note under a symbol.
        string[] bodies = [ "<h1>Prva glava</h1><p>Tekst<a id='r1' href='#n1' epub:type='noteref'>[2]</a> i<a id='r2' href='#n2' epub:type='noteref'>[7]</a>.</p>" + "<aside id='n1' epub:type='footnote'><p>Prva napomena.</p></aside><aside id='n2' epub:type='footnote'><p><a href='#r2' role='doc-backlink'>7.</a> Druga napomena.</p></aside>", "<h1>Druga glava</h1><p>Opet<a id='r1' href='#n1' epub:type='noteref'>[1]</a> i<a href='#n1' epub:type='noteref'>[1]</a> i<a href='#n9' epub:type='noteref'>[4]</a>" + " i<a href='#d' epub:type='noteref'>*</a> i<a href='treca.xhtml#e1' epub:type='noteref'>[9]</a>.</p>" + "<aside id='n1' epub:type='footnote'><p id='treca'>Treća napomena.</p></aside><aside id='d' epub:type='footnote'><p>Zvezdica.</p></aside><aside id='d' epub:type='footnote'><p>Dvojnik.</p></aside>", "<h1>Napomene</h1><aside id='e1' epub:type='endnote'><p>Krajnja napomena.</p></aside>" ];
        var book = await PrintContentsBook( null, bodies );
        var before = ResourceBytes( book );
        var ( layout, pdfBytes ) = await PrintCollectedNoteBook( book, ( "footnotePlacement", "end-of-book" ), ( "footnoteNumbering", "per-chapter" ), ( "footnoteTitle", "Napomene uz tekst" ) );
        Assert.True( PrintPageTexts( layout ) is [ "Prva glava Tekst [1] i [2] .", "Druga glava Opet [1] i [1] i [4] i * i [9] . Dvojnik.", "Napomene Krajnja napomena.", "Napomene uz tekst Prva glava 1 Prva napomena. 2. Druga napomena. Druga glava 1 Treća napomena. * Zvezdica." ], "The notes are not numbered per chapter behind the book: " + string.Join( " | ", PrintPageTexts( layout ) ) );
        Assert.True( layout.Pages[ 3 ].TextRuns.First( run => run.Text.Contains( "Treća", StringComparison.Ordinal ) ).Source is { Path: "OEBPS/druga.xhtml", ElementId: "treca" }, "A collected note lost the source anchor of its text" );
        var pdf = PdfPageSource.Open( [ .. pdfBytes ] );
        Assert.True( LinkedPages( pdf, 0 ) == "3 3"
            && LinkedPages( pdf, 1 ) == "3 3 3 2", "The calls do not link to their own notes: " + LinkedPages( pdf, 0 ) + " | " + LinkedPages( pdf, 1 ) );
        Assert.True( LinkedPages( pdf, 3 ) == "0 0 1 1", "The backlinks of the collected notes do not return to the pages of their calls: " + LinkedPages( pdf, 3 ) );
        Assert.True( pdf.GetText( 3 ).Text.Contains( "Druga glava", StringComparison.Ordinal )
            && pdf.GetText( 1 ).Text.Contains( "Opet[1]", StringComparison.Ordinal ),
            "The PDF text does not hold the chapter title of the notes or the renumbered call: " + pdf.GetText( 3 ).Text + " | " + pdf.GetText( 1 ).Text );
        var continuous = ( await PrintCollectedNoteBook( book, ( "footnotePlacement", "end-of-chapter" ), ( "footnoteNumbering", "continuous" ), ( "footnoteTitle", "" ) ) ).Layout;
        Assert.True( PrintPageTexts( continuous ) is [ "Prva glava Tekst [1] i [2] . 1 Prva napomena. 2. Druga napomena.", "Druga glava Opet [3] i [3] i [4] i * i [9] . Dvojnik. 3 Treća napomena. * Zvezdica.", .. ], "Numbered on through the book, the second chapter did not count on, or an empty heading was printed: " + string.Join( " | ", PrintPageTexts( continuous ) ) );
        var source = ( await PrintCollectedNoteBook( book, ( "footnotePlacement", "end-of-chapter" ) ) ).Layout;
        Assert.True( PrintPageTexts( source )[ 0 ] == "Prva glava Tekst [2] i [7] . Napomene 2 Prva napomena. 7. Druga napomena.", "The book's own labels did not stay: " + PrintPageTexts( source )[ 0 ] );
        Assert.True( PrintLeftBook( book, before ), "Numbering and collecting notes changed the book" );
    }

    // Issue #594 ("unresolved/duplicate warnings"; "endnotes semantics"): a call of a note the print does not contain
    // and a call of an ID two notes carry are findings that name the call and its document, wherever the notes are
    // placed; an endnote in another document is no finding, stays where its author collected it and keeps its label.
    [ Fact( DisplayName = "A note call that leads nowhere and one whose ID several notes carry are reported with their document, and an endnote stays where the book has it" ) ]
    public async Task DetachedCall()
    {
        // The book numbers its calls wrongly, and both chapters use the IDs n1 and r1, as books that number their notes per
        // chapter do. The second chapter also calls a note that is not there, a note whose ID two notes carry, an endnote,
        // and a note under a symbol.
        string[] bodies = [ "<h1>Prva glava</h1><p>Tekst<a id='r1' href='#n1' epub:type='noteref'>[2]</a> i<a id='r2' href='#n2' epub:type='noteref'>[7]</a>.</p>" + "<aside id='n1' epub:type='footnote'><p>Prva napomena.</p></aside><aside id='n2' epub:type='footnote'><p><a href='#r2' role='doc-backlink'>7.</a> Druga napomena.</p></aside>", "<h1>Druga glava</h1><p>Opet<a id='r1' href='#n1' epub:type='noteref'>[1]</a> i<a href='#n1' epub:type='noteref'>[1]</a> i<a href='#n9' epub:type='noteref'>[4]</a>" + " i<a href='#d' epub:type='noteref'>*</a> i<a href='treca.xhtml#e1' epub:type='noteref'>[9]</a>.</p>" + "<aside id='n1' epub:type='footnote'><p id='treca'>Treća napomena.</p></aside><aside id='d' epub:type='footnote'><p>Zvezdica.</p></aside><aside id='d' epub:type='footnote'><p>Dvojnik.</p></aside>", "<h1>Napomene</h1><aside id='e1' epub:type='endnote'><p>Krajnja napomena.</p></aside>" ];
        var book = await PrintContentsBook( null, bodies );
        foreach ( var placement in new[] { "at-source", "bottom-of-page", "end-of-chapter", "end-of-book" }

        )
        {
            var layout = ( await PrintCollectedNoteBook( book, ( "footnotePlacement", placement ), ( "footnoteNumbering", "per-chapter" ) ) ).Layout;
            var notes = layout.Findings.Where( finding => finding.Kind is PrintFindingKind.NoteReferenceUnresolved or PrintFindingKind.NoteTargetDuplicated ).ToArray();
            Assert.True( notes is [ { Kind: PrintFindingKind.NoteReferenceUnresolved, DocumentPath: "OEBPS/druga.xhtml" } unresolved, { Kind: PrintFindingKind.NoteTargetDuplicated } duplicated ]
                && unresolved.Message == ErrorText.Format( PrintText.PrintNoteReferenceUnresolved, "[4]", "OEBPS/druga.xhtml" )
                && duplicated.Message == ErrorText.Format( PrintText.PrintNoteTargetDuplicated, "*", "OEBPS/druga.xhtml", 2 ),
                $"Placed {placement}, the note problems were not reported once each: " + string.Join( "; ", notes.Select( finding => finding.Message ) ) );
            Assert.True( PrintPageTexts( layout )[ 2 ] == "Napomene Krajnja napomena.", $"Placed {placement}, the endnote did not stay where the book has it" );
        }
    }

    private static string LinkedPages( PdfPageSource pdf, int pageIndex ) => string.Join( " ", pdf.GetLinks( pageIndex ).Select( link => link.Destination?.PageIndex ) );

    private static Task<PrintOutput> PrintCollectedNoteBook( Book source, params ( string Key, object Value )[] values ) => PrintOnA6( source, PrintProfileStating( values ) );
    /// <summary>The text layer of every page of a print's PDF, in page order.</summary>
    private static IEnumerable<string> PdfPageTexts( PrintOutput output )
    {
        var pdf = PdfPageSource.Open( [ .. output.Pdf ] );
        return Enumerable.Range( 0, pdf.PageCount ).Select( page => pdf.GetText( page ).Text );
    }

    private static string PrintFlowText( PrintLayout layout ) => string.Join( " | ", PrintPageTexts( layout ) );
}
