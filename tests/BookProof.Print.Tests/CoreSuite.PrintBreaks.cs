using PeachDrawing.Text.Unicode;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The line and page breaking settings of a print profile (#449): hyphenation, long words, widows and orphans, keeping
// headings and paragraphs, and linearizing layout tables, as CSS for the engine and as seen on the laid-out pages.
public sealed partial class CoreSuite
{
    // #449 and #588 compare line and column geometry. Use the same Latin and Cyrillic advances
    // on every host, including systems whose default serif clips the narrow A6 test paragraphs.
    private static Task<Book> MeasuredBook( string extraCss, string body, string? language = "sr-Latn", string rootAttributes = "", string bodyAttributes = "" )
    {
        const string file = "fonts/LiberationSerif-Regular.woff";
        const string css = $"@font-face {{ font-family: 'Measured Serif'; src: url({file}) }} body {{ font-family: 'Measured Serif' }} " + "p, h2, td { font-size: 10pt; margin: 0; padding: 0; font-weight: normal } table { border-collapse: collapse; width: 100% }";
        return PrintBodyBook( css + extraCss, "", body, language, rootAttributes, bodyAttributes, ( file, "font/woff", PrintTestFont( "LiberationSerif-Regular.woff" ) ) );
    }

    // Issue #449 ("language-aware hyphenation and wrapping"; "preserve semantic tables unless explicit output-only
    // layout-table linearization"; mockup fields hyphenation, longWords, widows, orphans, keepNext, keepTogether,
    // linearizeTables): each setting is one declaration of the user stylesheet; what the profile states overrides the
    // book, what it leaves alone declares nothing, and only tables with a presentation role are linearized.
    [ Fact( DisplayName = "The breaking settings of a print profile declare hyphenation, long-word breaks, widows, orphans and keeps, and linearize only layout tables" ) ]
    public void BreakingSettings()
    {
        var book = PrintAuthorStyle.Read( [ "body { hyphens: auto; widows: 3 } p { orphans: 4 }" ], cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( PrintBreakStyle.Read( PrintProfileStating(), PrintAuthorStyle.None ) is { Hyphenates: false, HyphenationFromBook: false, Css.Length: 0 }, "The defaults declare something, although the engine keeps headings with what follows by itself" );
        Assert.True( PrintBreakStyle.Read( PrintProfileStating(), book ) is { Hyphenates: true, HyphenationFromBook: true, Css.Length: 0 }, "Hyphenation and line counts the book states were declared again" );
        var stated = PrintBreakStyle.Read( PrintProfileStating( ( "hyphenation", true ), ( "longWords", true ), ( "widows", 1 ), ( "orphans", 5 ), ( "keepNext", true ), ( "keepTogether", true ) ), book );
        Assert.True( stated is { Hyphenates: true, HyphenationFromBook: false, Css: "body, p { hyphens: auto !important } body, p { overflow-wrap: break-word !important } body, p { widows: 1 !important } " + "body, p { orphans: 5 !important } h1, h2, h3, h4, h5, h6 { break-after: avoid !important } p { break-inside: avoid !important }" }, "The stated breaking settings do not override the book: " + stated.Css );
        var off = PrintBreakStyle.Read( PrintProfileStating( ( "hyphenation", false ), ( "keepNext", false ), ( "longWords", false ), ( "keepTogether", false ), ( "linearizeTables", false ) ), book );
        Assert.True( off is { Hyphenates: false, Css: "body, p { hyphens: manual !important } :where(h1, h2, h3, h4, h5, h6) { break-after: auto }" }, "Settings switched off do not leave hyphenation to the text's own soft hyphens and take only the engine's own heading keep away: " + off.Css );
        var linearized = PrintBreakStyle.Read( PrintProfileStating( ( "linearizeTables", true ) ), PrintAuthorStyle.None ).Css;
        Assert.True( linearized == $"{PrintBreakStyle.LayoutTableSelector} {{ display: block !important }} {PrintBreakStyle.LayoutTableSelector} {{ width: auto !important }}"
            && PrintBreakStyle.LayoutTableSelector.Split( ", " ).All( selector => selector.StartsWith( "table[role=\"presentation\"]", StringComparison.Ordinal )
            || selector.StartsWith( "table[role=\"none\"]", StringComparison.Ordinal ) )
            && PrintBreakStyle.LayoutTableSelector.Contains( "table[role=\"none\"] > tbody > tr > td", StringComparison.Ordinal ),
            "Linearizing reaches a table without a presentation role or a table nested in a cell: " + linearized );
        Assert.True( PrintSettingsAreKnown( PrintBreakStyle.SettingKeys ), "A breaking setting is not in the registry" );
    }

    [ Fact( DisplayName = "Hyphenation breaks Serbian Latin, Serbian Cyrillic and English words by their language, keeps every letter of the source and reports a book without a language" ) ]
    public async Task HyphenationBreaks()
    {
        // Issue #449 ("language-aware hyphenation and wrapping without modifying canonical text"; "test long words,
        // multilingual"; "exact source text ... coverage, no truncation"; "clear exceptions/warnings"): with hyphenation on,
        // Serbian Latin, Serbian Cyrillic and English text break inside words by their own language; the letters on the
        // pages are the letters of the source in order; a book without a language is a finding and breaks no word.
        const string latin = "Neprestanim razgovorima o međunarodnim odnosima, najrazličitijim nepredvidljivostima, preduzetništvu, samoupravljanju i odgovornostima.";
        const string cyrillic = "Непрестаним разговорима о међународним односима, најразличитијим непредвидљивостима, предузетништву, самоуправљању и одговорностима.";
        const string english = "Internationalization characteristically demonstrates misunderstandings, responsibilities, interchangeability and counterproductive disproportionality.";
        const string words = $"<p>{latin} {latin}</p><p lang='sr-Cyrl' xml:lang='sr-Cyrl'>{cyrillic} {cyrillic}</p><p lang='en' xml:lang='en'>{english} {english}</p>";
        var multilingual = await MeasuredBook( " p { padding: 0 45pt }", words );
        var expectedLetters = string.Concat( ( latin + latin + cyrillic + cyrillic + english + english ).Where( char.IsLetterOrDigit ) );
        var before = ResourceBytes( multilingual );
        var plain = ( await PrintBreakBook( multilingual ) ).Layout;
        Assert.True( plain.Fonts.Any( font => font.Face.Contains( "Liberation Serif", StringComparison.Ordinal ) ), "The multilingual layout failed to use the measurement font: " + string.Join( ", ", plain.Fonts ) );
        Assert.True( LineEndHyphens( plain ) == 0
            && PrintLetters( plain ) == expectedLetters
            && plain.Findings.IsEmpty,
            $"A print without hyphenation broke a word or lost text: {LineEndHyphens( plain )} / {PrintLetters( plain ) == expectedLetters} / {string.Join( " | ", plain.Findings.Select( reported => reported.Kind + ": " + reported.Message ) )}" );
        var hyphenated = ( await PrintBreakBook( multilingual, ( "hyphenation", true ) ) ).Layout;
        Assert.True( PrintLetters( hyphenated ) == expectedLetters, "Hyphenation changed or lost letters of the source: " + PrintLetters( hyphenated ) );
        Assert.True( hyphenated.Findings.IsEmpty
            && PrintPagesText( hyphenated ) != PrintPagesText( plain ), "Hyphenation did not change the lines or reported a finding" );
        foreach ( var ( language, body ) in new[]
        {
            ( "sr-Latn", $"<p>{latin} {latin}</p>" ),
            ( "sr-Cyrl", $"<p>{cyrillic} {cyrillic}</p>" ),
            ( "en", $"<p>{english} {english}</p>" ),
            ( "sr", $"<p>{cyrillic} {latin}</p>" )
        }

        )
        {
            var one = ( await PrintBreakBook( await MeasuredBook( " p { padding: 0 45pt }", body, language ), ( "hyphenation", true ) ) ).Layout;
            Assert.True( LineEndHyphens( one ) > 0 && one.Findings.IsEmpty, $"No word was hyphenated in a book whose language is {language}" );
        }

        var nameless = await MeasuredBook( " p { padding: 0 45pt }", $"<p>{latin} {latin}</p>", null );
        var unknown = ( await PrintBreakBook( nameless, ( "hyphenation", true ) ) ).Layout;
        Assert.True( unknown.Findings is [ { Kind: PrintFindingKind.HyphenationLanguageUnknown } finding ]
            && finding.Message == PrintText.PrintHyphenationNeedsTheBookLanguage
            && LineEndHyphens( unknown ) == 0
            && ( await PrintBreakBook( nameless ) ).Layout.Findings.IsEmpty,
            "A book without a language was hyphenated or the missing language was not reported once" );
        // Issue #588 (language-sensitive diagnostics): a chapter declaration is sufficient without OPF language metadata.
        const string narrow = " p { padding: 0 45pt }";
        var chapterLanguage = await MeasuredBook( narrow, $"<p>{english} {english}</p>", null, bodyAttributes: " xml:lang='en'" );
        var chapterPrint = ( await PrintBreakBook( chapterLanguage, ( "hyphenation", true ) ) ).Layout;
        Assert.True( chapterPrint.Findings.IsEmpty && LineEndHyphens( chapterPrint ) > 0, "The print did not use the declared chapter language" );
        var partlyTagged = await MeasuredBook( narrow, $"<p lang='en'>{english} {english}</p><p>{latin}</p>", null );
        var mixedPrint = ( await PrintBreakBook( partlyTagged, ( "hyphenation", true ) ) ).Layout;
        Assert.True( mixedPrint.Findings is [ { Kind: PrintFindingKind.HyphenationLanguageUnknown, DocumentPath: PrintStyleChapter } ]
            && LineEndHyphens( mixedPrint ) > 0, "Untagged text hid the language of the tagged paragraph or was not reported at its chapter" );
        // Issue #588: BCP 47 permits an undetermined language even when the chapter inherits a known one.
        foreach ( var tag in new[] { "und", "UND-Latn" }

        )
        {
            var undetermined = await MeasuredBook( narrow, $"<p lang='{tag}'>{english}</p>", "en" );
            var layout = ( await PrintBreakBook( undetermined, ( "hyphenation", true ) ) ).Layout;
            Assert.True( layout.Findings is [ { Kind: PrintFindingKind.HyphenationLanguageUnknown, DocumentPath: PrintStyleChapter } ]
                && LineEndHyphens( layout ) == 0, $"The undetermined language tag {tag} was treated as a known language or given inherited patterns" );
        }

        // Issue #588: empty XHTML declarations reset the inherited language at chapter or paragraph scope.
        var resetChapter = await MeasuredBook( narrow, $"<p>{english}</p>", "en", rootAttributes: " lang='en'", bodyAttributes: " xml:lang=''" );
        var resetParagraph = await MeasuredBook( narrow, $"<p lang=''>{english}</p>", "en" );
        foreach ( var source in new[] { resetChapter, resetParagraph }

        )
        {
            var committed = ResourceBytes( source );
            var layout = ( await PrintBreakBook( source, ( "hyphenation", true ) ) ).Layout;
            Assert.True( layout.Findings is [ { Kind: PrintFindingKind.HyphenationLanguageUnknown, DocumentPath: PrintStyleChapter } ]
                && LineEndHyphens( layout ) == 0
                && SameResources( source, committed ), "An explicit language reset inherited hyphenation or changed the source" );
        }

        Assert.True( SameResources( multilingual, before ) && multilingual.Documents.All( document => !document.Dirty ), "Hyphenation changed the book" );
    }

    // Issue #449 ("test long words"; "no truncation"): a word wider than the line runs over the edge of the page unless
    // the profile breaks long words; then every piece is inside the page and no letter is lost.
    [ Fact( DisplayName = "A word wider than its line is broken inside the page only when the profile breaks long words, without losing a letter" ) ]
    public async Task OverwideWord()
    {
        var word = string.Concat( Enumerable.Repeat( "nepredvidljivostima", 12 ) );
        var book = await MeasuredBook( "", $"<p>Pre {word} posle.</p>" );
        var whole = ( await PrintBreakBook( book ) ).Layout;
        var broken = ( await PrintBreakBook( book, ( "longWords", true ) ) ).Layout;
        Assert.True( RightmostTextEdge( whole ) > whole.Pages[ 0 ].WidthPoints
            && RightmostTextEdge( broken ) <= broken.Pages[ 0 ].WidthPoints,
            $"The long word is not inside the page only with the setting: {RightmostTextEdge( whole )} / {RightmostTextEdge( broken )}" );
        Assert.True( PrintLetters( broken ) == "Pre" + word + "posle"
            && PrintLetters( whole ) == PrintLetters( broken ), "Breaking a long word lost or changed letters: " + PrintLetters( broken ) );
        return;
        static double RightmostTextEdge( PrintLayout layout ) => layout.Pages.SelectMany( page => page.TextRuns ).Max( run => run.Bounds.Left + run.Bounds.Width );
    }

    [ Fact( DisplayName = "Widows, orphans, headings kept with what follows and paragraphs kept together decide the lines at a page break, and a paragraph taller than a page still ends" ) ]
    public async Task WidowAndOrphanRules()
    {
        var perPage = LinesPerPage( ( await PrintBreakBook( await MeasuredBook( "", $"<p>{Lines( "r", 90 )}</p>" ) ) ).Layout )[ 0 ];
        Assert.True( perPage > 12, $"The page holds too few lines to test breaks: {perPage}" );
        var orphan = $"<p>{Lines( "a", perPage - 1 )}</p><p>{Lines( "b", 6 )}</p>";
        Assert.True( ( await ParagraphPageCounts( orphan ) ).SequenceEqual( [ perPage - 1, 6 ] )
            && ( await ParagraphPageCounts( orphan, ( "orphans", 1 ) ) ).SequenceEqual( [ perPage, 5 ] ),
            $"One line of a paragraph at the foot of a page did not follow the orphans setting: {string.Join( ",", await ParagraphPageCounts( orphan ) )} / {string.Join( ",", await ParagraphPageCounts( orphan, ( "orphans", 1 ) ) )}" );
        var widow = $"<p>{Lines( "a", perPage - 5 )}</p><p>{Lines( "b", 6 )}</p>";
        Assert.True( ( await ParagraphPageCounts( widow ) ).SequenceEqual( [ perPage - 1, 2 ] )
            && ( await ParagraphPageCounts( widow, ( "widows", 1 ) ) ).SequenceEqual( [ perPage, 1 ] )
            && ( await ParagraphPageCounts( widow, ( "widows", 4 ) ) ).SequenceEqual( [ perPage - 3, 4 ] ),
            $"The last lines of a paragraph at the head of a page did not follow the widows setting: {string.Join( ",", await ParagraphPageCounts( widow ) )} / {string.Join( ",", await ParagraphPageCounts( widow, ( "widows", 1 ) ) )} / {string.Join( ",", await ParagraphPageCounts( widow, ( "widows", 4 ) ) )}" );
        var heading = $"<p>{Lines( "a", perPage - 1 )}</p><h2>Naslov</h2><p>{Lines( "b", 4 )}</p>";
        Assert.True( ( await ParagraphPageCounts( heading ) ).SequenceEqual( [ perPage - 1, 5 ] )
            && ( await ParagraphPageCounts( heading, ( "keepNext", false ) ) ).SequenceEqual( [ perPage, 4 ] ),
            $"A heading at the foot of a page did not follow the keep-with-next setting: {string.Join( ",", await ParagraphPageCounts( heading ) )} / {string.Join( ",", await ParagraphPageCounts( heading, ( "keepNext", false ) ) )}" );
        var free = await MeasuredBook( " h2 { break-after: auto }", heading );
        var bound = await MeasuredBook( " h2 { break-after: avoid }", heading );
        var ownBreak = LinesPerPage( ( await PrintBreakBook( free ) ).Layout );
        var overridden = LinesPerPage( ( await PrintBreakBook( free, ( "keepNext", true ) ) ).Layout );
        var ownKeep = LinesPerPage( ( await PrintBreakBook( bound, ( "keepNext", false ) ) ).Layout );
        Assert.True( ownBreak.SequenceEqual( [ perPage, 4 ] )
            && overridden.SequenceEqual( [ perPage - 1, 5 ] )
            && ownKeep.SequenceEqual( [ perPage - 1, 5 ] ),
            $"The book's own break after a heading did not apply by default, yield to the stated keep and survive the keep switched off: {string.Join( ",", ownBreak )} / {string.Join( ",", overridden )} / {string.Join( ",", ownKeep )}" );
        var together = $"<p>{Lines( "a", perPage - 4 )}</p><p>{Lines( "b", 8 )}</p>";
        Assert.True( ( await ParagraphPageCounts( together ) ).SequenceEqual( [ perPage, 4 ] )
            && ( await ParagraphPageCounts( together, ( "keepTogether", true ) ) ).SequenceEqual( [ perPage - 4, 8 ] ),
            $"A paragraph kept together did not move whole to the next page: {string.Join( ",", await ParagraphPageCounts( together ) )} / {string.Join( ",", await ParagraphPageCounts( together, ( "keepTogether", true ) ) )}" );
        var tall = await MeasuredBook( "", $"<p>{Lines( "a", 3 )}</p><p>{Lines( "b", perPage * 2 + 5 )}</p><p>{Lines( "c", 3 )}</p>" );
        var kept = await PrintBreakBook( tall, ( "keepTogether", true ) );
        var pages = LinesPerPage( kept.Layout );
        Assert.True( pages.Sum() == perPage * 2 + 11
            && pages.Length is >= 3 and <= 5
            && pages.All( count => count <= perPage ),
            "A paragraph taller than a page did not end with every line on a page: " + string.Join( ",", pages ) );
        Assert.True( kept.Pdf.SequenceEqual( ( await PrintBreakBook( tall, ( "keepTogether", true ) ) ).Pdf ), "The same book and breaking settings did not give the same PDF" );
        return;
        async Task<int[]> ParagraphPageCounts( string body, params ( string Key, object Value )[] values ) => LinesPerPage( ( await PrintBreakBook( await MeasuredBook( "", body ), values ) ).Layout );
    }

    // Issue #449 ("preserve semantic tables unless explicit output-only layout-table linearization"; "tables"): with
    // the setting on, the cells of a layout table stand one under the other while a data table keeps its row, and
    // neither the text nor the book changes.
    [ Fact( DisplayName = "Linearizing sets the cells of a layout table one under the other, leaves a data table in rows and changes neither the text nor the book" ) ]
    public async Task LinearizedFlow()
    {
        var book = await MeasuredBook( "", "<table role='presentation'><tr><td>levo</td><td>desno</td></tr><tr><td>dole</td><td><table><tr><td>unutra1</td><td>unutra2</td></tr></table></td></tr></table>" + "<table><tr><th>zaglavlje1</th><th>zaglavlje2</th></tr><tr><td>podatak1</td><td>podatak2</td></tr></table>" );
        var before = ResourceBytes( book );
        var rows = ( await PrintBreakBook( book ) ).Layout;
        var linear = ( await PrintBreakBook( book, ( "linearizeTables", true ) ) ).Layout;
        Assert.True( SameRow( rows, "levo", "desno" )
            && SameRow( rows, "unutra1", "unutra2" )
            && SameRow( rows, "podatak1", "podatak2" ), "A print without the setting did not lay the tables out in rows" );
        Assert.True( !SameRow( linear, "levo", "desno" )
            && BaselineOf( linear, "levo" ) < BaselineOf( linear, "desno" )
            && BaselineOf( linear, "desno" ) < BaselineOf( linear, "dole" ), "The cells of the layout table do not stand one under the other in reading order" );
        Assert.True( SameRow( linear, "unutra1", "unutra2" )
            && SameRow( linear, "podatak1", "podatak2" )
            && SameRow( linear, "zaglavlje1", "zaglavlje2" ), "Linearizing flattened a data table" );
        Assert.True( PrintLetters( linear ) == PrintLetters( rows )
            && linear.Findings.IsEmpty
            && SameResources( book, before ), "Linearizing changed the text, reported a finding or changed the book" );
        return;
        static double BaselineOf( PrintLayout layout, string word ) => Math.Round( layout.Pages.SelectMany( page => page.TextRuns ).First( run => run.Text.Contains( word, StringComparison.Ordinal ) ).Baseline, 1 );
        static bool SameRow( PrintLayout layout, string left, string right ) => BaselineOf( layout, left ) == BaselineOf( layout, right );
    }

    // Issue #588 ("multiline hyphenation exact source/anchor coverage", transferred from #449's "exact source text/anchor
    // coverage"; "preview/PDF identity"): a paragraph hyphenated over many lines, through an emphasis and a link, across a
    // page and across columns, and a Cyrillic paragraph after it: every line keeps the anchor of its own paragraph, the
    // lines of each anchor give back the source text of its element exactly once the hyphens of hyphenation are taken
    // out, and the PDF holds the letters of each laid-out page. The book does not change.
    [ Fact( DisplayName = "Lines hyphenated over several lines, pages and columns keep the anchor of their paragraph and give back its exact source text, in the layout and the PDF" ) ]
    public async Task HyphenatedLineLimit()
    {
        // Issue #449 ("language-aware hyphenation and wrapping without modifying canonical text"; "test long words,
        // multilingual"; "exact source text ... coverage, no truncation"; "clear exceptions/warnings"): with hyphenation on,
        // Serbian Latin, Serbian Cyrillic and English text break inside words by their own language; the letters on the
        // pages are the letters of the source in order; a book without a language is a finding and breaks no word.
        const string latin = "Neprestanim razgovorima o međunarodnim odnosima, najrazličitijim nepredvidljivostima, preduzetništvu, samoupravljanju i odgovornostima.";
        const string cyrillic = "Непрестаним разговорима о међународним односима, најразличитијим непредвидљивостима, предузетништву, самоуправљању и одговорностима.";
        var repeated = string.Join( " ", Enumerable.Repeat( latin, 5 ) );
        var anchored = await MeasuredBook( "", $"<p id='dugi'>{latin} <em>kurzivni {latin}</em> tekst <a href='#cir'>povezani {latin}</a>, {repeated}</p><p id='cir' lang='sr-Cyrl' xml:lang='sr-Cyrl'>{cyrillic} {cyrillic} {cyrillic}</p>" );
        var before = ResourceBytes( anchored );
        var dom = anchored.Documents.Single( document => document.Path == PrintStyleChapter ).Dom;
        foreach ( var ( columns, what ) in new[] { ( 1, "one column" ), ( 2, "two columns" ) }

        )
        {
            var output = await PrintLinesOnA6( anchored, ( "exactLine", 12 ), [ ( "hyphenation", true ), ( "columns", columns ), ( "columnGap", 4 ), ( "header", "none" ), ( "footer", "none" ) ] );
            var layout = output.Layout;
            var runs = layout.Pages.SelectMany( page => page.TextRuns ).ToArray();
            Assert.True( runs.All( run => run.Source is { Path: PrintStyleChapter, ElementId: "dugi" or "cir" } )
                && runs.Where( run => run.Source!.ElementId == "dugi" ).All( run => run.Source!.ElementPath == "/html/body[1]/p[1]" ),
                $"A hyphenated line in {what} lost the anchor of its paragraph: " + string.Join( " | ", runs.Where( run => run.Source?.ElementId is not ( "dugi" or "cir" ) ).Select( run => run.Text ) ) );
            foreach ( var id in new[] { "dugi", "cir" }

            )
            {
                var ( text, hyphens ) = AnchoredText( layout, id );
                var source = string.Join( " ", dom.GetElementById( id )!.TextContent.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
                Assert.True( text == source
                    && hyphens >= 2, $"The hyphenated lines of #{id} in {what} do not give back its source text ({hyphens} hyphens): {text}" );
            }

            Assert.True( layout.Pages.Count( page => page.TextRuns.Any( run => run.Source!.ElementId == "dugi" ) ) >= 2
                && layout.Findings.IsEmpty,
                $"The hyphenated paragraph in {what} did not cross a page or reported a finding" );
            Assert.True( PdfPageTexts( output ).Select( PrintLettersOf ).SequenceEqual( layout.Pages.Select( page => PrintLettersOf( string.Concat( page.TextRuns.Select( run => run.Text ) ) ) ) ),
                $"The PDF in {what} does not hold the letters of each laid-out page" );
        }

        Assert.True( PrintLeftBook( anchored, before ), "Hyphenating the print changed the book" );
        return;
        // The lines of one anchor in reading order, a new line where the baseline changes or the text moves back to
        // the left: a line that ends in a hyphen continues its word on the next, every other line ends a word.
        static ( string Text, int Hyphens ) AnchoredText( PrintLayout layout, string id )
        {
            var lines = new List<string>();
            PrintTextRun? previous = null;
            foreach ( var run in layout.Pages.SelectMany( page => page.TextRuns ).Where( run => run.Source?.ElementId == id ) )
            {
                if ( previous is null || Math.Abs( run.Baseline - previous.Baseline ) > 1 || run.Bounds.Left < previous.Bounds.Left )
                {
                    lines.Add( "" );
                }

                lines[ ^ 1 ] += run.Text;
                previous = run;
            }

            var text = new StringBuilder();
            var hyphens = 0;
            var continues = false;
            foreach ( var line in lines.Select( line => line.Trim() ) )
            {
                if ( text.Length > 0 && !continues )
                {
                    text.Append( ' ' );
                }

                continues = line is [ .., '-' or '‐' ];
                hyphens += continues ? 1 : 0;
                text.Append( continues ? line[ .. ^ 1 ] : line );
            }

            return ( text.ToString(), hyphens );
        }
    }

    // Issue #588 ("language without patterns diagnostic if possible"): a print reports each sampled language with no
    // automatic breakpoints once. A sample with a breakpoint, a text with no long words and a print without
    // hyphenation report nothing.
    [ Fact( DisplayName = "Hyphenation reports sampled languages with no automatic breakpoints once" ) ]
    public async Task HyphenationFindings()
    {
        // Issue #449 ("language-aware hyphenation and wrapping without modifying canonical text"; "test long words,
        // multilingual"; "exact source text ... coverage, no truncation"; "clear exceptions/warnings"): with hyphenation on,
        // Serbian Latin, Serbian Cyrillic and English text break inside words by their own language; the letters on the
        // pages are the letters of the source in order; a book without a language is a finding and breaks no word.
        const string latin = "Neprestanim razgovorima o međunarodnim odnosima, najrazličitijim nepredvidljivostima, preduzetništvu, samoupravljanju i odgovornostima.";
        const string english = "Internationalization characteristically demonstrates misunderstandings, responsibilities, interchangeability and counterproductive disproportionality.";
        const string hungarian = "Az önkormányzatok egészségügyi intézményei magyarországi kormányzati támogatással működnek.";
        Assert.True( Hyphenator.FindBreakPoints( "önkormányzatok", "hu" ).Count == 0
            && Hyphenator.FindBreakPoints( "nepredvidljivostima", "sr-Latn" ).Count > 0, "The engine now hyphenates Hungarian or no longer Serbian, so this fixture no longer shows a language without patterns" );
        var book = await MeasuredBook( "", $"<p>{hungarian}</p><p>{hungarian}</p>", "hu" );
        var mixed = await MeasuredBook( "", $"<p>{latin}</p><p lang='hu' xml:lang='hu'>{hungarian}</p><p xml:lang='hu'>{hungarian}</p><p lang='de'>Igen.</p>" );
        var before = ResourceBytes( mixed );
        var expected = ErrorText.Format( PrintText.PrintHyphenationPatternsMissing, "hu" );
        // Issue #588: the print flow must retain the nearer of the chapter's language declarations.
        var bodyLanguage = await MeasuredBook( "", $"<p>{hungarian}</p>", rootAttributes: " lang='en'", bodyAttributes: " xml:lang='hu'" );
        foreach ( var ( source, what ) in new[]
        {
            ( book, "a Hungarian book" ),
            ( mixed, "a Serbian book with Hungarian paragraphs" ),
            ( bodyLanguage, "an English chapter with Hungarian body language" )
        }

        )
        {
            var layout = ( await PrintBreakBook( source, ( "hyphenation", true ) ) ).Layout;
            Assert.True( layout.Findings is [ { Kind: PrintFindingKind.HyphenationPatternsMissing } finding ]
                && finding.Message == expected,
                $"The language without patterns in {what} was not reported once: " + string.Join( " | ", layout.Findings.Select( reported => reported.Kind + ": " + reported.Message ) ) );
            Assert.True( ( await PrintBreakBook( source ) ).Layout.Findings.IsEmpty, $"A print of {what} without hyphenation reported a finding" );
        }

        Assert.True( ( await PrintBreakBook( await MeasuredBook( "", $"<p>{latin}</p><p lang='en' xml:lang='en'>{english}</p>" ), ( "hyphenation", true ) ) ).Layout.Findings.IsEmpty, "A language the engine hyphenates was reported as having no patterns" );
        // Issue #588: the diagnostic points to the first chapter with a sample, even if the language appears earlier.
        var chapters = await PrintContentsBook( null, "<p lang='hu'>Igen.</p>", $"<p lang='hu'>{hungarian}</p>", $"<p lang='hu'>{hungarian}</p>" );
        var chapterFinding = ( await PrintBreakBook( chapters, ( "hyphenation", true ) ) ).Layout.Findings.Single( finding => finding.Kind == PrintFindingKind.HyphenationPatternsMissing );
        Assert.True( chapterFinding.DocumentPath == chapters.Documents[ 1 ].Path, "The hyphenation diagnostic did not identify the chapter that supplied its sample" );
        // Issue #588: repetitions and case variants without breakpoints cannot exhaust a supported language's sample.
        const string repeated = "xxxxxxxx";
        const string breakable = "internationalization";
        Assert.True( Hyphenator.FindBreakPoints( repeated, "en" ).Count == 0
            && Hyphenator.FindBreakPoints( breakable, "en" ).Count > 0, "The hyphenator no longer distinguishes the repeated word from the breakable word in this fixture" );
        var noBreaks = await MeasuredBook( "", $"<p>{repeated}.</p>", "en" );
        var noBreaksPrint = await PrintBreakBook( noBreaks, ( "hyphenation", true ) );
        Assert.True( noBreaksPrint.Layout.Findings is [ { Kind: PrintFindingKind.HyphenationPatternsMissing, DocumentPath: PrintStyleChapter } sample ]
            && sample.Message == ErrorText.Format( PrintText.PrintHyphenationPatternsMissing, "en" ), "The diagnostic did not describe the sample of unbreakable English text" );
        var variants = Enumerable.Range( 0, 80 ).Select( mask => string.Concat( repeated.Select( ( letter, index ) => ( mask & ( 1 << index ) ) == 0 ? letter : char.ToUpperInvariant( letter ) ) ) );
        var repetitions = string.Join( ' ', Enumerable.Repeat( repeated, 80 ).Concat( variants ) );
        var repeatedBook = await MeasuredBook( "", $"<p>{repetitions} {breakable}.</p>", "en" );
        var repeatedPrint = await PrintBreakBook( repeatedBook, ( "hyphenation", true ) );
        Assert.False( repeatedPrint.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.HyphenationPatternsMissing ), "Repetitions or case variants of an unbreakable word hid the language's patterns" );
        // Issue #588: CSS identifiers and template content never become words in the print.
        var shortBook = await PrintBodyBook( "", ".extraordinaryidentifier { color: black }", "<p>Igen.</p><template><p>önkormányzatok</p></template>", "hu" );
        var shortPrint = await PrintBreakBook( shortBook, ( "hyphenation", true ) );
        Assert.False( shortPrint.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.HyphenationPatternsMissing ), "Hyphenation judged the language of a short chapter from its non-printing markup" );
        Assert.True( PdfPageTexts( shortPrint ).Any( page => page.Contains( "Igen.", StringComparison.Ordinal ) ), "The short chapter did not reach the PDF text layer" );
        Assert.True( PrintLeftBook( mixed, before ), "Judging the languages changed the book" );
    }

    // Issue #588: supplementary letters count as letters, and each counts only once toward the sample threshold.
    [ Fact( DisplayName = "Hyphenation diagnostics sample supplementary letters at the same word length as BMP letters" ) ]
    public void HyphenationDiagnostics()
    {
        const string letter = "\U00010400";
        const string language = "en-Dsrt";
        var sevenLetters = string.Concat( Enumerable.Repeat( letter, 7 ) );
        var eightLetters = sevenLetters + letter;
        Assert.True( Hyphenator.FindBreakPoints( eightLetters, language ).Count == 0, "The engine now hyphenates the supplementary-letter sample" );
        var flow = $"<html lang='{language}'><body><p>{sevenLetters}🙂{sevenLetters}</p></body></html>";
        Assert.True( PrintHyphenationLanguages.Inspect( flow, CancellationToken.None ).WithoutBreakpoints.IsEmpty, "The diagnostic counted UTF-16 code units as letters or joined words across a supplementary symbol" );
        var longWordFlow = $"<html lang='{language}'><body><p>{eightLetters}</p></body></html>";
        Assert.True( PrintHyphenationLanguages.Inspect( longWordFlow, CancellationToken.None ).WithoutBreakpoints is [ ( language, null ) ], "The diagnostic missed a long word written with supplementary letters" );
    }

    private static Task<PrintOutput> PrintBreakBook( Book source, params ( string Key, object Value )[] values ) => PrintLinesOnA6( source, ( "exactLine", 12 ), values );

    private static int LineEndHyphens( PrintLayout layout ) => layout.Pages.Sum( page => page.TextRuns.GroupBy( run => Math.Round( run.Baseline, 1 ) ).Count( line => line.MaxBy( run => run.Bounds.Left )!.Text.TrimEnd() is [ .., '-' or '‐' ] ) );
    // Issue #449 ("widow/orphan, keep with next"; "avoid pagination infinite loops for blocks larger than page"; "no
    // truncation"): with every line 12pt high the lines per page are counted. The line counts of a paragraph at a page
    // break follow the stated widows and orphans, a heading stays with what follows, a paragraph kept together moves
    // whole, and one taller than a page still breaks so that the layout ends with every line on a page.
    private static string Lines( string name, int count ) => string.Join( "<br/>", Enumerable.Range( 1, count ).Select( number => name + number ) );

    private static int[] LinesPerPage( PrintLayout layout ) => [ .. layout.Pages.Select( page => page.TextRuns.Select( run => Math.Round( run.Baseline, 1 ) ).Distinct().Count() ) ];
}
