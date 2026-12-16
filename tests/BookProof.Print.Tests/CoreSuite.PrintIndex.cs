using System.Text.RegularExpressions;
using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;

namespace Vipl.BookProof.Tests;

// The printed index of a print output (#595): entries from the book's semantic index, the final page labels of their
// occurrences, the problems of the book's index, the order of each language, all without changing the book.
internal sealed partial class CoreSuite
{
    private async Task PrintIndexChecks()
    {
        string[] bodies =
        [
            "<h1>Uvod</h1><p>Reč <span id='i1' epub:type='index-term'>Kant</span> i <span id='i2' epub:type='index-term'>Ljubav</span>.</p>",
            "<p><span id='i3' epub:type='index-term'>Kant</span> opet, pa <span id='i4' epub:type='index-term'>kant</span> malim slovom, i <span id='i5' epub:type='index-term'>Lopta</span>.</p>",
            "<p>Pre indeksa: <span id='i6' epub:type='index-term'>Čačak</span>.</p><section epub:type='index'><h2>Indeks</h2><ul epub:type='index-entry-list'>"
            + "<li epub:type='index-entry'><span epub:type='index-term'>Kant</span> <a epub:type='index-locator' href='prva.xhtml#i1'>1</a>, <a epub:type='index-locator' href='druga.xhtml#i3'>2</a>,"
            + " <a epub:type='index-locator' href='druga.xhtml#nema'>3</a></li>"
            + "<li epub:type='index-entry'><span epub:type='index-term'>kant</span> <a epub:type='index-locator' href='druga.xhtml#i4'>1</a>, <a epub:type='index-locator' href='prva.xhtml#i1'>2</a></li>"
            + "<li epub:type='index-entry'>Cveće, vidi Lopta</li></ul></section>"
        ];
        var book = await PrintContentsBook( null, bodies );

        // Issue #595 ("Implement printIndex using semantic references and final paginated logical page labels"; "actual
        // PDF verification"; "No canonical modifications"; #460 "generate actual printed index page references after
        // layout, not fake labels"): the printed index takes the place of the entry list of the book's index section and
        // names, for each term, the labels of the pages its marked occurrences are on, each page once and each a link to
        // its occurrence. The PDF's text, links and page labels state the same, with Roman front matter too, and the
        // book's own locators are neither printed nor changed, nor listed among the fallback links of the contents (#589). A
        // profile without printIndex prints the book's index as is. Issue #595 open points "letter group headings" and
        // "doc-index role" (delegated by the owner, 2026-12-09): the entries of each Serbian Latin letter, Lj one letter,
        // follow a heading of it, and the copy of the book's index section becomes role="doc-index" with an Index element
        // in a tagged PDF, while the book's section keeps the attributes it has.
        await Test( "The printed index names the final page labels of each term's occurrences, each page once and linked to its occurrence, in place of the book's own locators",
            async () =>
            {
                var before = ResourceBytes( book );
                var output = await PrintOnA6( book, PrintProfileStating( ( "printIndex", true ) ) );
                var layout = output.Layout;
                var pdf = PdfPageSource.Open( [ .. output.Pdf ] );
                Check( PrintPageTexts( layout ) is [ _, _, "Pre indeksa: Čačak. Indeks C Cveće, vidi Lopta Č Čačak, 3 K Kant, 1 , 2 L Lopta, 2 Lj Ljubav, 1" ],
                    "The printed index does not list the terms with their pages: " + string.Join( " | ", PrintPageTexts( layout ) ) );
                Check( IndexLines( layout ) == "Cveće, vidi Lopta | Čačak 2:3 | Kant 0:1 1:2 1:2 | Lopta 1:2 | Ljubav 0:1" && pdf.GetPageLabels().SequenceEqual( [ "1", "2", "3" ] ),
                    "The layout model does not state the pages of the occurrences: " + IndexLines( layout ) );
                CheckPrintLinks( pdf, 2, [ .. layout.Index.SelectMany( line => line.Occurrences.DistinctBy( occurrence => occurrence.PageLabel ) ) ], "The pages of the printed index do not link to their occurrences" );
                Check( Regex.IsMatch( pdf.GetText( 2 ).Text, @"Kant, 1, 2\n" ), "The PDF text does not name Kant's pages: " + pdf.GetText( 2 ).Text );
                Check( FindingKinds( layout ) == "IndexEntryUnresolved IndexEntryDuplicated IndexEntryDuplicated"
                       && layout.Findings.Any( finding => finding.Message == ErrorText.Format( PrintText.PrintIndexLocatorUnresolved, "Kant", "druga.xhtml#nema" ) )
                       && layout.Findings.Any( finding => finding.Message == ErrorText.Format( PrintText.PrintIndexLocatorRepeated, "kant", "prva.xhtml#i1" ) )
                       && layout.Findings.Any( finding => finding.Message == ErrorText.Format( PrintText.PrintIndexEntryDuplicated, "Kant", 2 ) )
                       && layout.Contents.All( line => line.Label is not ( "1" or "2" or "3" ) ),
                    "The unresolved locator, the repeated locator or the duplicated entry was not reported: " + FindingKinds( layout ) );

                var roman = ( await PrintOnA6( book, PrintProfileStating( ( "printIndex", true ), ( "skipNumber", 1m ), ( "frontRoman", true ) ) ) ).Layout;
                Check( PrintPageTexts( roman )[ 2 ].EndsWith( "Č Čačak, 2 K Kant, i , 1 L Lopta, 1 Lj Ljubav, i", StringComparison.Ordinal ) && IndexLines( roman ).Contains( "Kant 0:i 1:1 1:1", StringComparison.Ordinal ),
                    "The printed index does not name the labels of a Roman front matter: " + PrintPageTexts( roman )[ 2 ] );

                var tagged = await PrintOnA6( book, PrintProfileStating( ( "printIndex", true ), ( "pdfTagged", true ), ( "debugStages", true ) ) );
                Check( Regex.IsMatch( tagged.Stages!.PreparedMarkup, "<section[^>]*epub:type=\"index\"[^>]*role=\"doc-index\"|<section[^>]*role=\"doc-index\"[^>]*epub:type=\"index\"" )
                       && PrintPdfInspection.Read( tagged.Pdf.AsSpan() ).Structure.Elements.GetValueOrDefault( "Index" ) == 1,
                    "The printed index section is not a doc-index, or the tagged PDF has no Index element" );

                var plain = ( await PrintOnA6( book, PrintProfileStating() ) ).Layout;
                Check( PrintPageTexts( plain )[ 2 ].EndsWith( "Indeks Kant 1 , 2 , 3 kant 1 , 2 Cveće, vidi Lopta", StringComparison.Ordinal ) && plain.Index.IsEmpty && plain.Findings.IsEmpty,
                    "A profile without the printed index changed the book's index: " + PrintPageTexts( plain )[ 2 ] );
                Check( output.Pdf.SequenceEqual( ( await PrintOnA6( book, PrintProfileStating( ( "printIndex", true ) ) ) ).Pdf ) && PrintLeftBook( book, before )
                       && PrintSettingsAreKnown( PrintIndex.SettingKeys ) && PrintSettingRegistry.Find( "printIndex" ) is { NotAppliedIssue: null },
                    "The printed index is not stable, changed the book, or is still marked as not applied" );
            } );

        // Issue #595 ("multilingual index"; "sorting per language with a culture-aware collation; Serbian Latin and
        // Cyrillic") with #460 ("multilingual index"): each script is ordered by the alphabet of its language, so Serbian
        // Latin puts c before č and ć, dž and đ after d, lj after l and nj after n, Serbian Cyrillic keeps its own order,
        // and the script of the index language comes first. A term in another script follows the language it states.
        // Issue #595 open point "letter group headings" (delegated by the owner, 2026-12-09): each term stands under the
        // first letter of its alphabet, Serbian Dž, Lj and Nj one letter each and Č, Ć, Đ letters of their own, while an
        // English index puts Č and Ć under C; a term without a letter has none, and the printed Cyrillic index shows them.
        await Test( "The printed index orders each script by the alphabet of its language, Serbian Latin and Cyrillic each by its own, with the index language's script first",
            async () =>
            {
                string[] terms = [ "Žaba", "Zebra", "Ljubav", "Lopta", "Njiva", "Nož", "Đak", "Džep", "Dunav", "Čačak", "Ćup", "Cveće", "Љубав", "Лопта", "Ђак", "Џеп", "Дунав", "Чачак", "Ана", "1984" ];
                var marked = string.Concat( terms.Select( ( term, number ) => $"<span id='t{number}' epub:type='index-term'>{term}</span> " ) ) + "<span id='g' lang='el' epub:type='index-term'>Λόγος</span>";
                const string latin = "1984 Cveće Čačak Ćup Dunav Džep Đak Lopta Ljubav Nož Njiva Zebra Žaba", cyrillic = "Ана Дунав Ђак Лопта Љубав Чачак Џеп";
                Check( Sorted( await IndexBook( marked, "sr-Latn" ) ) == $"{latin} {cyrillic} Λόγος", "A Serbian Latin index is not in the Serbian Latin order: " + Sorted( await IndexBook( marked, "sr-Latn" ) ) );
                Check( Sorted( await IndexBook( marked, "sr-Cyrl" ) ) == $"1984 {cyrillic} {latin[ 5 .. ]} Λόγος", "A Serbian Cyrillic index is not in the Serbian Cyrillic order: " + Sorted( await IndexBook( marked, "sr-Cyrl" ) ) );
                Check( Sorted( await IndexBook( marked, "en" ) ).StartsWith( "1984 Čačak Ćup Cveće Đak Dunav Džep Ljubav Lopta Njiva Nož", StringComparison.Ordinal ),
                    "An English index took the Serbian order: " + Sorted( await IndexBook( marked, "en" ) ) );
                Check( Letters( await IndexBook( marked, "sr-Latn" ) ) == "- C Č Ć D Dž Đ L Lj N Nj Z Ž А Д Ђ Л Љ Ч Џ Λ",
                    "A Serbian Latin index does not group its terms by the letters of its alphabets: " + Letters( await IndexBook( marked, "sr-Latn" ) ) );
                Check( Letters( await IndexBook( marked, "en" ) ).StartsWith( "- C D L N Z", StringComparison.Ordinal ),
                    "An English index does not put marked letters under their base letter: " + Letters( await IndexBook( marked, "en" ) ) );

                var printed = ( await PrintOnA6( await IndexBook( marked, "sr-Cyrl" ), PrintProfileStating( ( "printIndex", true ) ) ) ).Layout;
                Check( string.Join( " ", printed.Index.Select( line => line.Term ) ) == Sorted( await IndexBook( marked, "sr-Cyrl" ) ) && printed.Index.All( line => line.PageLabels.SequenceEqual( [ "1" ] ) )
                       && string.Join( " ", PrintPageTexts( printed ) ).Contains( "Indeks 1984, 1 А Ана, 1 Д Дунав, 1 Ђ Ђак, 1", StringComparison.Ordinal ),
                    "The printed Cyrillic index is not in its order or does not name its page: " + string.Join( " | ", PrintPageTexts( printed ) ) );
            } );

        // Issue #595 ("final paginated logical page labels, with stable iteration and convergence"; "diagnostics for
        // unresolved and duplicate entries") with #589's convergence: an index long enough to move every later term to
        // another page still names the labels of the final pages, without a finding, and prints the same bytes again; a
        // book without an index section gets the printed index behind its last document, and a book that marks no term
        // gets none, each with its finding. Issue #595 open points "heading for an index without a section of its own"
        // (owner decision 2026-12-09: the rule of the notes heading, footnoteTitle of #594), "doc-index role" and "PDF
        // outline": that index stands under indexTitle, default "Index" and none where it is empty, in a section with
        // epub:type="index" and role="doc-index", and its heading is an outline entry that leads to its page. Issue #689
        // ("localized headings"): the unstated heading is the output language's, so this sr-Latn book's index stands under
        // "Registar" where it stood under "Index"; the setting itself still reads its registry default.
        await Test( "A printed index that moves the pages of its terms still names their final labels, and a book without an index section or terms is reported",
            async () =>
            {
                var entries = string.Concat( Enumerable.Range( 1, 30 ).Select( number => $"<li epub:type='index-entry'><span epub:type='index-term'>Pojam {number:00}</span>"
                    + $" <a epub:type='index-locator' href='druga.xhtml#p{number}'>1</a></li>" ) );
                var later = string.Concat( Enumerable.Range( 1, 30 ).Select( number => $"<h2>Glava {number}</h2><p><span id='p{number}' epub:type='index-term'>Pojam {number:00}</span> u tekstu.</p>" ) );
                var front = await PrintContentsBook( null, $"<section epub:type='index'><h1>Indeks</h1><ul epub:type='index-entry-list'>{entries}</ul></section>", later );
                var moved = await PrintOnA6( front, PrintProfileStating( ( "printIndex", true ), ( "skipNumber", 2m ), ( "frontRoman", true ) ) );
                var text = string.Join( " ", PrintPageTexts( moved.Layout ) ) + " ";
                Check( moved.Layout.Index.Length == 30 && moved.Layout.Index.All( line => line.Occurrences is [ { PageIndex: { } page } occurrence ] && occurrence.PageLabel == moved.Layout.Pages[ page ].Running.Label
                           && occurrence.PageLabel.Length > 0 && text.Contains( $"{line.Term}, {occurrence.PageLabel} ", StringComparison.Ordinal ) ) && moved.Layout.Findings.IsEmpty,
                    "An index that moves its terms does not name their final labels: " + text );
                Check( moved.Pdf.SequenceEqual( ( await PrintOnA6( front, PrintProfileStating( ( "printIndex", true ), ( "skipNumber", 2m ), ( "frontRoman", true ) ) ) ).Pdf ),
                    "The labelled index did not print the same bytes again" );

                var sectionlessBook = await PrintContentsBook( null, "<h1>Glava</h1><p>A <span id='a' epub:type='index-term'>Zeta</span>.</p>" );
                var sectionlessOutput = await PrintOnA6( sectionlessBook, PrintProfileStating( ( "printIndex", true ), ( "debugStages", true ) ) );
                var sectionless = sectionlessOutput.Layout;
                Check( PrintPageTexts( sectionless ) is [ "Glava A Zeta.", "Registar Z Zeta, 1" ] && sectionless.Findings is [ { Kind: PrintFindingKind.IndexNotPlaced } finding ]
                       && finding.Message == PrintText.PrintIndexSectionMissing && PrintIndex.Read( BookSnapshot.Capture( sectionlessBook ), PrintProfileStating( ( "printIndex", true ) ) ).Title == "Index",
                    "A book without an index section did not get the printed index under its heading behind its last document: " + string.Join( " | ", PrintPageTexts( sectionless ) ) );
                Check( Regex.IsMatch( sectionlessOutput.Stages!.PreparedMarkup, "<section epub:type=\"index\" role=\"doc-index\"><h1>Registar</h1>" ),
                    "The index without a section of its own is not a doc-index section under its heading" );
                Check( string.Join( " | ",
                    PdfPageSource.Open( [ .. sectionlessOutput.Pdf ] ).GetOutline().Select( entry => $"{entry.Level} {entry.Title} {entry.PageIndex}" ) ) == "1 Glava 0 | 1 Registar 1",
                    "The PDF outline does not lead to the index without a section of its own" );
                var untitled = await PrintOnA6( sectionlessBook, PrintProfileStating( ( "printIndex", true ), ( "indexTitle", "" ) ) );
                var titled = ( await PrintOnA6( sectionlessBook, PrintProfileStating( ( "printIndex", true ), ( "indexTitle", " Registar " ) ) ) ).Layout;
                Check( PrintPageTexts( untitled.Layout ) is [ "Glava A Zeta.", "Z Zeta, 1" ] && PrintPageTexts( titled ) is [ _, "Registar Z Zeta, 1" ]
                       && PdfPageSource.Open( [ .. untitled.Pdf ] ).GetOutline().Select( entry => entry.Title ).SequenceEqual( [ "Glava" ] )
                       && PrintSettingsAreKnown( PrintIndex.SettingKeys ) && PrintSettingRegistry.Find( "indexTitle" ) is { Kind: PrintSettingKind.Text, NotAppliedIssue: null, HasHelp: true },
                    "An empty or stated index heading is not printed as the profile states it: " + string.Join( " | ", PrintPageTexts( untitled.Layout ) ) + " / " + string.Join( " | ", PrintPageTexts( titled ) ) );
                var unmarked = ( await PrintOnA6( await PrintContentsBook( null, "<p>Bez pojmova.</p>" ), PrintProfileStating( ( "printIndex", true ) ) ) ).Layout;
                Check( PrintPageTexts( unmarked ) is [ "Bez pojmova." ] && unmarked.Findings is [ { Kind: PrintFindingKind.IndexNotPlaced } empty ] && empty.Message == PrintText.PrintIndexHasNoTerms,
                    "A book without index terms was not reported, or printed an index" );
            } );
        return;

        static string IndexLines( PrintLayout layout ) => string.Join( " | ",
            layout.Index.Select( line => string.Join( " ", [ line.Term, .. line.Occurrences.Select( occurrence => $"{occurrence.PageIndex}:{occurrence.PageLabel}" ) ] ) ) );

        static string FindingKinds( PrintLayout layout ) => string.Join( " ", layout.Findings.Select( finding => finding.Kind ) );

        static Task<Book> IndexBook( string marked, string language ) =>
            PrintContentsBook( null, $"<p>{marked}</p><section lang='{language}' epub:type='index'><h2>Indeks</h2></section>" );

        static string Letters( Book source ) => string.Join( " ", Entries( source ).Select( entry => entry.Letter ?? "-" ).Distinct() );

        static string Sorted( Book source ) => string.Join( " ", Entries( source ).Select( entry => entry.Term ) );

        static ImmutableArray<PrintIndexEntry> Entries( Book source ) => PrintIndex.Read( BookSnapshot.Capture( source ), PrintProfileStating( ( "printIndex", true ) ) ).Entries;
    }
}
