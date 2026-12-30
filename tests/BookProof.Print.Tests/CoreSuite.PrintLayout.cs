using System.Globalization;
using System.Text.RegularExpressions;
using Vipl.BookProof.Print;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // #522. Each assertion renders a fresh snapshot with the same paper dimensions.
    private static PrintProfile A6Profile() => PrintProfiles.Set( PrintProfiles.Create( "a6", "A6" ), "paper", PrintSettingValue.Of( "A6" ) );

    private static async Task<PrintOutput> RenderA6SampleAsync()
    {
        var ( _, _, snapshot ) = await PrintSampleAsync();
        return await BookPrintService.RenderAsync( snapshot, A6Profile(), cancellationToken: TestContext.Current.CancellationToken );
    }

    /// <summary>A character in the last private use plane that no font assigns a glyph, for the missing-glyph finding.</summary>
    private const string PrintUncoveredCharacter = "\U0010FFFD";
    private const string PrintLatinParagraph = "Neprestanim razgovorima o međunarodnim odnosima, ekonomskoj neravnopravnosti i najrazličitijim nepredvidljivostima svakodnevice.";
    private const string PrintCyrillicParagraph = "Непрестаним разговорима о међународним односима, економској неравноправности и најразличитијим непредвидљивостима свакодневице.";
    // Issue #522 (page model): the spine documents form one flow in reading order on the profile's trim, each starting a
    // new page, and every page reports its size in points and its lines with the source anchor they came from, including
    // text the engine sets in an anonymous block, such as the text after a footnote call.
    [ Fact( DisplayName = "A print layout sets the spine documents of a Serbian Latin and Cyrillic book in reading order on the profile's trim, each from a new page, with text runs anchored to their source" ) ]
    public async Task SpineLayout()
    {
        var layout = ( await RenderA6SampleAsync() ).Layout;
        var runs = layout.Pages.SelectMany( page => page.TextRuns.Select( run => ( Page: page.Index, Run: run ) ) ).ToArray();
        var firstCyrillic = Array.FindIndex( runs, line => line.Run.Source?.Path == "OEBPS/cirilica.xhtml" );
        Assert.True( layout.PageCount > 1
            && layout.Pages.Select( page => page.Index ).SequenceEqual( Enumerable.Range( 0, layout.PageCount ) ), "The layout has no pages or misnumbers them" );
        Assert.True( layout.Pages.All( page => Math.Abs( page.WidthPoints - 105 * 72 / 25.4 ) < 0.01
            && Math.Abs( page.HeightPoints - 148 * 72 / 25.4 ) < 0.01 ),
            "A page is not the A6 trim of the profile" );
        Assert.True( runs[ 0 ].Run is { Text: "Prvo poglavlje" or "Prvo pogla-", Source: { Path: "OEBPS/latinica.xhtml", ElementId: "glava-1", ElementPath: "/html/body[1]/h1[1]" } }, "The first line is not the Latin chapter's heading with its anchor" );
        Assert.True( firstCyrillic > 0
            && runs[ firstCyrillic ].Run.Text.StartsWith( "Друго", StringComparison.Ordinal )
            && runs[ firstCyrillic ].Page > runs[ firstCyrillic - 1 ].Page
            && runs[ firstCyrillic ].Run.Source!.ElementPath == "/html/body[1]/h1[1]"
            && runs[ .. firstCyrillic ].All( line => line.Run.Source?.Path != "OEBPS/cirilica.xhtml" ),
            "The Cyrillic chapter does not follow the Latin one from a new page" );
        Assert.True( runs.Any( line => line.Run.Source is { Path: "OEBPS/cirilica.xhtml", ElementId: null, ElementPath: "/html/body[1]/p[1]" } ), "A paragraph without an ID has no source anchor" );
        Assert.True( runs.All( line => line.Run.Source is not null ),
            "A line of the flow has no source anchor: " + string.Join( " | ", runs.Where( line => line.Run.Source is null ).Select( line => line.Run.Text ) ) );
    }

    // Issue #522 (hyphenation): Serbian text marked hyphens: auto breaks words by the patterns of its own language and
    // script on a narrow page, and every broken word is a word of the source. A word longer than a line takes as many
    // lines as it needs (CSS Text 3 section 6), so all its parts are joined: "ne-", "ravnopravno-", "sti".
    [ Fact( DisplayName = "A narrow print page hyphenates sr-Latn and sr-Cyrl text by its language, and every hyphenated word is a word of the book" ) ]
    public async Task NarrowPage()
    {
        var ( _, _, snapshot ) = await PrintSampleAsync();
        var narrow = PrintProfiles.Set( PrintProfiles.Create( "uska", "Uska" ), "paper", PrintSettingValue.Of( "custom:70000x120000" ) );
        var layout = ( await BookPrintService.RenderAsync( snapshot, narrow, cancellationToken: TestContext.Current.CancellationToken ) ).Layout;
        var runs = layout.Pages.SelectMany( page => page.TextRuns ).ToArray();
        var cyrillic = Array.FindIndex( runs, run => run.Source?.Path == "OEBPS/cirilica.xhtml" );
        const char lineBreak = '\u00AD';
        var broken = runs
            .Select( ( run, index ) => ( Cyrillic: index >= cyrillic, run.Text ) )
            .GroupBy( line => line.Cyrillic, line => line.Text.EndsWith( '-' ) ? line.Text[ .. ^ 1 ] + lineBreak : line.Text + " " )
            .SelectMany( lines => string.Concat( lines ).Split( ' ' ), ( lines, word ) => ( Cyrillic: lines.Key, Word: word ) )
            .Where( word => word.Word.Contains( lineBreak ) )
            .Select( word => word with
            {
                Word = word.Word.Replace( lineBreak.ToString(), "" ).TrimEnd( ',', '.' )
            } )
            .ToArray();
        // #675, macOS run 2479. A different font can also break words in the missing-glyph paragraph or footnote.
        var chapters = snapshot.ReadingOrder.Select( path => Book.ReadXml( snapshot.Resources[ path ] )
            .Descendants( "{http://www.w3.org/1999/xhtml}body" ).DescendantNodes().OfType<XText>()
            .SelectMany( text => text.Value.Split( ' ', StringSplitOptions.RemoveEmptyEntries ) )
            .Select( word => word.TrimEnd( ',', '.' ) )
            .ToHashSet( StringComparer.Ordinal ) ).ToArray();
        Assert.True( cyrillic > 0
            && layout.Pages.All( page => Math.Abs( page.WidthPoints - 70 * 72 / 25.4 ) < 0.01 ), "The page is not the custom trim of the profile" );
        Assert.True( broken.Any( word => !word.Cyrillic ) && broken.Any( word => word.Cyrillic ), "Neither or only one script was hyphenated" );
        Assert.All( broken, word => Assert.Contains( word.Word, chapters[ word.Cyrillic ? 1 : 0 ] ) );
    }

    // Issue #567 (restored #522), open point 2 of its 17 December audit: "nothing in tests/BookProof.Print.Tests checks that
    // italic Serbian Cyrillic text reaches the PDF in its locl forms"; only the fork's own suite checked the shaping settings.
    // DejaVu Serif Italic draws б г д п т differently in Serbian and also maps those Serbian forms to U+F6C4–U+F6C8. An
    // italic sr-Cyrl span must paint exactly the glyphs of those Serbian forms, the same letters in Russian must not, and
    // the PDF's text layer must still read the letters of the book.
    [ Fact( DisplayName = "Italic Serbian Cyrillic reaches the PDF in its Serbian letter forms while its text layer keeps the letters of the book" ) ]
    public async Task SerbianItalicForms()
    {
        const string letters = "бгдпт";
        const string serbianForms = "\uF6C5\uF6C4\uF6C6\uF6C7\uF6C8";
        var font = PrintTestFont( "DejaVuSerif-Italic.ttf" );
        var serbian = await PrintItalicOnA6( letters, "sr-Cyrl" );
        var russian = await PrintItalicOnA6( letters, "ru" );
        var drawnForms = await PrintItalicOnA6( serbianForms, "sr-Cyrl" );
        Assert.True( new[] { serbian, russian, drawnForms }.All( output => output.Layout.Fonts.Any( used => used.Face == "DejaVu Serif Italic" ) ),
            "The italic text was not set in the book's DejaVu Serif Italic: " + Faces( serbian ) + " / " + Faces( russian ) );
        Assert.True( TextContent( serbian ) == TextContent( drawnForms ), "Italic Serbian Cyrillic did not paint the glyphs of its Serbian forms" );
        Assert.True( TextContent( serbian ) != TextContent( russian ), "Italic Russian painted the Serbian letter forms, or Serbian the Russian ones" );
        Assert.True( PdfText( serbian ).Split( ' ' ).Contains( letters ) && PdfText( russian ).Split( ' ' ).Contains( letters ),
            "The PDF's text layer does not read the book's letters: " + PdfText( serbian ) + " / " + PdfText( russian ) );
        return;
        async Task<PrintOutput> PrintItalicOnA6( string text, string language )
        {
            var book = await PrintFontBook( "@font-face { font-family: 'Probni locl'; src: url(fonts/probni.ttf); font-style: italic } p { font-family: 'Probni locl'; font-style: italic }", $"<p lang='{language}' xml:lang='{language}'>{text}</p>", font );
            return await PrintOnA6( book, PrintProfileStating( ( "pdfCompress", false ) ) );
        }

        // The uncompressed content streams that draw text; the font resource names and glyph codes are those of the page.
        static string TextContent( PrintOutput output ) => string.Join( "\n",
            Regex.Matches( Encoding.Latin1.GetString( output.Pdf.AsSpan() ), @"stream\r?\n(.*?)endstream", RegexOptions.Singleline )
            .Select( match => match.Groups[ 1 ].Value )
            .Where( content => content.Contains( "BT", StringComparison.Ordinal ) ) );
    }

    // Issue #522 (no change to the author EPUB): the layout reads a copy of the snapshot, so the book it was taken from keeps
    // its original bytes and exports the same EPUB before and after.
    [ Fact( DisplayName = "Laying out a book for print leaves its original EPUB bytes and its export unchanged" ) ]
    public async Task FontFallback()
    {
        var ( bytes, book, snapshot ) = await PrintSampleAsync();
        var a6 = A6Profile();
        var before = ResourceBytes( book );
        await BookPrintService.RenderAsync( snapshot, a6, cancellationToken: TestContext.Current.CancellationToken );
        await BookPrintService.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), a6, cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( book.OriginalContent.AsSpan().SequenceEqual( bytes ), "The book's original bytes changed" );
        Assert.True( SameResources( book, before ) && book.Documents.All( document => !document.Dirty ), "The layout changed the book" );
        // Build 762: the export writes fresh ZIP timestamps. Compare the paths and all entry bytes independently.
        var exported = await ReloadExportAsync( "exported.epub", book, TestContext.Current.CancellationToken );
        Assert.True( SameResources( exported, before ), "The layout changed the exported resources" );
    }

    // Issue #522 (cancellable): a canceled request ends with OperationCanceledException, not a partial layout.
    [ Fact( DisplayName = "A canceled print layout throws OperationCanceledException" ) ]
    public async Task CancelledLayout()
    {
        var ( _, _, snapshot ) = await PrintSampleAsync();
        var a6 = A6Profile();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        try
        {
            await BookPrintService.RenderAsync( snapshot, a6, canceled.Token );
            Assert.Fail( "A canceled layout returned a result" );
        }
        catch ( OperationCanceledException exception )
        {
            Assert.True( exception.CancellationToken == canceled.Token, "The layout ended for another token" );
        }
    }

    // Issue #522 (findings, never silent): a character no installed font covers is reported with its code point, its
    // document and its page instead of printing an empty box without a word.
    [ Fact( DisplayName = "A character without a glyph in any font is a print finding with its code point, document and page" ) ]
    public async Task UncoveredCharacter()
    {
        var output = await RenderA6SampleAsync();
        var missing = output.Layout.Findings.Where( reported => reported.Kind == PrintFindingKind.MissingGlyph ).ToArray();
        var page = output.Layout.Pages.Single( page => page.TextRuns.Any( run => run.Text.Contains( PrintUncoveredCharacter, StringComparison.Ordinal ) ) );
        Assert.True( missing is [ { DocumentPath: "OEBPS/latinica.xhtml" } finding ]
            && finding.PageIndex == page.Index
            && finding.Message.Contains( "U+10FFFD", StringComparison.Ordinal ), "The missing glyph was not reported once with its code point, document and page" );
        Assert.True( output.Layout.Findings.All( reported => reported.Kind == PrintFindingKind.MissingGlyph ),
            "The sample book has another finding: " + string.Join( "; ", output.Layout.Findings.Select( reported => reported.Message ) ) );
    }

    // Issue #522 (PDF from the same layout): the PDF has one page for every page of the model, and the same input gives
    // the same page model and the same PDF bytes, which the fork's deterministic writer provides (no random document ID
    // or font subset tag, no clock time).
    [ Fact( DisplayName = "The print PDF is drawn from the layout's pages, and the same book and profile give the same page model and PDF bytes" ) ]
    public async Task PdfDrawing()
    {
        var ( _, book, snapshot ) = await PrintSampleAsync();
        var a6 = A6Profile();
        var first = await BookPrintService.RenderAsync( snapshot, a6, cancellationToken: TestContext.Current.CancellationToken );
        var second = await BookPrintService.RenderAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), a6, cancellationToken: TestContext.Current.CancellationToken );
        var pdf = Encoding.Latin1.GetString( first.Pdf.AsSpan() );
        Assert.True( pdf.StartsWith( "%PDF-", StringComparison.Ordinal )
            && pdf.TrimEnd().EndsWith( "%%EOF", StringComparison.Ordinal )
            && pdf.Contains( "/Count " + first.Layout.PageCount.ToString( CultureInfo.InvariantCulture ), StringComparison.Ordinal ),
            "The PDF is not a document with the layout's pages" );
        Assert.True( PageModelText( first.Layout ) == PageModelText( second.Layout ), "The same input gave another page model" );
        Assert.True( first.Pdf.AsSpan().SequenceEqual( second.Pdf.AsSpan() )
            && !pdf.Contains( "/CreationDate", StringComparison.Ordinal ), "The same input gave other PDF bytes or a clock time" );
    }

    // Issue #522 (footnotes): a footnote of the document becomes a float: footnote next to its call, so the engine sets it
    // in the footnote area of the call's page instead of after the chapter; the text after the call keeps following it.
    // Issue #689 (transferred #594 open point "footnote text is missing from the layout text runs"; PeachPDF cffc968f
    // reports it): the text runs used to leave the note out, which this check relied on. The note is now read in a footnote
    // area - the last runs of its page, below that page's content - so the check finds it there and reads the main flow
    // without it; the #522 invariant (the note leaves the flow, the call stays in place) is unchanged. In this A6 fixture the
    // engine keeps the note on the page before its call, which the print reports as FootnoteOnDifferentPage (#594).
    [ Fact( DisplayName = "A footnote leaves the main flow for the footnote area of its call's page" ) ]
    public async Task FootnoteFlow()
    {
        var pages = ( await RenderA6SampleAsync() ).Layout.Pages;
        var notePage = pages.Single( page => page.TextRuns.Any( run => run.Text.Contains( "Tekst fusnote", StringComparison.Ordinal ) ) ).TextRuns;
        PrintTextRun[] note = [ .. notePage.Where( run => run.Text.Contains( "Tekst fusnote", StringComparison.Ordinal ) ) ];
        var content = notePage.Except( note ).ToArray();
        var main = pages.SelectMany( page => page.TextRuns ).Except( note ).Select( run => run.Text.Trim() ).ToArray();
        var call = Array.IndexOf( main, "1" );
        Assert.True( notePage.TakeLast( note.Length ).SequenceEqual( note )
            && content.All( run => run.Bounds.Top + run.Bounds.Height <= note[ 0 ].Bounds.Top + 0.01 ),
            "The footnote stayed in the main flow instead of a footnote area: " + string.Join( " | ", notePage.Select( run => $"{run.Text}@{run.Bounds.Top:0.#}" ) ) );
        Assert.True( call > 0
            && call + 1 < main.Length
            && Array.LastIndexOf( main, "1" ) == call, "The author's footnote call is missing or duplicated" );
        // Font metrics can wrap the last word before the call. Join its printed fragments across a discretionary hyphen.
        var beforeCall = string.Concat( main.Take( call ).Select( text => text.TrimEnd( '-' ) ) );
        Assert.True( beforeCall.EndsWith( "svakodnevice.", StringComparison.Ordinal )
            && main[ call + 1 ] == "kraj.", "The call is not where the author put it" );
    }

    /// <summary>The page model as text, for comparing two layouts: sizes, lines, their places and their sources.</summary>
    private static string PageModelText( PrintLayout layout ) => string.Join( "\n",
        layout.Pages.SelectMany( page => page.TextRuns.Select( run => string.Create( CultureInfo.InvariantCulture,
            $"{page.Index} {page.WidthPoints}x{page.HeightPoints} {run.Bounds} {run.Baseline} {run.Text} {run.Source}" ) ) ).Concat( layout.Findings.Select( finding => finding.ToString() ) ) );
    /// <summary>
    /// A small Serbian book: a Latin chapter with a footnote and a character no font covers, then a Cyrillic chapter, each in
    /// its own language and styled for justified, hyphenated print. The manifest lists the chapters in the opposite order to
    /// the spine, which decides the reading order.
    /// </summary>
    private static Task<byte[]> PrintSampleBytes()
    {
        var latin = string.Join( " ", Enumerable.Repeat( PrintLatinParagraph, 6 ) );
        var cyrillic = string.Join( " ", Enumerable.Repeat( PrintCyrillicParagraph, 6 ) );
        const string package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0' unique-identifier='id'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'>" + "<dc:identifier id='id'>uzorak</dc:identifier><dc:title>Uzorak</dc:title><dc:language>sr-Latn</dc:language></metadata><manifest>" + "<item id='cir' href='cirilica.xhtml' media-type='application/xhtml+xml'/><item id='lat' href='latinica.xhtml' media-type='application/xhtml+xml'/>" + "<item id='css' href='knjiga.css' media-type='text/css'/></manifest><spine><itemref idref='lat'/><itemref idref='cir'/></spine></package>";
        return EpubBytes( "OEBPS/content.opf",
            new Dictionary<string, string>
            {
                [ "OEBPS/content.opf" ] = package,
                [ "OEBPS/knjiga.css" ] = "body { font-family: serif; font-size: 11pt; text-align: justify; hyphens: auto } aside { font-size: 9pt }",
                [ "OEBPS/latinica.xhtml" ] = ChapterDocument( "sr-Latn", $"<h1 id='glava-1'>Prvo poglavlje</h1><p>{latin}<a id='poziv-1' href='#napomena-1' epub:type='noteref'>1</a> kraj.</p>" + $"<p>Znak {PrintUncoveredCharacter} bez glifa.</p><aside id='napomena-1' epub:type='footnote'><p>Tekst fusnote na latinici.</p></aside>" ),
                [ "OEBPS/cirilica.xhtml" ] = ChapterDocument( "sr-Cyrl", $"<h1>Друго поглавље</h1><p>{cyrillic}</p>" )
            } );
        static string ChapterDocument( string language, string body ) => $"<?xml version='1.0' encoding='utf-8'?><html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops' lang='{language}' xml:lang='{language}'>" + $"<head><title>{language}</title><link rel='stylesheet' href='knjiga.css'/></head><body>{body}</body></html>";
    }

    // #667. Create a fresh layout sample for each isolated print scenario.
    private static async Task<( byte[] Bytes, Book Book, BookSnapshot Snapshot )> PrintSampleAsync()
    {
        var bytes = await PrintSampleBytes();
        var book = await Book.LoadBytesAsync( "uzorak.epub", bytes, ct: TestContext.Current.CancellationToken );
        var snapshot = BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken );
        return ( bytes, book, snapshot );
    }
}
