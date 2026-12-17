using AngleSharp.Html.Parser;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;
// The cover and metadata settings of a print profile (#457): output metadata that inherits from the book or overrides
// it, the generated title page, and leaving the book's cover page out, all without changing the book.
public sealed partial class CoreSuite
{
    private const string PrintMatterMetadata = "<dc:identifier id='id'>urn:isbn:9788652100001</dc:identifier><dc:title>Štampa i „korice“</dc:title><dc:creator>Петар Петровић</dc:creator>" + "<dc:creator>Ana Anić</dc:creator><dc:language>sr-Latn</dc:language><dc:publisher>Издавач д.о.о.</dc:publisher><dc:subject>proza</dc:subject><dc:subject>ogled</dc:subject>" + "<dc:date>2026-05-01</dc:date><dc:description>Opis — knjige.</dc:description><meta property='belongs-to-collection' id='c'>Edicija</meta><meta refines='#c' property='group-position'>3</meta>";
    private const string PrintMatterCover = "<div><img alt='' src='data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg=='/></div>";

    [ Fact( DisplayName = "The output metadata of a print inherits each field from the book and takes a profile's override, Unicode included, without changing the book's metadata" ) ]
    public async Task OutputMetadata()
    {
        // Issue #457 ("inherit or override output fields without changing canonical metadata"; "test ... metadata Unicode";
        // mockup help "Empty = inherit EPUB metadata"): each output field is the profile's where it states one, else the
        // book's; an override that is no language tag takes no part and is reported; the book keeps its metadata.
        var withCover = await PrintMatterBook( PrintMatterMetadata, PrintMatterCover, "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
        var metadata = BookSnapshot.Capture( withCover, ct: TestContext.Current.CancellationToken ).Metadata;
        var canonical = withCover.Metadata.ToArray();
        var inherited = PrintOutputMetadata.Read( PrintProfileStating(), metadata, "knjiga.epub" );
        Assert.True( inherited is { Title: "Štampa i „korice“", Author: "Петар Петровић, Ana Anić", Publisher: "Издавач д.о.о.", Language: "sr-Latn", Isbn: "9788652100001", Series: "Edicija", SeriesIndex: "3", Tags: "proza, ogled", PublicationDate: "2026-05-01", Producer: "", Description: "Opis — knjige.", LanguageNotValid: false, Overridden.IsEmpty: true },
            "The output metadata does not inherit the book's fields: " + inherited );
        var overriding = PrintProfileStating( ( "metaTitle", "  Наслов за штампу  " ),
            ( "metaAuthor", "Јован Јовановић Змај" ),
            ( "metaLanguage", "sr-Cyrl-RS" ),
            ( "metaISBN", "978-86-521-0000-1" ),
            ( "metaTags", "штампа" ),
            ( "metaProducer", "Štamparija" ),
            ( "metaDescription", "Опис „за“ штампу." ),
            ( "metaSeries", "" ) );
        var stated = PrintOutputMetadata.Read( overriding, metadata, "knjiga.epub" );
        Assert.True( stated is { Title: "Наслов за штампу", Author: "Јован Јовановић Змај", Publisher: "Издавач д.о.о.", Language: "sr-Cyrl-RS", Isbn: "978-86-521-0000-1", Series: "Edicija", Tags: "штампа", Producer: "Štamparija", Description: "Опис „за“ штампу.", LanguageNotValid: false }
            && stated.Overridden.SequenceEqual( [ "metaTitle", "metaAuthor", "metaLanguage", "metaISBN", "metaTags", "metaProducer", "metaDescription" ] ),
            "The profile's overrides are not the output metadata, or an empty override did not inherit: " + stated );
        var unreadable = PrintOutputMetadata.Read( PrintProfileStating( ( "metaLanguage", "srpski jezik!" ) ), metadata, "knjiga.epub" );
        Assert.True( unreadable is { Language: "sr-Latn", LanguageNotValid: true, Overridden.IsEmpty: true }, "A language override that is no language tag took part" );
        Assert.True( PrintOutputMetadata.Read( PrintProfileStating(), [], "bez-naslova.epub" ) is { Title: "bez-naslova.epub", Author: "", Isbn: "", Language: "" }, "A book without metadata did not get its name as the title" );
        Assert.True( withCover.Metadata.SequenceEqual( canonical )
            && withCover.Documents.All( document => !document.Dirty )
            && PrintSettingsAreKnown( PrintOutputMetadata.SettingKeys )
            && PrintSettingsAreKnown( PrintFrontMatter.SettingKeys ), "Reading the output metadata changed the book's metadata" );
    }

    // Issue #457 ("use actual source/.../generated/omit cover"; "optional title/metadata page"; mockup: a generated title
    // page or an inserted metadata page holds the title and author, the metadata page also publisher, language, ISBN,
    // series and description): the cover mode and the metadata page decide whether the book's cover page is printed
    // and the lines of the title page; a cover page is a document that shows one image and no text.
    // Issue #593 ("title page order/labels"; "output-language vs layout semantics"), changing the #457 test of 7281397d:
    // the details carry labels in the output language where the application has them (here Serbian Latin, English for an
    // English override) and none in another language, the publication date joins them, and the cover settings are read
    // as values the print arranges instead of a single "not used" flag.
    [ Fact( DisplayName = "The cover mode and the metadata page decide whether the book's cover page is printed and which lines the generated title page holds" ) ]
    public async Task CoverSettings()
    {
        // Issue #457 ("inherit or override output fields without changing canonical metadata"; "test ... metadata Unicode";
        // mockup help "Empty = inherit EPUB metadata"): each output field is the profile's where it states one, else the
        // book's; an override that is no language tag takes no part and is reported; the book keeps its metadata.
        var withCover = await PrintMatterBook( PrintMatterMetadata, PrintMatterCover, "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
        var output = PrintOutputMetadata.Read( PrintProfileStating(), BookSnapshot.Capture( withCover, ct: TestContext.Current.CancellationToken ).Metadata, "knjiga.epub" );
        PrintTitleLine[] title = [ new( PrintTitleLineKind.Title, "Štampa i „korice“" ), new( PrintTitleLineKind.Author, "Петар Петровић, Ana Anić" ) ];
        PrintTitleLine[] details = [ .. new[]
        {
            ( "Издавач д.о.о.", "Izdavač" ),
            ( "sr-Latn", "Jezik" ),
            ( "9788652100001", "ISBN" ),
            ( "Edicija, 3", "Edicija" ),
            ( "2026-05-01", "Datum izdanja" ),
            ( "Opis — knjige.", "Opis" )
        }.Select( line => new PrintTitleLine( PrintTitleLineKind.Detail, line.Item1, line.Item2 ) ) ];
        Assert.True( Matter() is { CoverMode: PrintCoverMode.Source, CoverFile: "", PrefersSourceCover: true, PreservesCoverAspect: true, TitlePage.IsEmpty: true, TitlePageLanguage: "sr-Latn" }
            && Matter( ( "coverMode", "source-existing" ) ) == Matter()
            && Matter().Arrange( true, false ) == new PrintCoverArrangement( true, false, null )
            && PrintFrontMatter.None is { CoverMode: PrintCoverMode.Source, CoverFile: "", TitlePage.IsEmpty: true },
            "A profile that states nothing does not print the book as it is" );
        Assert.True( Matter( ( "coverMode", "omit" ) ) is { CoverMode: PrintCoverMode.Omit, TitlePage.IsEmpty: true } omit
            && omit.Arrange( true, false ) == new PrintCoverArrangement( false, false, null ),
            "Omitting the cover generated a page" );
        Assert.True( Matter( ( "coverMode", "generated-title-page" ) ) is { CoverMode: PrintCoverMode.GeneratedTitlePage } generated
            && generated.TitlePage.SequenceEqual( title )
            && !generated.Arrange( true, false ).PrintsSourceCover, "A generated title page is not the title and the author in place of the cover" );
        Assert.True( Matter( ( "metaPage", true ) ) is { CoverMode: PrintCoverMode.Source } page
            && page.TitlePage.SequenceEqual( [ .. title, .. details ] ), "A metadata page does not add the details the output metadata holds" );
        Assert.True( Matter( ( "coverMode", "omit" ), ( "metaPage", true ), ( "coverFile", @"C:\\slike\\korice.png" ) ) is { CoverMode: PrintCoverMode.Omit, CoverFile: @"C:\\slike\\korice.png" } both
            && both.Arrange( true, false ) == new PrintCoverArrangement( false, false, PrintReplacementCoverUnused.CoverOmitted )
            && both.TitlePage.SequenceEqual( [ .. title, .. details ] ),
            "A named replacement cover was not reported, or the metadata page was lost with the cover omitted" );
        var english = Details( "en-GB" ).Select( line => line.Label );
        var german = Details( "de" );
        Assert.True( english.SequenceEqual( [ "Publisher", "Language", "ISBN", "Series", "Publication date", "Description" ] )
            && german.All( line => line.Label.Length == 0 )
            && german[ 2 ].Text == "ISBN 9788652100001",
            "The metadata page is not labelled in the output language, or is labelled in a language the page is not in" );
        var bare = PrintFrontMatter.Read( PrintProfileStating( ( "metaPage", true ) ), PrintOutputMetadata.Read( PrintProfileStating(), [], "bez-naslova.epub" ) );
        Assert.True( bare.TitlePage.SequenceEqual( [ new( PrintTitleLineKind.Title, "bez-naslova.epub" ) ] ), "A book without metadata got empty lines on its title page" );
        var parser = new HtmlParser();
        ( string Body, bool Cover )[] pages = [ ( PrintMatterCover, true ),
            ( "<svg xmlns='http://www.w3.org/2000/svg'><image href='korice.jpg'/></svg>", true ),
            ( "<p>" + PrintMatterCover + " Korice</p>", false ),
            ( PrintMatterCover + PrintMatterCover, false ),
            ( "<h1>Naslov</h1>", false ),
            ( "", false ) ];
        foreach ( var ( body, cover ) in pages )
        {
            Assert.True( PrintFrontMatter.IsCoverPage( parser.ParseDocument( $"<html><body>{body}</body></html>" ) ) == cover, "A document was taken for a cover page, or a cover page was not: " + body );
        }

        return;
        PrintFrontMatter Matter( params ( string Key, object Value )[] values ) => PrintFrontMatter.Read( PrintProfileStating( values ), output );
        PrintTitleLine[] Details( string language ) => TitlePageDetails( withCover, language );
    }

    // Issue #689 (transferred #593 open point "No Cyrillic (sr-Cyrl) title page labels"; #593 "title page order/labels",
    // "output-language vs layout semantics"; "Unicode/Serbian labels"): the details of the metadata page are labelled in
    // the script of a Serbian output language. A tag without a script takes CLDR's likely script, as the generated
    // headings do: Cyrillic, and Latin in Montenegro. The printed page shows the Cyrillic labels with the values as stated.
    [ Fact( DisplayName = "The metadata page labels its details in the script of a Serbian output language, and in its likely script where the tag states none" ) ]
    public async Task SerbianTitlePageLabels()
    {
        var withCover = await PrintMatterBook( PrintMatterMetadata, PrintMatterCover, "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
        string[] cyrillic = [ "Издавач", "Језик", "ISBN", "Едиција", "Датум издања", "Опис" ];
        string[] latin = [ "Izdavač", "Jezik", "ISBN", "Edicija", "Datum izdanja", "Opis" ];
        foreach ( var ( language, expected ) in new[]
        {
            ( "sr-Cyrl", cyrillic ), ( "sr-Cyrl-RS", cyrillic ), ( "sr", cyrillic ), ( "sr-RS", cyrillic ), ( "sr-ME", latin ), ( "sr-Latn-RS", latin )
        } )
        {
            string[] labels = [ .. TitlePageDetails( withCover, language ).Select( line => line.Label ) ];
            Assert.True( labels.SequenceEqual( expected ), $"The metadata page of {language} is not labelled in its script: " + string.Join( ", ", labels ) );
        }

        var printed = PageTexts( ( await PrintMatterBook( withCover, ( "metaPage", true ), ( "metaLanguage", "sr-Cyrl" ) ) ).Layout );
        Assert.True( printed[ 1 ].Contains( "Издавач: Издавач д.о.о. Језик: sr-Cyrl ISBN: 9788652100001 Едиција: Edicija, 3 Датум издања: 2026-05-01 Опис:", StringComparison.Ordinal ),
            "The printed metadata page does not show the Cyrillic labels: " + printed[ 1 ] );
    }

    // The detail lines of the metadata page of a book printed with the output language stated (#593, #689).
    private static PrintTitleLine[] TitlePageDetails( Book book, string language )
    {
        var profile = PrintProfileStating( ( "metaPage", true ), ( "metaLanguage", language ) );
        var stated = PrintOutputMetadata.Read( profile, BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ).Metadata, "knjiga.epub" );
        return [ .. PrintFrontMatter.Read( profile, stated ).TitlePage.Where( line => line.Kind == PrintTitleLineKind.Detail ) ];
    }

    [ Fact( DisplayName = "A print shows the book's cover page, a generated title page or neither as the profile says, puts the metadata page after the cover and carries the output metadata into the PDF" ) ]
    public async Task BookMatter()
    {
        // Issue #457 ("inherit or override output fields without changing canonical metadata"; "test ... metadata Unicode";
        // mockup help "Empty = inherit EPUB metadata"): each output field is the profile's where it states one, else the
        // book's; an override that is no language tag takes no part and is reported; the book keeps its metadata.
        var withCover = await PrintMatterBook( PrintMatterMetadata, PrintMatterCover, "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
        var before = ResourceBytes( withCover );
        var source = PageTexts( ( await PrintMatterBook( withCover ) ).Layout );
        Assert.True( source is [ { Length: 0 }, _, .. ]
            && source[ 1 ].StartsWith( "Prva glava", StringComparison.Ordinal ), "The book's own cover page is not the first page of a print: " + string.Join( " | ", source ) );
        var omitted = PageTexts( ( await PrintMatterBook( withCover, ( "coverMode", "omit" ) ) ).Layout );
        Assert.True( omitted.SequenceEqual( source[ 1 .. ] ), "Omitting the cover did not leave exactly the cover page out: " + string.Join( " | ", omitted ) );
        var generated = PageTexts( ( await PrintMatterBook( withCover, ( "coverMode", "generated-title-page" ) ) ).Layout );
        Assert.True( generated.Length == source.Length
            && generated[ 0 ] == "Štampa i „korice“ Петар Петровић, Ana Anić"
            && generated[ 1 .. ].SequenceEqual( source[ 1 .. ] ), "The generated title page did not take the place of the cover page: " + string.Join( " | ", generated ) );
        var detailed = PageTexts( ( await PrintMatterBook( withCover, ( "metaPage", true ), ( "metaTitle", "Наслов за штампу" ) ) ).Layout );
        Assert.True( detailed.Length == source.Length + 1
            && detailed[ 0 ].Length == 0
            && detailed[ 2 .. ].SequenceEqual( source[ 1 .. ] )
            && detailed[ 1 ].StartsWith( "Наслов за штампу Петар Петровић, Ana Anić Izdavač: Издавач д.о.о. Jezik: sr-Latn ISBN: 9788652100001 Edicija: Edicija, 3 Datum izdanja: 2026-05-01 Opis:", StringComparison.Ordinal ),
            "The metadata page does not follow the cover page with the output metadata: " + string.Join( " | ", detailed ) );
        var coverless = await PrintMatterBook( PrintMatterMetadata, "<h1>Uvod</h1><p>Tekst uvoda.</p>", "<h1>Prva glava</h1><p>" + PrintLatinParagraph + "</p>" );
        var plain = PageTexts( ( await PrintMatterBook( coverless ) ).Layout );
        Assert.True( PageTexts( ( await PrintMatterBook( coverless, ( "coverMode", "omit" ) ) ).Layout ).SequenceEqual( plain ), "A book without a cover page lost a document when the cover was omitted" );
        var titled = PageTexts( ( await PrintMatterBook( coverless, ( "coverMode", "generated-title-page" ) ) ).Layout );
        Assert.True( titled.Length == plain.Length + 1
            && titled[ 0 ].StartsWith( "Štampa i „korice“", StringComparison.Ordinal )
            && titled[ 1 .. ].SequenceEqual( plain ), "A book without a cover page did not get its generated title page before the text" );
        // Issue #593 ("file/type validation"), changing this #457 check of 7281397d: a replacement cover named by a relative
        // path is now read and refused as such, where #457 reported every named file as not used.
        var limited = await PrintMatterBook( withCover, ( "coverFile", "korice.png" ), ( "metaLanguage", "nije jezik!" ) );
        Assert.True( limited.Layout.Findings.Where( finding => finding.Kind is PrintFindingKind.OutputLanguageNotValid or PrintFindingKind.ReplacementCoverNotReadable ).Select( finding => finding.Message ).SequenceEqual( [ PrintReplacementCover.Message( PrintCoverFileProblem.NotAbsolute, "korice.png" ), PrintText.PrintOutputLanguageNotValid ] )
            && PageTexts( limited.Layout ).SequenceEqual( source ),
            "A relative replacement cover and an unreadable output language were not findings that leave the print as it is" );
        var inherited = await PrintMatterBook( withCover );
        var overridden = await PrintMatterBook( withCover, ( "metaTitle", "Output Title 457" ), ( "metaAuthor", "Output Author 457" ), ( "metaTags", "output-tag-457" ) );
        Assert.True( PrintPagesText( overridden.Layout ) == PrintPagesText( inherited.Layout )
            && !overridden.Pdf.SequenceEqual( inherited.Pdf )
            && overridden.Pdf.SequenceEqual( ( await PrintMatterBook( withCover, ( "metaTitle", "Output Title 457" ), ( "metaAuthor", "Output Author 457" ), ( "metaTags", "output-tag-457" ) ) ).Pdf ),
            "Output metadata changed the pages, did not change the PDF, or equal metadata gave different bytes" );
        Assert.True( PdfHoldsText( overridden.Pdf, "Output Title 457" )
            && PdfHoldsText( overridden.Pdf, "Output Author 457" )
            && PdfHoldsText( overridden.Pdf, "output-tag-457" )
            && !PdfHoldsText( inherited.Pdf, "Output Title 457" ), "The PDF does not carry the overridden title, author and keywords" );
        Assert.True( SameResources( withCover, before )
            && withCover.Documents.All( document => !document.Dirty ), "Printing with cover and metadata settings changed the book" );
    }

    // Issue #457 ("preview cover and new pagination"; "test source cover, missing cover ... PDF metadata"; "preserve
    // ... canonical EPUB"): on the laid-out pages the book's cover page is printed, replaced by the title page or left
    // out as the profile says, the metadata page follows the cover, a book without a cover page loses nothing, the PDF
    // carries the output metadata, limits are findings, and the book keeps every byte.
    private static string[] PageTexts( PrintLayout layout ) => PrintPageTexts( layout );

    private static Task<PrintOutput> PrintMatterBook( Book source, params ( string Key, object Value )[] values ) => PrintOnA6( source, PrintProfileStating( values ) );
    /// <summary>Whether printing left a book as it was: every resource byte captured earlier and no document marked changed.</summary>
    private static bool PrintLeftBook( Book book, Dictionary<string, byte[]> before ) => SameResources( book, before )
        && book.Documents.All( document => !document.Dirty );
    /// <summary>The text of each page of a layout: its runs in reading order, joined by single spaces.</summary>
    private static string[] PrintPageTexts( PrintLayout layout ) => [ .. layout.Pages.Select( page => string.Join( " ", page.TextRuns.Select( run => run.Text.Trim() ).Where( text => text.Length > 0 ) ) ) ];
    /// <summary>Whether the bytes of a PDF hold a text of its document information as a literal string, as UTF-16 or as a hexadecimal string of either.</summary>
    private static bool PdfHoldsText( ImmutableArray<byte> pdf, string text )
    {
        var bytes = Encoding.Latin1.GetString( [ .. pdf ] );
        var wide = Encoding.BigEndianUnicode.GetBytes( text );
        return bytes.Contains( text, StringComparison.Ordinal )
            || bytes.Contains( Encoding.Latin1.GetString( wide ), StringComparison.Ordinal )
            || bytes.Contains( Convert.ToHexString( wide ), StringComparison.OrdinalIgnoreCase )
            || bytes.Contains( Convert.ToHexString( Encoding.Latin1.GetBytes( text ) ), StringComparison.OrdinalIgnoreCase );
    }

    /// <summary>A two-document Serbian book with the given package metadata: a first document, which may be a cover page, and a chapter.</summary>
    private static async Task<Book> PrintMatterBook( string metadata, string firstBody, string chapterBody )
    {
        var package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0' unique-identifier='id'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'>" + metadata + "</metadata><manifest>" + "<item id='prva' href='prva.xhtml' media-type='application/xhtml+xml'/><item id='glava' href='glava.xhtml' media-type='application/xhtml+xml'/></manifest>" + "<spine><itemref idref='prva'/><itemref idref='glava'/></spine></package>";
        return await Book.LoadBytesAsync( "knjiga.epub",
            await EpubBytes( "OEBPS/content.opf", new Dictionary<string, string>
            {
                [ "OEBPS/content.opf" ] = package,
                [ "OEBPS/prva.xhtml" ] = Document( firstBody ),
                [ "OEBPS/glava.xhtml" ] = Document( chapterBody )
            } ),
            ct: TestContext.Current.CancellationToken );
        static string Document( string body ) => "<?xml version='1.0' encoding='utf-8'?><html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Knjiga</title></head><body>" + body + "</body></html>";
    }
}
