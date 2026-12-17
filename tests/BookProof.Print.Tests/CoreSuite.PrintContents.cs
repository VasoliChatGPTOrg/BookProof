using System.Text.RegularExpressions;
using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The contents of a print output (#458): entries from the book's navigation, its headings or XPath levels, the printed
// contents with the pages of the final layout, and the outline of the PDF, all without changing the book.
public sealed partial class CoreSuite
{
    // Issue #458 ("Existing EPUB nav/NCX vs generated headings vs XPath levels, arbitrarily nested and distinct
    // duplicate labels"; "test duplicated titles, nested chapters"; mockup fields tocMode, tocLevel1-3): each source
    // gives its entries in reading order, nested at most one level at a time; two entries with one label stay two
    // entries with their own places; a navigation heading without a link and the other navigation lists give none.
    [ Fact( DisplayName = "The contents of a print come from the book's navigation, its headings or XPath levels, nested one level at a time, with equal labels kept as separate entries" ) ]
    public async Task ContentsPage()
    {
        const string nav = "<nav epub:type='toc'><h2>Sadržaj</h2><ol><li><a href='prva.xhtml'>Uvod</a><ol><li><a href='prva.xhtml#deo'>Prvi deo</a><ol><li><a href='prva.xhtml#tacka'>Tačka</a></li></ol></li></ol></li>" + "<li><span>Bez veze</span></li><li><a href='druga.xhtml'>Uvod</a></li><li><a href='treca.xhtml#kraj'>Трећа глава</a></li></ol></nav><nav epub:type='landmarks'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>";
        string[] bodies = [ "<h1>Uvod</h1><p>Tekst uvoda.</p><h2 id='deo'>Prvi deo</h2><p>Tekst dela.</p><h4 id='tacka'>Tačka</h4><p>Tekst tačke.</p>", "<h1>Uvod</h1><p>Drugi uvod.</p><h3 class='pod'>Podnaslov</h3><p>Tekst.</p>", "<p>Pre naslova.</p><h1 id='kraj'>Трећа глава</h1><p>Kraj knjige.</p>" ];
        var book = await PrintContentsBook( nav, bodies );
        Assert.True( ListedEntries( Read( book ) ) == "1 Uvod > prva.xhtml# | 2 Prvi deo > prva.xhtml#deo | 3 Tačka > prva.xhtml#tacka | 1 Uvod > druga.xhtml# | 1 Трећа глава > treca.xhtml#kraj", "The navigation document's contents were not read as nested entries: " + ListedEntries( Read( book ) ) );
        var headings = Read( book, ( "tocMode", "generate-from-headings" ) );
        Assert.True( ListedEntries( headings ) == "1 Uvod > prva.xhtml#/html/body[1]/h1[1] | 2 Prvi deo > prva.xhtml#deo | 3 Tačka > prva.xhtml#tacka | 1 Uvod > druga.xhtml#/html/body[1]/h1[1]" + " | 2 Podnaslov > druga.xhtml#/html/body[1]/h3[1] | 1 Трећа глава > treca.xhtml#kraj", "The headings were not listed by rank, a skipped rank one level deeper: " + ListedEntries( headings ) );
        var rules = Read( book, ( "tocMode", "force-xpath-rules" ), ( "tocLevel1", "//h:p[1]" ), ( "tocLevel2", "//*[@class='pod'] | //h:h2" ), ( "tocLevel3", "" ) );
        Assert.True( ListedEntries( rules ) == "1 Tekst uvoda. > prva.xhtml#/html/body[1]/p[1] | 2 Prvi deo > prva.xhtml#deo | 1 Drugi uvod. > druga.xhtml#/html/body[1]/p[1] | 2 Podnaslov > druga.xhtml#/html/body[1]/h3[1]" + " | 1 Pre naslova. > treca.xhtml#/html/body[1]/p[1]"
            && rules.Problems.IsEmpty, "The level expressions did not give their own levels: " + ListedEntries( rules ) );
        var settings = PrintContentsSettings.Read( PrintProfileStating() );
        Assert.True( settings is { Source: PrintContentsSource.ExistingNavigation, Placement: PrintContentsPlacement.None, PdfOutline: true, ListsDetectedChapters: true, IsUsed: true }
            && settings.LevelXPaths.SequenceEqual( [ "//h1", "//h2", "//h3" ] )
            && PrintSettingsAreKnown( PrintContentsSettings.SettingKeys ),
            "An unstated profile does not read the registry's contents defaults" );
        Assert.True( Read( book, ( "pdfOutline", false ) ).Entries.IsEmpty
            && !Read( book, ( "pdfOutline", false ), ( "tocPlacement", "end" ) ).Entries.IsEmpty, "Contents nothing shows were read, or printed contents without an outline were not" );
    }

    // Issue #458 ("exclude/filter, detected chapters"; mockup fields tocFilter, tocAutoChapters; chapterXpath of
    // #453): the filter leaves out the entries whose label it matches; a filter or level expression that cannot be
    // used is named and leaves the rest standing; a source without entries lists the detected chapters where allowed.
    [ Fact( DisplayName = "A contents filter leaves out matching entries, an unusable filter or level expression is reported, and a book without navigation lists its detected chapters" ) ]
    public async Task ContentsFilter()
    {
        const string nav = "<nav epub:type='toc'><h2>Sadržaj</h2><ol><li><a href='prva.xhtml'>Uvod</a><ol><li><a href='prva.xhtml#deo'>Prvi deo</a><ol><li><a href='prva.xhtml#tacka'>Tačka</a></li></ol></li></ol></li>" + "<li><span>Bez veze</span></li><li><a href='druga.xhtml'>Uvod</a></li><li><a href='treca.xhtml#kraj'>Трећа глава</a></li></ol></nav><nav epub:type='landmarks'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>";
        string[] bodies = [ "<h1>Uvod</h1><p>Tekst uvoda.</p><h2 id='deo'>Prvi deo</h2><p>Tekst dela.</p><h4 id='tacka'>Tačka</h4><p>Tekst tačke.</p>", "<h1>Uvod</h1><p>Drugi uvod.</p><h3 class='pod'>Podnaslov</h3><p>Tekst.</p>", "<p>Pre naslova.</p><h1 id='kraj'>Трећа глава</h1><p>Kraj knjige.</p>" ];
        var book = await PrintContentsBook( nav, bodies );
        Assert.True( ListedEntries( Read( book, ( "tocFilter", "^Uvod$|глава" ) ) ) == "1 Prvi deo > prva.xhtml#deo | 2 Tačka > prva.xhtml#tacka", "The filter did not leave out the entries it matches and close the levels: " + ListedEntries( Read( book, ( "tocFilter", "^Uvod$|глава" ) ) ) );
        var unusable = Read( book, ( "tocFilter", "(Uvod" ) );
        Assert.True( unusable.Entries.Length == 5
            && unusable.Problems.SequenceEqual( [ ErrorText.Format( PrintText.PrintContentsFilterNotValid, "(Uvod" ) ] ), "An unusable filter was not reported, or left entries out" );
        var refused = Read( book, ( "tocMode", "force-xpath-rules" ), ( "tocLevel1", "//h1[" ), ( "tocLevel2", "//h2" ), ( "tocLevel3", "" ) );
        Assert.True( ListedEntries( refused ) == "1 Prvi deo > prva.xhtml#deo"
            && refused.Problems.Length == 1, "A refused level expression was not reported, or stopped the other levels: " + ListedEntries( refused ) );
        var plain = await PrintContentsBook( null, bodies );
        Assert.True( ListedEntries( Read( plain ) ) == "1 Uvod > prva.xhtml#/html/body[1]/h1[1] | 1 Prvi deo > prva.xhtml#deo | 1 Uvod > druga.xhtml#/html/body[1]/h1[1] | 1 Трећа глава > treca.xhtml#kraj", "A book without navigation did not list its detected chapters at the first level: " + ListedEntries( Read( plain ) ) );
        Assert.True( Read( plain, ( "tocAutoChapters", false ) ).Entries.IsEmpty
            && ListedEntries( Read( plain, ( "chapterXpath", "//h:h3" ) ) ) == "1 Podnaslov > druga.xhtml#/html/body[1]/h3[1]", "Detected chapters were listed against the profile, or not by its chapter expression" );
    }

    // Issue #458 ("Printable TOC beginning/end/none with actual final page labels and resolved anchors", "PDF outline
    // independent; no canonical nav changes"; "test ... valid PDF destinations"; mockup fields tocPlacement, tocTitle,
    // pdfOutline): the contents are printed before or behind the book or not at all, each entry with the page its
    // place has in the final layout; the PDF outline holds the same entries and pages with or without printed
    // contents, and none when switched off; the book and its navigation document keep every byte.
    [ Fact( DisplayName = "The contents are printed at the beginning, at the end or not at all with the final page of each entry, and the PDF outline holds the same entries whether or not they are printed" ) ]
    public async Task ContentsPlacement()
    {
        const string nav = "<nav epub:type='toc'><h2>Sadržaj</h2><ol><li><a href='prva.xhtml'>Uvod</a><ol><li><a href='prva.xhtml#deo'>Prvi deo</a><ol><li><a href='prva.xhtml#tacka'>Tačka</a></li></ol></li></ol></li>" + "<li><span>Bez veze</span></li><li><a href='druga.xhtml'>Uvod</a></li><li><a href='treca.xhtml#kraj'>Трећа глава</a></li></ol></nav><nav epub:type='landmarks'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>";
        string[] bodies = [ "<h1>Uvod</h1><p>Tekst uvoda.</p><h2 id='deo'>Prvi deo</h2><p>Tekst dela.</p><h4 id='tacka'>Tačka</h4><p>Tekst tačke.</p>", "<h1>Uvod</h1><p>Drugi uvod.</p><h3 class='pod'>Podnaslov</h3><p>Tekst.</p>", "<p>Pre naslova.</p><h1 id='kraj'>Трећа глава</h1><p>Kraj knjige.</p>" ];
        var book = await PrintContentsBook( nav, bodies );
        var before = ResourceBytes( book );
        var none = await PrintOnA6( book, PrintProfileStating( ( "tocTitle", "Sadržaj" ) ) );
        const string chapters = "Uvod Tekst uvoda. Prvi deo Tekst dela. Tačka Tekst tačke. | Uvod Drugi uvod. Podnaslov Tekst. | Pre naslova. Трећа глава Kraj knjige.";
        Assert.True( string.Join( " | ", PrintPageTexts( none.Layout ) ) == chapters
            && Lines( none.Layout ) == "1 Uvod 0 | 2 Prvi deo 0 | 3 Tačka 0 | 1 Uvod 1 | 1 Трећа глава 2"
            && Outline( none ) == Lines( none.Layout ),
            "Without printed contents the pages or the outline are not the book's: " + Lines( none.Layout ) + " / " + Outline( none ) );
        var beginning = await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ) ) );
        Assert.True( string.Join( " | ", PrintPageTexts( beginning.Layout ) ) == "Sadržaj Uvod 2 Prvi deo 2 Tačka 2 Uvod 3 Трећа глава 4 | " + chapters
            && Lines( beginning.Layout ) == "1 Uvod 1 | 2 Prvi deo 1 | 3 Tačka 1 | 1 Uvod 2 | 1 Трећа глава 3"
            && Outline( beginning ) == Lines( beginning.Layout ),
            "Contents at the beginning do not name the pages of the final layout: " + string.Join( " | ", PrintPageTexts( beginning.Layout ) ) );
        var end = await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "end" ), ( "tocTitle", "" ), ( "pdfOutline", false ) ) );
        Assert.True( string.Join( " | ", PrintPageTexts( end.Layout ) ) == chapters + " | Uvod 1 Prvi deo 1 Tačka 1 Uvod 2 Трећа глава 3"
            && Outline( end ).Length == 0
            && Lines( end.Layout ) == Lines( none.Layout ),
            "Contents at the end without a title or an outline are not as stated: " + string.Join( " | ", PrintPageTexts( end.Layout ) ) + " / " + Outline( end ) );
        var deo = none.Layout.Contents[ 1 ];
        var heading = none.Layout.Pages[ 0 ].TextRuns.First( run => run.Text.Trim() == "Prvi deo" );
        Assert.True( deo.PageIndex == 0
            && Math.Abs( deo.TopPoints - heading.Bounds.Top ) < PrintMeasureTolerance
            && heading.Source is { Path: "OEBPS/prva.xhtml", ElementId: "deo" }, "An entry does not lead to the line of its heading" );
        Assert.True( beginning.Pdf.SequenceEqual( ( await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ) ) ) ).Pdf )
            && beginning.Layout.Findings.IsEmpty,
            "The same contents did not give the same PDF, or were reported as a problem" );
        Assert.True( PrintLeftBook( book, before ), "Printing contents changed the book or its navigation document" );
    }

    // Issue #458 ("iterate pagination safely"; "test ... TOC changing page count, missing links"): contents long
    // enough to need two pages move every chapter two pages on, and each printed number is still the page its
    // chapter has in the final layout; an entry whose place the book does not have is listed without a page, left
    // out of the outline and reported.
    [ Fact( DisplayName = "Printed contents that span several pages still name the final page of each entry, and an entry that leads nowhere is listed without a page and reported" ) ]
    public async Task LongContents()
    {
        var many = string.Concat( Enumerable.Range( 1, 40 ).Select( number => $"<h2 id='g{number}'>Glava {number}</h2><p>Tekst {number}.</p>" ) );
        var missing = "<nav epub:type='toc'><ol>" + string.Concat( Enumerable.Range( 1, 40 ).Select( number => $"<li><a href='prva.xhtml#g{number}'>Glava {number}</a></li>" ) ) + "<li><a href='prva.xhtml#nema'>Izgubljena</a></li><li><a href='nema.xhtml'>Bez dokumenta</a></li></ol></nav>";
        var longBook = await PrintContentsBook( missing, many );
        var output = await PrintOnA6( longBook, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ) ) );
        var layout = output.Layout;
        var first = layout.Contents[ 0 ].PageIndex ?? - 1;
        Assert.True( first >= 2
            && PrintPageTexts( layout )[ first ].StartsWith( "Glava 1 Tekst 1.", StringComparison.Ordinal ), $"The contents do not take the pages before the first chapter: it starts on page index {first}" );
        var printed = string.Join( " ", PrintPageTexts( layout ).Take( first ) );
        foreach ( var line in layout.Contents.Take( 40 ) )
        {
            var page = line.PageIndex ?? - 1;
            Assert.True( page >= first
                && ( PrintPageTexts( layout )[ page ] + " " ).Contains( line.Label + " ", StringComparison.Ordinal )
                && ( printed + " " ).Contains( $"{line.Label} {page + 1} ", StringComparison.Ordinal ),
                $"The printed page of {line.Label} is not the page it has in the final layout ({page + 1}): {printed}" );
        }

        Assert.True( layout.Contents is [ .., { Label: "Izgubljena", PageIndex: null }, { Label: "Bez dokumenta", PageIndex: null } ]
            && printed.EndsWith( "Izgubljena Bez dokumenta", StringComparison.Ordinal )
            && !Outline( output ).Contains( "Izgubljena", StringComparison.Ordinal )
            && Outline( output ).Split( " | " ).Length == 40,
            "Entries that lead nowhere were not listed without a page and left out of the outline: " + printed );
        Assert.True( layout.Findings.Select( finding => ( finding.Kind, finding.Message ) ).SequenceEqual( [ ( PrintFindingKind.ContentsEntryLeadsNowhere, ErrorText.Format( PrintText.PrintContentsEntryLeadsNowhere, "Izgubljena" ) ), ( PrintFindingKind.ContentsEntryLeadsNowhere, ErrorText.Format( PrintText.PrintContentsEntryLeadsNowhere, "Bez dokumenta" ) ) ] ),
            "The entries that lead nowhere were not the findings of the layout: " + string.Join( "; ", layout.Findings.Select( finding => finding.Message ) ) );
    }

    // Issue #589 ("EPUB2 NCX source"; "Preserve distinct repeated titles and resolved anchors, canonical nav
    // untouched"): an EPUB 2 book lists the navigation points of its NCX, nested as the NCX nests them, with labels
    // as their text reads and equal labels kept apart; a point without a label or with a target outside the book gives
    // no entry while its children still do; a navigation document with entries wins over the NCX, one without them
    // leaves the NCX to give them, and an NCX that cannot be read gives none, so the detected chapters stand in.
    [ Fact( DisplayName = "The contents of an EPUB 2 book come from its NCX, nested and with equal labels kept apart, unless a navigation document with entries gives them" ) ]
    public async Task EpubContents()
    {
        const string nav = "<nav epub:type='toc'><h2>Sadržaj</h2><ol><li><a href='prva.xhtml'>Uvod</a><ol><li><a href='prva.xhtml#deo'>Prvi deo</a><ol><li><a href='prva.xhtml#tacka'>Tačka</a></li></ol></li></ol></li>" + "<li><span>Bez veze</span></li><li><a href='druga.xhtml'>Uvod</a></li><li><a href='treca.xhtml#kraj'>Трећа глава</a></li></ol></nav><nav epub:type='landmarks'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>";
        string[] bodies = [ "<h1>Uvod</h1><p>Tekst uvoda.</p><h2 id='deo'>Prvi deo</h2><p>Tekst dela.</p><h4 id='tacka'>Tačka</h4><p>Tekst tačke.</p>", "<h1>Uvod</h1><p>Drugi uvod.</p><h3 class='pod'>Podnaslov</h3><p>Tekst.</p>", "<p>Pre naslova.</p><h1 id='kraj'>Трећа глава</h1><p>Kraj knjige.</p>" ];
        var book = await PrintContentsBook( nav, bodies );
        const string ncx = "<?xml version='1.0' encoding='utf-8'?><!DOCTYPE ncx PUBLIC '-//NISO//DTD ncx 2005-1//EN' 'http://www.daisy.org/z3986/2005/ncx-2005-1.dtd'>" + "<ncx xmlns='http://www.daisy.org/z3986/2005/ncx/' version='2005-1'><head/><docTitle><text>Knjiga</text></docTitle><navMap>" + "<navPoint id='n1' playOrder='1'><navLabel><text>Uvod</text></navLabel><content src='prva.xhtml'/>" + "<navPoint id='n2' playOrder='2'><navLabel><text>  Prvi\n   deo </text></navLabel><content src='prva.xhtml#deo'/>" + "<navPoint id='n3' playOrder='3'><navLabel><text>Tačka</text></navLabel><content src='prva.xhtml#tacka'/></navPoint></navPoint></navPoint>" + "<navPoint id='n4' playOrder='4'><navLabel><text></text></navLabel><content src='druga.xhtml'/>" + "<navPoint id='n5' playOrder='5'><navLabel><text>Unutra</text></navLabel><content src='druga.xhtml'/></navPoint></navPoint>" + "<navPoint id='n6' playOrder='6'><navLabel><text>Spolja</text></navLabel><content src='https://example.com/knjiga'/></navPoint>" + "<navPoint id='n7' playOrder='7'><navLabel><text>Uvod</text></navLabel><content src='treca.xhtml#kraj'/></navPoint></navMap></ncx>";
        var epub2 = await PrintNcxBook( ncx, null, bodies );
        var listed = ListedEntries( Read( epub2 ) );
        Assert.True( listed == "1 Uvod > prva.xhtml# | 2 Prvi deo > prva.xhtml#deo | 3 Tačka > prva.xhtml#tacka | 2 Unutra > druga.xhtml# | 1 Uvod > treca.xhtml#kraj", "The NCX was not read as nested entries with equal labels kept apart: " + listed );
        Assert.True( ListedEntries( Read( await PrintNcxBook( ncx, nav, bodies ) ) ) == ListedEntries( Read( book ) )
            && ListedEntries( Read( await PrintNcxBook( ncx, "<nav epub:type='landmarks'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>", bodies ) ) ) == listed,
            "A navigation document with entries did not win over the NCX, or one without them did not leave the NCX to give them" );
        Assert.True( ListedEntries( Read( await PrintNcxBook( "<ncx><navMap>", null, bodies ) ) ) == ListedEntries( Read( await PrintContentsBook( null, bodies ) ) ), "An NCX that cannot be read did not leave the detected chapters to stand in" );
        var before = ResourceBytes( epub2 );
        var printed = await PrintOnA6( epub2, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ) ) );
        Assert.True( PrintPageTexts( printed.Layout )[ 0 ] == "Sadržaj Uvod 2 Prvi deo 2 Tačka 2 Unutra 3 Uvod 4"
            && printed.Layout.Findings.IsEmpty
            && PrintLeftBook( epub2, before ), "The contents printed from the NCX do not name their final pages, or printing changed the book or its NCX: " + PrintPageTexts( printed.Layout )[ 0 ] );
    }

    // Issue #589 ("bounded fallback links (tocMaxLinks/tocThreshold)", "tocDuplicate policy"; mockup fields
    // tocMaxLinks, tocThreshold, tocDuplicate): generated entries fewer than the threshold are followed by the links
    // of the documents in reading order, at most the stated count; a link to a place already listed, a note
    // reference, a web link, a link without text and one that leaves the reading order give none; a link whose label
    // is listed is added only when equal labels for distinct places are allowed; the book's own navigation never gets
    // links, and the filter applies to them as to any entry.
    [ Fact( DisplayName = "Generated contents below the threshold are followed by a bounded number of the documents' links, with equal labels only where the profile allows them" ) ]
    public async Task GeneratedContentsNavigation()
    {
        string[] linked = [ "<h1 id='p'>Početak</h1><p>Vidi <a href='druga.xhtml#d'>Drugo poglavlje</a>, <a href='#p'>Početak</a>, <a href='treca.xhtml'>Kraj</a>, <a href='druga.xhtml#e'>Kraj</a>" + "<a epub:type='noteref' href='druga.xhtml#n1'>1</a>, <a href='https://example.com/'>Veb</a>, <a href='druga.xhtml#d'>Isto mesto</a>, <a href='nav.xhtml'>Navigacija</a>, <a href='#p'> </a>.</p>", "<h2 id='d'>Drugo poglavlje</h2><p id='e'>Tekst.</p><aside epub:type='footnote' id='n1'><p>Napomena.</p></aside>", "<p>Kraj.</p>" ];
        var source = await PrintContentsBook( "<nav epub:type='toc'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>", linked );
        const string generated = "1 Početak > prva.xhtml#p | 2 Drugo poglavlje > druga.xhtml#d";
        var headings = ( "tocMode", ( object ) "generate-from-headings" );
        Assert.True( ListedEntries( Read( source, headings ) ) == generated + " | 1 Kraj > treca.xhtml#", "The links of the documents were not added below the threshold as stated: " + ListedEntries( Read( source, headings ) ) );
        Assert.True( ListedEntries( Read( source, headings, ( "tocDuplicate", true ) ) ) == generated + " | 1 Kraj > treca.xhtml# | 1 Kraj > druga.xhtml#e"
            && ListedEntries( Read( source, headings, ( "tocDuplicate", true ), ( "tocMaxLinks", 1m ) ) ) == generated + " | 1 Kraj > treca.xhtml#",
            "Equal labels for distinct places were not added where allowed, or more links than the limit were: " + ListedEntries( Read( source, headings, ( "tocDuplicate", true ) ) ) );
        Assert.True( ListedEntries( Read( source, headings, ( "tocThreshold", 2m ) ) ) == generated
            && ListedEntries( Read( source, headings, ( "tocMaxLinks", 0m ) ) ) == generated
            && ListedEntries( Read( source, headings, ( "tocFilter", "^Kraj$" ) ) ) == generated,
            "Links were added at the threshold, with no links allowed, or past the filter" );
        Assert.True( ListedEntries( Read( source, ( "tocThreshold", 100m ) ) ) == "1 Početak > prva.xhtml#", "The book's own navigation got links added: " + ListedEntries( Read( source, ( "tocThreshold", 100m ) ) ) );
    }

    // Issue #589 ("actual final logical page labels, not physical page numbers for nondefault numbering", "leader
    // dots", "Verify internal clickable destinations with #461 link implementation, pagination convergence"): with
    // Roman front matter the printed contents name each entry by the label of its final page, behind leader dots, and
    // each line is a link to the page and place its entry leads to; the layout model, the PDF page labels and the
    // links state the same pages. Contents long enough to move every chapter still name the labels of the final pages.
    // Issue #595 moved the unchanged link assertion into CheckPrintLinks, which the printed index check shares.
    [ Fact( DisplayName = "Printed contents name the final page labels of a Roman-numbered front matter behind leader dots, and each line links to its entry's page" ) ]
    public async Task NamedContents()
    {
        const string nav = "<nav epub:type='toc'><h2>Sadržaj</h2><ol><li><a href='prva.xhtml'>Uvod</a><ol><li><a href='prva.xhtml#deo'>Prvi deo</a><ol><li><a href='prva.xhtml#tacka'>Tačka</a></li></ol></li></ol></li>" + "<li><span>Bez veze</span></li><li><a href='druga.xhtml'>Uvod</a></li><li><a href='treca.xhtml#kraj'>Трећа глава</a></li></ol></nav><nav epub:type='landmarks'><ol><li><a href='prva.xhtml'>Početak</a></li></ol></nav>";
        string[] bodies = [ "<h1>Uvod</h1><p>Tekst uvoda.</p><h2 id='deo'>Prvi deo</h2><p>Tekst dela.</p><h4 id='tacka'>Tačka</h4><p>Tekst tačke.</p>", "<h1>Uvod</h1><p>Drugi uvod.</p><h3 class='pod'>Podnaslov</h3><p>Tekst.</p>", "<p>Pre naslova.</p><h1 id='kraj'>Трећа глава</h1><p>Kraj knjige.</p>" ];
        var book = await PrintContentsBook( nav, bodies );
        var before = ResourceBytes( book );
        var ( layout, pdfBytes ) = await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "tocTitle", "Sadržaj" ), ( "skipNumber", 1m ), ( "frontRoman", true ) ) );
        var pdf = PdfPageSource.Open( [ .. pdfBytes ] );
        Assert.True( PrintPageTexts( layout )[ 0 ] == "Sadržaj Uvod 1 Prvi deo 1 Tačka 1 Uvod 2 Трећа глава 3"
            && Labelled( layout ) == "1 1 | 1 1 | 1 1 | 2 2 | 3 3"
            && pdf.GetPageLabels().SequenceEqual( [ "i", "1", "2", "3" ] ),
            "The printed contents do not name the final page labels: " + PrintPageTexts( layout )[ 0 ] + " / " + Labelled( layout ) );
        Assert.True( Regex.IsMatch( pdf.GetText( 0 ).Text, @"Uvod\.{5,} ?1\n" ), "The printed contents have no leader dots between an entry and its page: " + pdf.GetText( 0 ).Text );
        CheckPrintLinks( pdf, 0, layout.Contents, "The lines of the printed contents do not link to the pages of their entries" );
        Assert.True( layout.Findings.IsEmpty && PrintLeftBook( book, before ), "Labelled contents were reported as a problem, or changed the book" );
        var started = await PrintOnA6( book, PrintProfileStating( ( "tocPlacement", "end" ), ( "tocTitle", "" ), ( "numberStart", 7m ) ) );
        Assert.True( PrintPageTexts( started.Layout )[ 3 ] == "Uvod 7 Prvi deo 7 Tačka 7 Uvod 8 Трећа глава 9", "Contents at the end do not name a numbering that starts late: " + PrintPageTexts( started.Layout )[ 3 ] );
        var many = string.Concat( Enumerable.Range( 1, 40 ).Select( number => $"<h2 id='g{number}'>Glava {number}</h2><p>Tekst {number}.</p>" ) );
        var entries = ChapterNavigation( 40 );
        var moved = ( await PrintOnA6( await PrintContentsBook( entries, many ), PrintProfileStating( ( "tocPlacement", "beginning" ), ( "skipNumber", 3m ), ( "frontRoman", true ) ) ) ).Layout;
        var front = string.Join( " ", PrintPageTexts( moved ).Take( moved.Contents[ 0 ].PageIndex ?? 0 ) ) + " ";
        Assert.True( moved.Contents.All( line => line.PageIndex is { } page
            && line.PageLabel == moved.Pages[ page ].Running.Label
            && line.PageLabel.Length > 0
            && front.Contains( $"{line.Label} {line.PageLabel} ", StringComparison.Ordinal ) )
            && moved.Findings.IsEmpty,
            "Contents that move the chapters do not name the labels of their final pages: " + front );
    }

    // Issue #589 ("verify ... pagination convergence"; finding ContentsPageLabelsUnsettled, at most 3 extra rounds) and
    // #689 (transferred open point "no test triggers the unsettled-labels finding"): when a label is so long that it wraps
    // every contents line, the contents take a second page and move the chapters to a page with a short label, which lets the
    // contents shrink again. The labels never settle, the print still completes after the bounded rounds and reports the
    // finding once, while a page map whose labels fit converges without it.
    [ Fact( DisplayName = "Printed contents whose page labels keep moving the chapters stop after the bounded rounds and are reported as unsettled" ) ]
    public async Task ContentsWithoutHeadings()
    {
        var chapters = string.Concat( Enumerable.Range( 1, 8 ).Select( number => $"<h2 id='g{number}'>G{number}</h2>" ) );
        var entries = ChapterNavigation( 8 );
        var alternating = await PrintContentsBook( entries, chapters );
        var before = ResourceBytes( alternating );
        var unsettled = ( await PrintOnA6( alternating, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "pageMap", "2 = Vrlo-duga-oznaka-strane-koja-sigurno-prelama-red-1; 3- = 1" ) ) ) ).Layout;
        Assert.True( unsettled.Findings.Count( finding => finding.Kind == PrintFindingKind.ContentsPageLabelsUnsettled ) == 1
            && unsettled.Findings.Single( finding => finding.Kind == PrintFindingKind.ContentsPageLabelsUnsettled ).Message == PrintText.PrintContentsPageLabelsUnsettled
            && unsettled.Contents.Length == 8
            && PrintLeftBook( alternating, before ),
            "Alternating contents labels were not reported once as unsettled: " + string.Join( " ", unsettled.Findings.Select( finding => finding.Kind ) ) );
        var settled = ( await PrintOnA6( alternating, PrintProfileStating( ( "tocPlacement", "beginning" ), ( "pageMap", "2 = A-1; 3- = 1" ) ) ) ).Layout;
        Assert.True( settled.Findings.All( finding => finding.Kind != PrintFindingKind.ContentsPageLabelsUnsettled )
            && settled.Contents.All( line => line.PageIndex is { } page
            && line.PageLabel == settled.Pages[ page ].Running.Label ),
            "Contents whose labels fit were reported as unsettled or name other pages: " + string.Join( " ", settled.Findings.Select( finding => finding.Kind ) ) );
    }

    // The navigation document listing "Glava 1" to "Glava count", each leading to the heading g1 to gcount of prva.xhtml.
    private static string ChapterNavigation( int count ) => "<nav epub:type='toc'><ol>" + string.Concat( Enumerable.Range( 1, count ).Select( number => $"<li><a href='prva.xhtml#g{number}'>Glava {number}</a></li>" ) ) + "</ol></nav>";

    private static string ListedEntries( PrintContents contents ) => string.Join( " | ",
        contents.Entries.Select( entry => $"{entry.Level} {entry.Label} > {entry.Path[ "OEBPS/".Length .. ]}#{entry.Fragment}" ) );

    private static PrintContents Read( Book source, params ( string Key, object Value )[] settings ) => PrintContents.Read( BookSnapshot.Capture( source, ct: TestContext.Current.CancellationToken ), PrintContentsSettings.Read( PrintProfileStating( settings ) ), ct: TestContext.Current.CancellationToken );

    private static string Labelled( PrintLayout layout ) => string.Join( " | ", layout.Contents.Select( line => $"{line.PageIndex} {line.PageLabel}" ) );

    private static string Lines( PrintLayout layout ) => string.Join( " | ", layout.Contents.Select( line => $"{line.Level} {line.Label} {line.PageIndex}" ) );

    private static string Outline( PrintOutput output ) => string.Join( " | ",
        PdfPageSource.Open( [ .. output.Pdf ] ).GetOutline().Select( entry => $"{entry.Level} {entry.Title} {entry.PageIndex}" ) );
    /// <summary>
    /// Checks that the links of a PDF page are, in order, internal links to the pages of the given places, each at or above
    /// its place. Shared by the printed contents (#589) and the printed index (#595), whose pages are #461's internal links.
    /// </summary>
    private static void CheckPrintLinks( PdfPageSource pdf, int pageIndex, IReadOnlyCollection<PrintContentsLine> places, string failure )
    {
        var links = pdf.GetLinks( pageIndex );
        Assert.True( links.Count == places.Count
            && links.Zip( places ).All( pair => pair.First is { Uri: null, Destination: { } destination }
            && destination.PageIndex == pair.Second.PageIndex
            && destination.TopPoints <= pair.Second.TopPoints + PrintMeasureTolerance ),
            failure + ": " + string.Join( ", ", links.Select( link => link.Destination?.PageIndex ) ) );
    }

    /// <summary>An EPUB whose spine holds one document for each body, <c>prva</c>, <c>druga</c>, <c>treca</c> and so on by position, and a navigation document with the given body outside the spine.</summary>
    private static Task<Book> PrintContentsBook( string? navigation, params string[] bodies ) => PrintContentsEpub( navigation, null, bodies );
    /// <summary>
    /// The book of <see cref = "PrintContentsBook"/> with an NCX <c>toc.ncx</c> of the given source named by its spine
    /// (#589): an EPUB 2 package without a navigation document, an EPUB 3 package beside one.
    /// </summary>
    private static Task<Book> PrintNcxBook( string ncx, string? navigation, params string[] bodies ) => PrintContentsEpub( navigation, ncx, bodies );

    private static async Task<Book> PrintContentsEpub( string? navigation, string? ncx, string[] bodies )
    {
        string[] names = [ "prva", "druga", "treca", "cetvrta", "peta" ];
        var used = names.Take( bodies.Length ).ToArray();
        var version = ncx is not null && navigation is null ? "2.0" : "3.0";
        var package = $"<package xmlns='http://www.idpf.org/2007/opf' version='{version}' unique-identifier='id'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'>" + PrintMatterMetadata + "</metadata><manifest>" + string.Concat( used.Select( name => $"<item id='{name}' href='{name}.xhtml' media-type='application/xhtml+xml'/>" ) ) + ( navigation is null ? "" : "<item id='nav' href='nav.xhtml' media-type='application/xhtml+xml' properties='nav'/>" ) + ( ncx is null ? "" : "<item id='ncx' href='toc.ncx' media-type='application/x-dtbncx+xml'/>" ) + "</manifest>" + ( ncx is null ? "<spine>" : "<spine toc='ncx'>" ) + string.Concat( used.Select( name => $"<itemref idref='{name}'/>" ) ) + "</spine></package>";
        var files = used.Select( ( name, index ) => ( Path: $"OEBPS/{name}.xhtml", Text: Document( bodies[ index ] ) ) ).ToDictionary( file => file.Path, file => file.Text );
        files[ "OEBPS/content.opf" ] = package;
        if ( navigation is not null )
        {
            files[ "OEBPS/nav.xhtml" ] = Document( navigation );
        }

        if ( ncx is not null )
        {
            files[ "OEBPS/toc.ncx" ] = ncx;
        }

        return await Book.LoadBytesAsync( "knjiga.epub", await EpubBytes( "OEBPS/content.opf", files ), ct: TestContext.Current.CancellationToken );
        static string Document( string body ) => "<?xml version='1.0' encoding='utf-8'?><html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Knjiga</title></head><body>" + body + "</body></html>";
    }
}
