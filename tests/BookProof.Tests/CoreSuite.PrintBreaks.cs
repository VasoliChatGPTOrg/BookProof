using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// The line and page breaking settings of a print profile (#449): hyphenation, long words, widows and orphans, keeping
// headings and paragraphs, and linearizing layout tables, as CSS for the engine and as seen on the laid-out pages.
internal sealed partial class CoreSuite
{
    /// <summary>Every line of the measured books is one 12pt line: the text, the headings and the cells share one size and have no margins.</summary>
    private const string PrintBreakBase = "p, h2, td { font-size: 10pt; margin: 0; padding: 0; font-weight: normal } table { border-collapse: collapse; width: 100% }";

    private async Task PrintBreakChecks()
    {
        // Issue #449 ("language-aware hyphenation and wrapping"; "preserve semantic tables unless explicit output-only
        // layout-table linearization"; mockup fields hyphenation, longWords, widows, orphans, keepNext, keepTogether,
        // linearizeTables): each setting is one declaration of the user stylesheet; what the profile states overrides the
        // book, what it leaves alone declares nothing, and only tables with a presentation role are linearized.
        await Test( "The breaking settings of a print profile declare hyphenation, long-word breaks, widows, orphans and keeps, and linearize only layout tables",
            () =>
            {
                var book = PrintAuthorStyle.Read( [ "body { hyphens: auto; widows: 3 } p { orphans: 4 }" ] );
                Check( PrintBreakStyle.Read( PrintProfileStating(), PrintAuthorStyle.None ) is { Hyphenates: false, HyphenationFromBook: false, Css.Length: 0 },
                    "The defaults declare something, although the engine keeps headings with what follows by itself" );
                Check( PrintBreakStyle.Read( PrintProfileStating(), book ) is { Hyphenates: true, HyphenationFromBook: true, Css.Length: 0 },
                    "Hyphenation and line counts the book states were declared again" );

                var stated = PrintBreakStyle.Read( PrintProfileStating( ( "hyphenation", true ), ( "longWords", true ), ( "widows", 1 ), ( "orphans", 5 ), ( "keepNext", true ), ( "keepTogether", true ) ), book );
                Check( stated is
                {
                    Hyphenates: true, HyphenationFromBook: false, Css: "body, p { hyphens: auto !important } body, p { overflow-wrap: break-word !important } body, p { widows: 1 !important } "
                    + "body, p { orphans: 5 !important } h1, h2, h3, h4, h5, h6 { break-after: avoid !important } p { break-inside: avoid !important }"
                }, "The stated breaking settings do not override the book: " + stated.Css );

                var off = PrintBreakStyle.Read( PrintProfileStating( ( "hyphenation", false ), ( "keepNext", false ), ( "longWords", false ), ( "keepTogether", false ), ( "linearizeTables", false ) ), book );
                Check( off is { Hyphenates: false, Css: "body, p { hyphens: manual !important } h1, h2, h3, h4, h5, h6 { break-after: auto }" },
                    "Settings switched off do not leave hyphenation to the text's own soft hyphens and take only the engine's own heading keep away: " + off.Css );

                var linearized = PrintBreakStyle.Read( PrintProfileStating( ( "linearizeTables", true ) ), PrintAuthorStyle.None ).Css;
                Check( linearized == $"{PrintBreakStyle.LayoutTableSelector} {{ display: block !important }} {PrintBreakStyle.LayoutTableSelector} {{ width: auto !important }}"
                       && PrintBreakStyle.LayoutTableSelector.Split( ", " ).All( selector => selector.StartsWith( "table[role=\"presentation\"]", StringComparison.Ordinal ) || selector.StartsWith( "table[role=\"none\"]", StringComparison.Ordinal ) )
                       && PrintBreakStyle.LayoutTableSelector.Contains( "table[role=\"none\"] > tbody > tr > td", StringComparison.Ordinal ),
                    "Linearizing reaches a table without a presentation role or a table nested in a cell: " + linearized );
                Check( PrintSettingsAreKnown( PrintBreakStyle.SettingKeys ), "A breaking setting is not in the registry" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #449 ("language-aware hyphenation and wrapping without modifying canonical text"; "test long words,
        // multilingual"; "exact source text ... coverage, no truncation"; "clear exceptions/warnings"): with hyphenation on,
        // Serbian Latin, Serbian Cyrillic and English text break inside words by their own language; the letters on the
        // pages are the letters of the source in order; a book without a language is a finding and breaks no word.
        const string latin = "Neprestanim razgovorima o međunarodnim odnosima, najrazličitijim nepredvidljivostima, preduzetništvu, samoupravljanju i odgovornostima.";
        const string cyrillic = "Непрестаним разговорима о међународним односима, најразличитијим непредвидљивостима, предузетништву, самоуправљању и одговорностима.";
        const string english = "Internationalization characteristically demonstrates misunderstandings, responsibilities, interchangeability and counterproductive disproportionality.";
        var words = $"<p>{latin} {latin}</p><p lang='sr-Cyrl' xml:lang='sr-Cyrl'>{cyrillic} {cyrillic}</p><p lang='en' xml:lang='en'>{english} {english}</p>";
        var multilingual = await PrintBodyBook( PrintBreakBase + " p { padding: 0 45pt }", "", words ).ConfigureAwait( false );
        var source = string.Concat( ( latin + latin + cyrillic + cyrillic + english + english ).Where( char.IsLetterOrDigit ) );

        await Test( "Hyphenation breaks Serbian Latin, Serbian Cyrillic and English words by their language, keeps every letter of the source and reports a book without a language",
            async () =>
            {
                var before = ResourceBytes( multilingual );
                var plain = ( await Print( multilingual ).ConfigureAwait( false ) ).Layout;
                Check( LineEndHyphens( plain ) == 0 && Letters( plain ) == source && plain.Findings.IsEmpty,
                    $"A print without hyphenation broke a word or lost text: {LineEndHyphens( plain )} / {Letters( plain ) == source} / {string.Join( " | ", plain.Findings.Select( reported => reported.Kind + ": " + reported.Message ) )}" );

                var hyphenated = ( await Print( multilingual, ( "hyphenation", true ) ).ConfigureAwait( false ) ).Layout;
                Check( Letters( hyphenated ) == source, "Hyphenation changed or lost letters of the source: " + Letters( hyphenated ) );
                Check( hyphenated.Findings.IsEmpty && PrintPagesText( hyphenated ) != PrintPagesText( plain ), "Hyphenation did not change the lines or reported a finding" );
                foreach ( var ( language, body ) in new[]
                         {
                             ( "sr-Latn", $"<p>{latin} {latin}</p>" ),
                             ( "sr-Cyrl", $"<p>{cyrillic} {cyrillic}</p>" ),
                             ( "en", $"<p>{english} {english}</p>" ),
                             ( "sr", $"<p>{cyrillic} {latin}</p>" )
                         } )
                {
                    var one = ( await Print( await PrintBodyBook( PrintBreakBase + " p { padding: 0 45pt }", "", body, language ).ConfigureAwait( false ), ( "hyphenation", true ) ).ConfigureAwait( false ) ).Layout;
                    Check( LineEndHyphens( one ) > 0 && one.Findings.IsEmpty, $"No word was hyphenated in a book whose language is {language}" );
                }

                var nameless = await PrintBodyBook( PrintBreakBase + " p { padding: 0 45pt }", "", $"<p>{latin} {latin}</p>", null ).ConfigureAwait( false );
                var unknown = ( await Print( nameless, ( "hyphenation", true ) ).ConfigureAwait( false ) ).Layout;
                Check( unknown.Findings is [ { Kind: PrintFindingKind.HyphenationLanguageUnknown } finding ] && finding.Message == ErrorText.PrintHyphenationNeedsTheBookLanguage && LineEndHyphens( unknown ) == 0
                       && ( await Print( nameless ).ConfigureAwait( false ) ).Layout.Findings.IsEmpty,
                    "A book without a language was hyphenated or the missing language was not reported once" );
                Check( SameResources( multilingual, before ) && multilingual.Documents.All( document => !document.Dirty ), "Hyphenation changed the book" );
            } ).ConfigureAwait( false );

        // Issue #449 ("test long words"; "no truncation"): a word wider than the line runs over the edge of the page unless
        // the profile breaks long words; then every piece is inside the page and no letter is lost.
        await Test( "A word wider than its line is broken inside the page only when the profile breaks long words, without losing a letter",
            async () =>
            {
                var word = string.Concat( Enumerable.Repeat( "nepredvidljivostima", 12 ) );
                var book = await PrintBodyBook( PrintBreakBase, "", $"<p>Pre {word} posle.</p>" ).ConfigureAwait( false );
                var whole = ( await Print( book ).ConfigureAwait( false ) ).Layout;
                var broken = ( await Print( book, ( "longWords", true ) ).ConfigureAwait( false ) ).Layout;
                Check( RightEdge( whole ) > whole.Pages[ 0 ].WidthPoints && RightEdge( broken ) <= broken.Pages[ 0 ].WidthPoints,
                    $"The long word is not inside the page only with the setting: {RightEdge( whole )} / {RightEdge( broken )}" );
                Check( Letters( broken ) == "Pre" + word + "posle" && Letters( whole ) == Letters( broken ), "Breaking a long word lost or changed letters: " + Letters( broken ) );
                return;
                static double RightEdge( PrintLayout layout ) => layout.Pages.SelectMany( page => page.TextRuns ).Max( run => run.Bounds.Left + run.Bounds.Width );
            } ).ConfigureAwait( false );

        var perPage = LinesPerPage( ( await Print( await PrintBodyBook( PrintBreakBase, "", $"<p>{Lines( "r", 90 )}</p>" ).ConfigureAwait( false ) ).ConfigureAwait( false ) ).Layout )[ 0 ];

        await Test( "Widows, orphans, headings kept with what follows and paragraphs kept together decide the lines at a page break, and a paragraph taller than a page still ends",
            async () =>
            {
                Check( perPage > 12, $"The page holds too few lines to test breaks: {perPage}" );
                var orphan = $"<p>{Lines( "a", perPage - 1 )}</p><p>{Lines( "b", 6 )}</p>";
                Check( ( await Pages( orphan ).ConfigureAwait( false ) ).SequenceEqual( [ perPage - 1, 6 ] ) && ( await Pages( orphan, ( "orphans", 1 ) ).ConfigureAwait( false ) ).SequenceEqual( [ perPage, 5 ] ),
                    $"One line of a paragraph at the foot of a page did not follow the orphans setting: {string.Join( ",", await Pages( orphan ).ConfigureAwait( false ) )} / {string.Join( ",", await Pages( orphan, ( "orphans", 1 ) ).ConfigureAwait( false ) )}" );

                var widow = $"<p>{Lines( "a", perPage - 5 )}</p><p>{Lines( "b", 6 )}</p>";
                Check( ( await Pages( widow ).ConfigureAwait( false ) ).SequenceEqual( [ perPage - 1, 2 ] ) && ( await Pages( widow, ( "widows", 1 ) ).ConfigureAwait( false ) ).SequenceEqual( [ perPage, 1 ] ) && ( await Pages( widow, ( "widows", 4 ) ).ConfigureAwait( false ) ).SequenceEqual( [ perPage - 3, 4 ] ),
                    $"The last lines of a paragraph at the head of a page did not follow the widows setting: {string.Join( ",", await Pages( widow ).ConfigureAwait( false ) )} / {string.Join( ",", await Pages( widow, ( "widows", 1 ) ).ConfigureAwait( false ) )} / {string.Join( ",", await Pages( widow, ( "widows", 4 ) ).ConfigureAwait( false ) )}" );

                var heading = $"<p>{Lines( "a", perPage - 1 )}</p><h2>Naslov</h2><p>{Lines( "b", 4 )}</p>";
                Check( ( await Pages( heading ).ConfigureAwait( false ) ).SequenceEqual( [ perPage - 1, 5 ] ) && ( await Pages( heading, ( "keepNext", false ) ).ConfigureAwait( false ) ).SequenceEqual( [ perPage, 4 ] ),
                    $"A heading at the foot of a page did not follow the keep-with-next setting: {string.Join( ",", await Pages( heading ).ConfigureAwait( false ) )} / {string.Join( ",", await Pages( heading, ( "keepNext", false ) ).ConfigureAwait( false ) )}" );
                var free = await PrintBodyBook( PrintBreakBase + " h2 { break-after: auto }", "", heading ).ConfigureAwait( false );
                var bound = await PrintBodyBook( PrintBreakBase + " h2 { break-after: avoid }", "", heading ).ConfigureAwait( false );
                var ownBreak = LinesPerPage( ( await Print( free ).ConfigureAwait( false ) ).Layout );
                var overridden = LinesPerPage( ( await Print( free, ( "keepNext", true ) ).ConfigureAwait( false ) ).Layout );
                var ownKeep = LinesPerPage( ( await Print( bound, ( "keepNext", false ) ).ConfigureAwait( false ) ).Layout );
                Check( ownBreak.SequenceEqual( [ perPage, 4 ] ) && overridden.SequenceEqual( [ perPage - 1, 5 ] ) && ownKeep.SequenceEqual( [ perPage - 1, 5 ] ),
                    $"The book's own break after a heading did not apply by default, yield to the stated keep and survive the keep switched off: {string.Join( ",", ownBreak )} / {string.Join( ",", overridden )} / {string.Join( ",", ownKeep )}" );

                var together = $"<p>{Lines( "a", perPage - 4 )}</p><p>{Lines( "b", 8 )}</p>";
                Check( ( await Pages( together ).ConfigureAwait( false ) ).SequenceEqual( [ perPage, 4 ] ) && ( await Pages( together, ( "keepTogether", true ) ).ConfigureAwait( false ) ).SequenceEqual( [ perPage - 4, 8 ] ),
                    $"A paragraph kept together did not move whole to the next page: {string.Join( ",", await Pages( together ).ConfigureAwait( false ) )} / {string.Join( ",", await Pages( together, ( "keepTogether", true ) ).ConfigureAwait( false ) )}" );

                var tall = await PrintBodyBook( PrintBreakBase, "", $"<p>{Lines( "a", 3 )}</p><p>{Lines( "b", perPage * 2 + 5 )}</p><p>{Lines( "c", 3 )}</p>" ).ConfigureAwait( false );
                var kept = await Print( tall, ( "keepTogether", true ) ).ConfigureAwait( false );
                var pages = LinesPerPage( kept.Layout );
                Check( pages.Sum() == perPage * 2 + 11 && pages.Length is >= 3 and <= 5 && pages.All( count => count <= perPage ),
                    "A paragraph taller than a page did not end with every line on a page: " + string.Join( ",", pages ) );
                Check( kept.Pdf.SequenceEqual( ( await Print( tall, ( "keepTogether", true ) ).ConfigureAwait( false ) ).Pdf ), "The same book and breaking settings did not give the same PDF" );
                return;

                async Task<int[]> Pages( string body, params ( string Key, object Value )[] values ) => LinesPerPage( ( await Print( await PrintBodyBook( PrintBreakBase, "", body ).ConfigureAwait( false ), values ).ConfigureAwait( false ) ).Layout );
            } ).ConfigureAwait( false );

        // Issue #449 ("preserve semantic tables unless explicit output-only layout-table linearization"; "tables"): with
        // the setting on, the cells of a layout table stand one under the other while a data table keeps its row, and
        // neither the text nor the book changes.
        await Test( "Linearizing sets the cells of a layout table one under the other, leaves a data table in rows and changes neither the text nor the book",
            async () =>
            {
                var book = await PrintBodyBook( PrintBreakBase, "", "<table role='presentation'><tr><td>levo</td><td>desno</td></tr><tr><td>dole</td><td><table><tr><td>unutra1</td><td>unutra2</td></tr></table></td></tr></table>"
                                                                    + "<table><tr><th>zaglavlje1</th><th>zaglavlje2</th></tr><tr><td>podatak1</td><td>podatak2</td></tr></table>" ).ConfigureAwait( false );
                var before = ResourceBytes( book );

                var rows = ( await Print( book ).ConfigureAwait( false ) ).Layout;
                var linear = ( await Print( book, ( "linearizeTables", true ) ).ConfigureAwait( false ) ).Layout;
                Check( SameRow( rows, "levo", "desno" ) && SameRow( rows, "unutra1", "unutra2" ) && SameRow( rows, "podatak1", "podatak2" ), "A print without the setting did not lay the tables out in rows" );
                Check( !SameRow( linear, "levo", "desno" ) && BaselineOf( linear, "levo" ) < BaselineOf( linear, "desno" ) && BaselineOf( linear, "desno" ) < BaselineOf( linear, "dole" ),
                    "The cells of the layout table do not stand one under the other in reading order" );
                Check( SameRow( linear, "unutra1", "unutra2" ) && SameRow( linear, "podatak1", "podatak2" ) && SameRow( linear, "zaglavlje1", "zaglavlje2" ), "Linearizing flattened a data table" );
                Check( Letters( linear ) == Letters( rows ) && linear.Findings.IsEmpty && SameResources( book, before ), "Linearizing changed the text, reported a finding or changed the book" );
                return;

                static double BaselineOf( PrintLayout layout, string word ) => Math.Round( layout.Pages.SelectMany( page => page.TextRuns ).First( run => run.Text.Contains( word, StringComparison.Ordinal ) ).Baseline, 1 );

                static bool SameRow( PrintLayout layout, string left, string right ) => BaselineOf( layout, left ) == BaselineOf( layout, right );
            } ).ConfigureAwait( false );
        return;

        static Task<PrintOutput> Print( Book source, params ( string Key, object Value )[] values ) => PrintLinesOnA6( source, ( "exactLine", 12 ), values );

        static string Letters( PrintLayout layout ) => string.Concat( layout.Pages.SelectMany( page => page.TextRuns ).SelectMany( run => run.Text ).Where( char.IsLetterOrDigit ) );

        static int LineEndHyphens( PrintLayout layout ) => layout.Pages.Sum( page => page.TextRuns
            .GroupBy( run => Math.Round( run.Baseline, 1 ) )
            .Count( line => line.MaxBy( run => run.Bounds.Left )!.Text.TrimEnd() is [ .., '-' or '‐' ] ) );

        // Issue #449 ("widow/orphan, keep with next"; "avoid pagination infinite loops for blocks larger than page"; "no
        // truncation"): with every line 12pt high the lines per page are counted. The line counts of a paragraph at a page
        // break follow the stated widows and orphans, a heading stays with what follows, a paragraph kept together moves
        // whole, and one taller than a page still breaks so that the layout ends with every line on a page.
        static string Lines( string name, int count ) => string.Join( "<br/>", Enumerable.Range( 1, count ).Select( number => name + number ) );

        static int[] LinesPerPage( PrintLayout layout ) => [ .. layout.Pages.Select( page => page.TextRuns.Select( run => Math.Round( run.Baseline, 1 ) ).Distinct().Count() ) ];
    }
}
