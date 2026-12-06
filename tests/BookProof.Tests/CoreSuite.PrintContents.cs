using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// The contents of a print output (#458): entries from the book's navigation, its headings or XPath levels, the printed
// contents with the pages of the final layout, and the outline of the PDF, all without changing the book.
internal sealed partial class CoreSuite
{
    private async Task PrintContentsChecks()
    {
        const string nav = "<nav epub:type='toc'><h2>Sadržaj</h2><ol><li><a href='prva.xhtml'>Uvod</a><ol><li><a href='prva.xhtml#deo'>Prvi deo</a><ol><li><a href='prva.xhtml#tacka'>Tačka</a></li></ol></li></ol></li>"
            + "<li><span>Bez veze</span></li><li><a href='druga.xhtml'>Uvod</a></li><li><a href='treca.xhtml#kraj'>Трећа глава</a></li></ol></nav><nav epub:type='landmarks'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>";
        string[] bodies =
        [
            "<h1>Uvod</h1><p>Tekst uvoda.</p><h2 id='deo'>Prvi deo</h2><p>Tekst dela.</p><h4 id='tacka'>Tačka</h4><p>Tekst tačke.</p>",
            "<h1>Uvod</h1><p>Drugi uvod.</p><h3 class='pod'>Podnaslov</h3><p>Tekst.</p>",
            "<p>Pre naslova.</p><h1 id='kraj'>Трећа глава</h1><p>Kraj knjige.</p>"
        ];
        var book = await PrintContentsBook( nav, bodies ).ConfigureAwait( false );

        // Issue #458 ("Existing EPUB nav/NCX vs generated headings vs XPath levels, arbitrarily nested and distinct
        // duplicate labels"; "test duplicated titles, nested chapters"; mockup fields tocMode, tocLevel1-3): each source
        // gives its entries in reading order, nested at most one level at a time; two entries with one label stay two
        // entries with their own places; a navigation heading without a link and the other navigation lists give none.
        await Test( "The contents of a print come from the book's navigation, its headings or XPath levels, nested one level at a time, with equal labels kept as separate entries",
            () =>
            {
                Check( ListedEntries( Read( book ) ) == "1 Uvod > prva.xhtml# | 2 Prvi deo > prva.xhtml#deo | 3 Tačka > prva.xhtml#tacka | 1 Uvod > druga.xhtml# | 1 Трећа глава > treca.xhtml#kraj",
                    "The navigation document's contents were not read as nested entries: " + ListedEntries( Read( book ) ) );

                var headings = Read( book, ( "tocMode", "generate-from-headings" ) );
                Check( ListedEntries( headings ) == "1 Uvod > prva.xhtml#/html/body[1]/h1[1] | 2 Prvi deo > prva.xhtml#deo | 3 Tačka > prva.xhtml#tacka | 1 Uvod > druga.xhtml#/html/body[1]/h1[1]"
                    + " | 2 Podnaslov > druga.xhtml#/html/body[1]/h3[1] | 1 Трећа глава > treca.xhtml#kraj", "The headings were not listed by rank, a skipped rank one level deeper: " + ListedEntries( headings ) );

                var rules = Read( book, ( "tocMode", "force-xpath-rules" ), ( "tocLevel1", "//h:p[1]" ), ( "tocLevel2", "//*[@class='pod'] | //h:h2" ), ( "tocLevel3", "" ) );
                Check( ListedEntries( rules ) == "1 Tekst uvoda. > prva.xhtml#/html/body[1]/p[1] | 2 Prvi deo > prva.xhtml#deo | 1 Drugi uvod. > druga.xhtml#/html/body[1]/p[1] | 2 Podnaslov > druga.xhtml#/html/body[1]/h3[1]"
                    + " | 1 Pre naslova. > treca.xhtml#/html/body[1]/p[1]" && rules.Problems.IsEmpty, "The level expressions did not give their own levels: " + ListedEntries( rules ) );

                var settings = PrintContentsSettings.Read( PrintProfileStating() );
                Check( settings is { Source: PrintContentsSource.ExistingNavigation, Placement: PrintContentsPlacement.None, PdfOutline: true, ListsDetectedChapters: true, IsUsed: true }
                       && settings.LevelXPaths.SequenceEqual( [ "//h1", "//h2", "//h3" ] ) && PrintSettingsAreKnown( PrintContentsSettings.SettingKeys ),
                    "An unstated profile does not read the registry's contents defaults" );
                Check( Read( book, ( "pdfOutline", false ) ).Entries.IsEmpty && !Read( book, ( "pdfOutline", false ), ( "tocPlacement", "end" ) ).Entries.IsEmpty,
                    "Contents nothing shows were read, or printed contents without an outline were not" );
                return Task.CompletedTask;
            } ).ConfigureAwait( false );

        // Issue #458 ("exclude/filter, detected chapters"; mockup fields tocFilter, tocAutoChapters; chapterXpath of
        // #453): the filter leaves out the entries whose label it matches; a filter or level expression that cannot be
        // used is named and leaves the rest standing; a source without entries lists the detected chapters where allowed.
        await Test( "A contents filter leaves out matching entries, an unusable filter or level expression is reported, and a book without navigation lists its detected chapters",
            async () =>
            {
                Check( ListedEntries( Read( book, ( "tocFilter", "^Uvod$|глава" ) ) ) == "1 Prvi deo > prva.xhtml#deo | 2 Tačka > prva.xhtml#tacka", "The filter did not leave out the entries it matches and close the levels: "
                    + ListedEntries( Read( book, ( "tocFilter", "^Uvod$|глава" ) ) ) );

                var unusable = Read( book, ( "tocFilter", "(Uvod" ) );
                Check( unusable.Entries.Length == 5 && unusable.Problems.SequenceEqual( [ ErrorText.Format( ErrorText.PrintContentsFilterNotValid, "(Uvod" ) ] ), "An unusable filter was not reported, or left entries out" );

                var refused = Read( book, ( "tocMode", "force-xpath-rules" ), ( "tocLevel1", "//h1[" ), ( "tocLevel2", "//h2" ), ( "tocLevel3", "" ) );
                Check( ListedEntries( refused ) == "1 Prvi deo > prva.xhtml#deo" && refused.Problems.Length == 1, "A refused level expression was not reported, or stopped the other levels: " + ListedEntries( refused ) );

                var plain = await PrintContentsBook( null, bodies ).ConfigureAwait( false );
                Check( ListedEntries( Read( plain ) ) == "1 Uvod > prva.xhtml#/html/body[1]/h1[1] | 1 Prvi deo > prva.xhtml#deo | 1 Uvod > druga.xhtml#/html/body[1]/h1[1] | 1 Трећа глава > treca.xhtml#kraj",
                    "A book without navigation did not list its detected chapters at the first level: " + ListedEntries( Read( plain ) ) );
                Check( Read( plain, ( "tocAutoChapters", false ) ).Entries.IsEmpty && ListedEntries( Read( plain, ( "chapterXpath", "//h:h3" ) ) ) == "1 Podnaslov > druga.xhtml#/html/body[1]/h3[1]",
                    "Detected chapters were listed against the profile, or not by its chapter expression" );
            } ).ConfigureAwait( false );

        // Issue #458 ("Printable TOC beginning/end/none with actual final page labels and resolved anchors", "PDF outline
        // independent; no canonical nav changes"; "test ... valid PDF destinations"; mockup fields tocPlacement, tocTitle,
        // pdfOutline): the contents are printed before or behind the book or not at all, each entry with the page its
        // place has in the final layout; the PDF outline holds the same entries and pages with or without printed
        // contents, and none when switched off; the book and its navigation document keep every byte.
        await Test( "The contents are printed at the beginning, at the end or not at all with the final page of each entry, and the PDF outline holds the same entries whether or not they are printed",
            async () =>
            {
                var before = ResourceBytes( book );
                var none = await PrintOnA6( book, PrintProfileStating( ( "tocTitle", "Sadržaj" ) ) ).ConfigureAwait( false );
                const string chapters = "Uvod Tekst uvoda. Prvi deo Tekst dela. Tačka Tekst tačke. | Uvod Drugi uvod. Podnaslov Tekst. | Pre naslova. Трећа глава Kraj knjige.";
                Check( string.Join( " | ", PrintPageTexts( none.Layout ) ) == chapters && Lines( none.Layout ) == "1 Uvod 0 | 2 Prvi deo 0 | 3 Tačka 0 | 1 Uvod 1 | 1 Трећа глава 2" && Outline( none ) == Lines( none.Layout ),
                    "Without printed contents the pages or the outline are not the book's: " + Lines( none.Layout ) + " / " + Outline( none ) );

                var beginning = await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ) ) ).ConfigureAwait( false );
                Check( string.Join( " | ", PrintPageTexts( beginning.Layout ) ) == "Sadržaj Uvod 2 Prvi deo 2 Tačka 2 Uvod 3 Трећа глава 4 | " + chapters
                       && Lines( beginning.Layout ) == "1 Uvod 1 | 2 Prvi deo 1 | 3 Tačka 1 | 1 Uvod 2 | 1 Трећа глава 3" && Outline( beginning ) == Lines( beginning.Layout ),
                    "Contents at the beginning do not name the pages of the final layout: " + string.Join( " | ", PrintPageTexts( beginning.Layout ) ) );

                var end = await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "end" ), ( "tocTitle", "" ), ( "pdfOutline", false ) ) ).ConfigureAwait( false );
                Check( string.Join( " | ", PrintPageTexts( end.Layout ) ) == chapters + " | Uvod 1 Prvi deo 1 Tačka 1 Uvod 2 Трећа глава 3" && Outline( end ).Length == 0 && Lines( end.Layout ) == Lines( none.Layout ),
                    "Contents at the end without a title or an outline are not as stated: " + string.Join( " | ", PrintPageTexts( end.Layout ) ) + " / " + Outline( end ) );

                var deo = none.Layout.Contents[ 1 ];
                var heading = none.Layout.Pages[ 0 ].TextRuns.First( run => run.Text.Trim() == "Prvi deo" );
                Check( deo.PageIndex == 0 && Math.Abs( deo.TopPoints - heading.Bounds.Top ) < PrintMeasureTolerance && heading.Source is { Path: "OEBPS/prva.xhtml", ElementId: "deo" },
                    "An entry does not lead to the line of its heading" );
                Check( beginning.Pdf.SequenceEqual( ( await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ) ) ).ConfigureAwait( false ) ).Pdf ) && beginning.Layout.Findings.IsEmpty,
                    "The same contents did not give the same PDF, or were reported as a problem" );
                Check( PrintLeftBook( book, before ), "Printing contents changed the book or its navigation document" );
            } ).ConfigureAwait( false );

        // Issue #458 ("iterate pagination safely"; "test ... TOC changing page count, missing links"): contents long
        // enough to need two pages move every chapter two pages on, and each printed number is still the page its
        // chapter has in the final layout; an entry whose place the book does not have is listed without a page, left
        // out of the outline and reported.
        await Test( "Printed contents that span several pages still name the final page of each entry, and an entry that leads nowhere is listed without a page and reported",
            async () =>
            {
                var many = string.Concat( Enumerable.Range( 1, 40 ).Select( number => $"<h2 id='g{number}'>Glava {number}</h2><p>Tekst {number}.</p>" ) );
                var missing = "<nav epub:type='toc'><ol>" + string.Concat( Enumerable.Range( 1, 40 ).Select( number => $"<li><a href='prva.xhtml#g{number}'>Glava {number}</a></li>" ) )
                                                          + "<li><a href='prva.xhtml#nema'>Izgubljena</a></li><li><a href='nema.xhtml'>Bez dokumenta</a></li></ol></nav>";
                var longBook = await PrintContentsBook( missing, many ).ConfigureAwait( false );
                var output = await PrintOnA6( longBook, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ) ) ).ConfigureAwait( false );
                var layout = output.Layout;
                var first = layout.Contents[ 0 ].PageIndex ?? - 1;
                Check( first >= 2 && PrintPageTexts( layout )[ first ].StartsWith( "Glava 1 Tekst 1.", StringComparison.Ordinal ), $"The contents do not take the pages before the first chapter: it starts on page index {first}" );

                var printed = string.Join( " ", PrintPageTexts( layout ).Take( first ) );
                foreach ( var line in layout.Contents.Take( 40 ) )
                {
                    var page = line.PageIndex ?? - 1;
                    Check( page >= first && ( PrintPageTexts( layout )[ page ] + " " ).Contains( line.Label + " ", StringComparison.Ordinal ) && ( printed + " " ).Contains( $"{line.Label} {page + 1} ", StringComparison.Ordinal ),
                        $"The printed page of {line.Label} is not the page it has in the final layout ({page + 1}): {printed}" );
                }

                Check( layout.Contents is [ .., { Label: "Izgubljena", PageIndex: null }, { Label: "Bez dokumenta", PageIndex: null } ] && printed.EndsWith( "Izgubljena Bez dokumenta", StringComparison.Ordinal )
                    && !Outline( output ).Contains( "Izgubljena", StringComparison.Ordinal ) && Outline( output ).Split( " | " ).Length == 40,
                    "Entries that lead nowhere were not listed without a page and left out of the outline: " + printed );
                Check( layout.Findings.Select( finding => ( finding.Kind, finding.Message ) ).SequenceEqual( [
                    ( PrintFindingKind.ContentsEntryLeadsNowhere, ErrorText.Format( ErrorText.PrintContentsEntryLeadsNowhere, "Izgubljena" ) ),
                    ( PrintFindingKind.ContentsEntryLeadsNowhere, ErrorText.Format( ErrorText.PrintContentsEntryLeadsNowhere, "Bez dokumenta" ) ) ] ),
                    "The entries that lead nowhere were not the findings of the layout: " + string.Join( "; ", layout.Findings.Select( finding => finding.Message ) ) );
            } ).ConfigureAwait( false );
        return;

        static string ListedEntries( PrintContents contents ) => string.Join( " | ",
            contents.Entries.Select( entry => $"{entry.Level} {entry.Label} > {entry.Path[ "OEBPS/".Length .. ]}#{entry.Fragment}" ) );

        static PrintContents Read( Book source, params ( string Key, object Value )[] settings ) =>
            PrintContents.Read( BookSnapshot.Capture( source ), PrintContentsSettings.Read( PrintProfileStating( settings ) ) );

        static string Lines( PrintLayout layout ) => string.Join( " | ", layout.Contents.Select( line => $"{line.Level} {line.Label} {line.PageIndex}" ) );

        static string Outline( PrintOutput output ) => string.Join( " | ",
            PdfPageSource.Open( [ .. output.Pdf ] ).GetOutline().Select( entry => $"{entry.Level} {entry.Title} {entry.PageIndex}" ) );
    }

    /// <summary>An EPUB whose spine holds one document for each body, <c>prva</c>, <c>druga</c>, <c>treca</c> and so on by position, and a navigation document with the given body outside the spine.</summary>
    private static async Task<Book> PrintContentsBook( string? navigation, params string[] bodies )
    {
        string[] names = [ "prva", "druga", "treca", "cetvrta", "peta" ];

        var used = names.Take( bodies.Length ).ToArray();
        var package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0' unique-identifier='id'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'>" + PrintMatterMetadata + "</metadata><manifest>"
            + string.Concat( used.Select( name => $"<item id='{name}' href='{name}.xhtml' media-type='application/xhtml+xml'/>" ) )
            + ( navigation is null ? "" : "<item id='nav' href='nav.xhtml' media-type='application/xhtml+xml' properties='nav'/>" )
            + "</manifest><spine>" + string.Concat( used.Select( name => $"<itemref idref='{name}'/>" ) ) + "</spine></package>";
        var files = used.Select( ( name, index ) => ( Path: $"OEBPS/{name}.xhtml", Text: Document( bodies[ index ] ) ) ).ToDictionary( file => file.Path, file => file.Text );
        files[ "OEBPS/content.opf" ] = package;
        if ( navigation is not null )
        {
            files[ "OEBPS/nav.xhtml" ] = Document( navigation );
        }

        return await Book.LoadBytesAsync( "knjiga.epub", await EpubBytes( "OEBPS/content.opf", files ).ConfigureAwait( false ) ).ConfigureAwait( false );

        static string Document( string body ) => "<?xml version='1.0' encoding='utf-8'?><html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Knjiga</title></head><body>" + body + "</body></html>";
    }
}
