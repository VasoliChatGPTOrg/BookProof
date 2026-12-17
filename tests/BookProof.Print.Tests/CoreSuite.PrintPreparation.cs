using System.Text.RegularExpressions;
using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Preparation.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Print.Localization;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // A Serbian Cyrillic chapter with typographic punctuation, an unambiguous and an ambiguous scene break marker (#690).
    private const string PreparedChapter = "<p>„Ноћ је била тамна…“</p>\n<p>* * *</p>\n<p>The story goes on.</p>\n<p>~</p>\n<p>The end of the story.</p>";
    // Issue #690 (transferred #453 acceptance: chapter markers None/Rule/Break/Both/Recto/Verso, break rules and image removal
    // applied to the output only): the output copy gives each detected chapter start the class of its break and rule and each
    // break element a page break, which the print stylesheet styles, leaves the first image out, and keeps the book unchanged.
    [ Fact( DisplayName = "Print structure detection marks chapter starts and break elements in the output copy and leaves the first image out" ) ]
    public async Task StructureDetection()
    {
        var ( book, before, prepared, chapter ) = await PreparedChapterCopy( "<p><img src='cover.png' alt=''/></p>\n<h1 class='title'>One</h1>\n<p>Text.</p>\n<hr class='scene'/>\n<h1>Two</h1>\n<p>More.</p>", ( "chapterXpath", "//h1" ), ( "chapterMark", "both" ), ( "breakXpath", "//hr[@class='scene']" ), ( "removeFirstImage", true ) );
        Assert.True( chapter.Contains( $"<h1 class='title {PrintOutputStructure.PageBreakClass} {PrintOutputStructure.ChapterRuleClass}'>One</h1>", StringComparison.Ordinal )
            && chapter.Contains( $"<h1 class=\"{PrintOutputStructure.PageBreakClass} {PrintOutputStructure.ChapterRuleClass}\">Two</h1>", StringComparison.Ordinal )
            && chapter.Contains( $"<hr class='scene {PrintOutputStructure.PageBreakClass}'/>", StringComparison.Ordinal )
            && !chapter.Contains( "<img", StringComparison.Ordinal )
            && prepared.Refusals.IsEmpty
            && PrintLeftBook( book, before ),
            "The output copy did not carry the structure marks or changed the book: " + chapter );
        var recto = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating( ( "chapterXpath", "//h1" ), ( "chapterMark", "recto" ) ), ct: TestContext.Current.CancellationToken );
        var refused = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating( ( "chapterXpath", "//p/text()" ), ( "chapterMark", "both" ) ), ct: TestContext.Current.CancellationToken );
        Assert.True( recto.Book.TryGetResource( "OEBPS/glava.xhtml", out var rectoBytes )
            && Book.Decode( rectoBytes ).Contains( $"<h1 class=\"{PrintOutputStructure.RectoBreakClass}\">Two</h1>", StringComparison.Ordinal )
            && refused.Refusals.Length == 1
            && PrintOutputStructure.Css.Contains( "break-before: recto", StringComparison.Ordinal ),
            "A recto mark or a refused expression was not handled: " + string.Join( " ", refused.Refusals ) );
    }

    // Issue #690 (transferred #453 setting startXpath, "initial reading location"; the 2026-12-14 note that it waited for an
    // open action in PeachPDF, added in the fork as PdfComposer.SetOpenDestination): the PDF opens at the page and line of the
    // first element the expression selects, which needs no ID of its own and keeps its text; an expression that selects
    // nothing is reported and the PDF opens at its first page as before, and the book stays unchanged.
    [ Fact( DisplayName = "Print opens the PDF at the first element the reading start expression selects and reports one that selects nothing" ) ]
    public async Task OpenPdf()
    {
        var filler = string.Concat( Enumerable.Range( 1, 40 ).Select( number => $"<p>Uvodni pasus {number} koji puni prve strane knjige.</p>" ) );
        var book = await PrintBodyBook( "", "", filler + "<p class='start'>Ovde počinje čitanje.</p><p>Kraj.</p>" );
        var before = ResourceBytes( book );
        var started = await PrintOnA6( book, PrintProfileStating( ( "startXpath", "//h:p[@class='start']" ), ( "pdfCompress", false ) ) );
        var pdf = PdfPageSource.Open( [ .. started.Pdf ] );
        var page = Enumerable.Range( 0, pdf.PageCount ).First( index => pdf.GetText( index ).Text.Contains( "Ovde počinje čitanje.", StringComparison.Ordinal ) );
        var raw = Encoding.Latin1.GetString( started.Pdf.AsSpan() );
        var open = Regex.Match( raw, @"/OpenAction\s*\[\s*(\d+) 0 R\s*/XYZ null ([\d.]+) null\s*\]" );
        var kids = Regex.Matches( Regex.Match( raw, @"/Kids\s*\[([^\]]*)\]" ).Groups[ 1 ].Value, @"(\d+) 0 R" ).Select( kid => kid.Groups[ 1 ].Value ).ToArray();
        Assert.True( page > 0
            && open.Success
            && kids[ page ] == open.Groups[ 1 ].Value
            && started.Layout.Findings.All( finding => finding.Kind != PrintFindingKind.PreparationNotApplied )
            && PrintLeftBook( book, before ),
            $"The PDF does not open at page {page} of the reading start: {open.Value}" );
        var missing = await PrintOnA6( book, PrintProfileStating( ( "startXpath", "//h:p[@class='none']" ), ( "pdfCompress", false ) ) );
        Assert.True( missing.Layout.Findings.Any( finding => finding is { Kind: PrintFindingKind.PreparationNotApplied }
            && finding.Message == ErrorText.Format( PrintText.PrintReadingStartNotFound, "//h:p[@class='none']" ) )
            && !Encoding.Latin1.GetString( missing.Pdf.AsSpan() ).Contains( "/OpenAction", StringComparison.Ordinal ),
            "A reading start that selects nothing was not reported, or the PDF still opens elsewhere" );
    }

    // Issue #690 (transferred #453 acceptance "no fabricated alt text"; setting altFromMetadata "Populate missing alt from
    // image metadata"): the output copy gives an image without alternate text the description its own file states, keeps
    // a stated alt, and leaves the book and a profile without the setting unchanged.
    [ Fact( DisplayName = "Print fills missing alternate text in the output copy from the image file's own description only when the profile asks" ) ]
    public async Task FillMissing()
    {
        var image = Png( ( "tEXt", [ .. "Description"u8, 0, .. "Most na Drini"u8 ] ) );
        var book = await PrintBodyBook( "", "", "<p><img src='slika.png'/></p>\n<p><img src='slika.png' alt=''/></p>\n<p><img src='slika.png' alt='Stari most'/></p>", "sr", font: ( "slika.png", "image/png", image ) );
        var before = ResourceBytes( book );
        var described = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating( ( PrintOutputAlternateText.SettingKey, true ) ), ct: TestContext.Current.CancellationToken );
        var plain = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating(), ct: TestContext.Current.CancellationToken );
        Assert.True( described.Book.TryGetResource( "OEBPS/glava.xhtml", out var bytes )
            && Book.Decode( bytes ) is var chapter
            && chapter.Contains( "<p><img src='slika.png' alt=\"Most na Drini\"/></p>\n<p><img src='slika.png' alt=\"Most na Drini\"/></p>", StringComparison.Ordinal )
            && chapter.Contains( "alt='Stari most'", StringComparison.Ordinal )
            && described.Applied == 2
            && plain.Book.TryGetResource( "OEBPS/glava.xhtml", out var kept )
            && kept.SequenceEqual( before[ "OEBPS/glava.xhtml" ] )
            && PrintLeftBook( book, before ),
            "The output copy did not take the image's own description, replaced a stated alt or changed the book: " + Book.Decode( bytes ) );
    }

    // Issue #690 (transferred #453 fakeMargins "Remove repeated fake margins", acceptance "fake margins ... explicit"): when
    // most paragraphs take the same left and right margin from the stylesheet, the output copy marks them so the print sets
    // those margins to zero; a margin few paragraphs share (the quotation's) stays, and so does a book with few paragraphs.
    [ Fact( DisplayName = "Print removes the margin most paragraphs share from the output copy and keeps a margin only some paragraphs take" ) ]
    public async Task RemoveMarkup()
    {
        const string css = "p { margin: 0 3em } p.quote { margin-left: 5em }";
        var body = string.Concat( Enumerable.Range( 1, 6 ).Select( index => $"<p>Line {index}.</p>\n" ) ) + "<p class='quote'>Quoted.</p>";
        var book = await PrintBodyBook( css, "", body, "sr" );
        var before = ResourceBytes( book );
        var profile = PrintProfileStating( ( PrintOutputFakeMargins.SettingKey, true ) );
        var prepared = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), profile, ct: TestContext.Current.CancellationToken );
        const string both = $"<p class=\"{PrintOutputFakeMargins.LeftClass} {PrintOutputFakeMargins.RightClass}\">Line 1.</p>";
        Assert.True( prepared.Book.TryGetResource( "OEBPS/glava.xhtml", out var bytes )
            && Book.Decode( bytes ) is var chapter
            && chapter.Contains( both, StringComparison.Ordinal )
            && chapter.Contains( $"<p class='quote {PrintOutputFakeMargins.RightClass}'>Quoted.</p>", StringComparison.Ordinal )
            && prepared.Applied == 7
            && PrintOutputFakeMargins.Css.Contains( "margin-left: 0 !important", StringComparison.Ordinal )
            && PrintLeftBook( book, before ),
            "The output copy did not remove the repeated margins only, or changed the book: " + Book.Decode( bytes ) );
        var brief = await PrintBodyBook( css, "", "<p>One.</p><p>Two.</p>", "sr" );
        Assert.True( await PrintPreparation.PrepareAsync( BookSnapshot.Capture( brief, ct: TestContext.Current.CancellationToken ), profile, ct: TestContext.Current.CancellationToken ) is { Applied: 0 }
            && await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating(), ct: TestContext.Current.CancellationToken ) is { Applied: 0 },
            "A short text or a profile without the setting lost its margins" );
    }

    // Issue #690 (transferred #451 acceptance: "encoding at import with valid declared/auto and override handling, never
    // reinterpret existing Unicode silently ... malformed encodings, unchanged EPUB"): an override reads a misdeclared or
    // undeclared legacy document in the chosen encoding for the print, keeps a Unicode document with a refusal, refuses bytes
    // the chosen encoding cannot hold, and the book and the declared/automatic default stay unchanged.
    [ Fact( DisplayName = "Print reads legacy documents in the profile's input encoding and never reinterprets a Unicode document" ) ]
    public async Task LegacyMarkup()
    {
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        var unicode = await PrintBodyBook( "", "", "<p>Čačak, Šabac i Žabljak.</p>", "sr" );
        var text = Book.Decode( unicode.Resources[ "OEBPS/glava.xhtml" ] );
        var misdeclared = await Legacy( text.Replace( "encoding='utf-8'", "encoding='windows-1252'", StringComparison.Ordinal ) );
        var undeclared = await Legacy( text.Replace( "<?xml version='1.0' encoding='utf-8'?>", "", StringComparison.Ordinal ) );
        var before = ResourceBytes( misdeclared );
        var central = PrintProfileStating( ( PrintInputEncoding.SettingKey, "windows-1250" ) );
        var fixedCopy = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( misdeclared, ct: TestContext.Current.CancellationToken ), central, ct: TestContext.Current.CancellationToken );
        var readCopy = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( undeclared, ct: TestContext.Current.CancellationToken ), central, ct: TestContext.Current.CancellationToken );
        Assert.True( new[] { fixedCopy, readCopy }.All( copy => copy is { Applied: 1, Refusals.IsEmpty: true }
            && copy.Book.TryGetResource( "OEBPS/glava.xhtml", out var bytes )
            && Book.Decode( bytes ).Contains( "<p>Čačak, Šabac i Žabljak.</p>", StringComparison.Ordinal ) )
            && PrintLeftBook( misdeclared, before ),
            "A legacy document was not read in the chosen encoding, or the book changed" );
        var kept = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( unicode, ct: TestContext.Current.CancellationToken ), central, ct: TestContext.Current.CancellationToken );
        var refused = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( misdeclared, ct: TestContext.Current.CancellationToken ), PrintProfileStating( ( PrintInputEncoding.SettingKey, "utf-8" ) ), ct: TestContext.Current.CancellationToken );
        var declared = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( misdeclared, ct: TestContext.Current.CancellationToken ), PrintProfileStating(), ct: TestContext.Current.CancellationToken );
        Assert.True( kept.Refusals.SequenceEqual( [ ErrorText.Format( PrintText.PrintEncodingKeptUnicode, "OEBPS/glava.xhtml", "windows-1250" ) ] )
            && kept.Book.TryGetResource( "OEBPS/glava.xhtml", out var unchanged )
            && unchanged.SequenceEqual( unicode.Resources[ "OEBPS/glava.xhtml" ] )
            && refused.Refusals.SequenceEqual( [ ErrorText.Format( PrintText.PrintEncodingNotDecodable, "OEBPS/glava.xhtml", "utf-8" ) ] )
            && declared is { Applied: 0 }
            && declared.Book.TryGetResource( "OEBPS/glava.xhtml", out var asDeclared )
            && asDeclared.SequenceEqual( before[ "OEBPS/glava.xhtml" ] ),
            "A Unicode document was reinterpreted, undecodable bytes were not refused, or the default changed the copy: " + string.Join( " ", kept.Refusals.Concat( refused.Refusals ) ) );
        return;
        async Task<Book> Legacy( string chapter )
        {
            var book = await PrintBodyBook( "", "", "<p>Čačak, Šabac i Žabljak.</p>", "sr" );
            book.Resources[ "OEBPS/glava.xhtml" ] = [ .. Encoding.GetEncoding( 1250 ).GetBytes( chapter ) ];
            return book;
        }
    }

    // Issue #690 (transferred #451/#452 acceptance: "output-only by default", "structure/output application ... output-copy
    // pipeline; keep originals untouched"; #452 "use evidence and context rather than unconditional guess"): the print applies
    // the profile's punctuation style, Serbian transliteration and heuristics to the output copy only, applies unattended only
    // the heuristic proposals of high confidence, says how many it left for the review, and leaves the book unchanged.
    [ Fact( DisplayName = "Print applies the profile's normalizations and confident heuristics to the output copy only and reports what it left for review" ) ]
    public async Task PreparationProfile()
    {
        var ( book, before, prepared, chapter ) = await PreparedChapterCopy( PreparedChapter, ( "punctuation", "plain-punctuation" ), ( "transliterate", "serbian-cyrillic-latin" ), ( "heuristics", true ), ( "sceneReplacement", "⁂" ) );
        Assert.True( chapter.Contains( "<p>\"Noć je bila tamna...\"</p>", StringComparison.Ordinal )
            && chapter.Contains( "<p>⁂</p>", StringComparison.Ordinal )
            && chapter.Contains( "<p>~</p>", StringComparison.Ordinal )
            && prepared is { LeftForReview: > 0, Applied: >= 3, Refusals.IsEmpty: true },
            "The output copy was not normalized, or a weak heuristic proposal was applied unattended: " + chapter );
        Assert.True( await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating(), ct: TestContext.Current.CancellationToken ) is { Applied: 0, LeftForReview: 0 } untouched
            && untouched.Book.TryGetResource( "OEBPS/glava.xhtml", out var kept )
            && kept.SequenceEqual( before[ "OEBPS/glava.xhtml" ] ),
            "A profile without preparation steps changed the output copy" );
        // Owner decision of 2026-12-10 on #690: the output copy gets typed indents as a direct formatting class, never inline.
        var indented = await PrintBodyBook( "", "", "<p>&#160;&#160;&#160;&#160;One line.</p>\n<p>&#160;&#160;&#160;&#160;Another line.</p>", "sr" );
        var indentedBefore = ResourceBytes( indented );
        var copy = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( indented, ct: TestContext.Current.CancellationToken ), PrintProfileStating( ( "heuristics", true ) ), ct: TestContext.Current.CancellationToken );
        Assert.True( copy.Book.TryGetResource( "OEBPS/glava.xhtml", out var indentedBytes )
            && Book.Decode( indentedBytes ) is var indentedChapter
            && !indentedChapter.Contains( "&#160;", StringComparison.Ordinal )
            && !indentedChapter.Contains( " style=", StringComparison.Ordinal )
            && indentedChapter.Split( "<p class=" ).Length == 3
            && copy.Book.TryGetResource( "OEBPS/Styles/bookproof-overrides.css", out var css )
            && Book.Decode( css ).Contains( "text-indent: 1em", StringComparison.Ordinal )
            && copy.Refusals.IsEmpty
            && PrintLeftBook( indented, indentedBefore ),
            "The output copy did not give typed indents a direct formatting class, or changed the book: " + Book.Decode( indentedBytes ) );
        var output = await PrintOnA6( book, PrintProfileStating( ( "punctuation", "plain-punctuation" ), ( "transliterate", "serbian-cyrillic-latin" ), ( "heuristics", true ), ( "sceneReplacement", "⁂" ) ) );
        Assert.True( output.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.PreparationLeftForReview
            && finding.Message == ErrorText.Format( PrintText.PrintPreparationLeftForReview, prepared.LeftForReview ) )
            && string.Join( " ", PdfPageTexts( output ) ).Contains( "Noć je bila tamna", StringComparison.Ordinal )
            && PrintLeftBook( book, before ),
            "The print did not use the prepared copy, did not report what it left for review, or changed the book" );
    }

    // Issue #444 (ordered profile rules and output verification): imported rules operate on the same isolated
    // sources in profile order, so the renamed paragraph receives the CSS and the second text rule reads the first.
    [ Fact( DisplayName = "Imported print rules transform chapter text, tags and styles in order without editing the EPUB" ) ]
    public async Task ImportedRules()
    {
        var book = await PrintBodyBook( "", "", "<p class='target'>Starting phrase</p><h2>Control</h2>" );
        var before = ResourceBytes( book );
        var stored = PrintProfiles.WithRules( PrintProfileStating( ( "sourceCss", true ) ),
            [ new( PrintRuleKind.Text, true, "Starting", "intermediate" ),
                new( PrintRuleKind.Html, true, "p.target", "h2" ),
                new( PrintRuleKind.Text, true, @"intermediate (\w+)", "$1 Final", true ),
                new( PrintRuleKind.Css, true, "h2.target", "text-align: right" ),
                new( PrintRuleKind.Text, false, "Final", "Hidden" ) ] );
        var profile = PrintProfileFile.Parse( PrintProfileFile.Serialize( stored ) );
        var prepared = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), profile, ct: TestContext.Current.CancellationToken );
        Assert.True( prepared.Refusals.IsEmpty && prepared.Applied >= 4, "The output copy did not apply every enabled imported rule" );
        Assert.True( prepared.Book.TryGetResource( PrintStyleChapter, out var chapter )
            && Book.Decode( chapter ) is var source
            && source.Contains( "<h2 class='target'", StringComparison.Ordinal )
            && source.Contains( "text-align: right", StringComparison.Ordinal )
            && source.Contains( ">phrase Final</h2>", StringComparison.Ordinal ),
            "The CSS selector did not see the renamed element or the regex did not see the earlier text change" );
        var output = await PrintOnA6( book, profile );
        var runs = output.Layout.Pages.SelectMany( page => page.TextRuns ).ToArray();
        Assert.True( runs.First( run => run.Text.Contains( "Final", StringComparison.Ordinal ) ).Bounds.Left > runs.First( run => run.Text.Contains( "Control", StringComparison.Ordinal ) ).Bounds.Left + 20,
            "The print did not use the profile rule's right alignment" );
        Assert.True( PdfPageTexts( output ).Any( page => page.Contains( "phrase Final", StringComparison.Ordinal ) ), "The PDF did not use the transformed wording" );
        Assert.True( PrintLeftBook( book, before ), "The print rules changed a source resource in the book" );
    }

    // Issue #444 (field-level refusal): unsafe HTML, incompatible CSS and selectors marked as regex are refused
    // individually in print diagnostics, while a later valid rule can still change the output copy.
    [ Fact( DisplayName = "Refused print rules are reported and do not block later compatible rules" ) ]
    public async Task RefusedRules()
    {
        var book = await PrintBodyBook( "", "", "<p>Before.</p>" );
        var profile = PrintProfiles.WithRules( PrintProfileStating(),
            [ new( PrintRuleKind.Html, true, "p", "script" ),
                new( PrintRuleKind.Css, true, "p", "text-align: right" ),
                new( PrintRuleKind.Html, true, "p", "h2", Regex: true ),
                new( PrintRuleKind.Css, true, "p", "font-weight: bold", Regex: true ),
                new( PrintRuleKind.Text, true, "Before", "After" ) ] );
        var output = await PrintOnA6( book, profile );
        var firstName = ErrorText.Format( PrintText.PrintPreparationRuleName, 1 );
        string[] expected = [ ErrorText.Format( PrintText.PrintPreparationRuleNotApplied, 1, ErrorText.Format( PreparationText.HtmlRuleOperationNotValid, firstName ) ),
            ErrorText.Format( PrintText.PrintPreparationRuleNotApplied, 2, PrintText.PrintPreparationCssRuleNeedsInlineStyles ),
            ErrorText.Format( PrintText.PrintPreparationRuleNotApplied, 3, PrintText.PrintPreparationRegexNeedsTextRule ),
            ErrorText.Format( PrintText.PrintPreparationRuleNotApplied, 4, PrintText.PrintPreparationRegexNeedsTextRule ) ];
        var refusals = output.Layout.Findings.Where( finding => finding.Kind == PrintFindingKind.PreparationNotApplied );
        Assert.True( refusals.Select( finding => finding.Message ).SequenceEqual( expected ), "The unsafe or incompatible rule was silently skipped" );
        Assert.True( string.Join( " ", PdfPageTexts( output ) ).Contains( "After.", StringComparison.Ordinal ), "A refused rule blocked a later valid rule" );
    }

    // Issue #444: an unreadable chapter is reported without blocking the other chapters' output-only rules.
    [ Fact( DisplayName = "Print preparation keeps going when a spine document has an unreadable encoding" ) ]
    public async Task PreparationIsolation()
    {
        var book = await PrintContentsBook( null, "<p>Unreadable.</p>", "<p>Before.</p>" );
        var path = book.Documents[ 0 ].Path;
        var profile = PrintProfiles.WithRules( PrintProfileStating(), [ new( PrintRuleKind.Text, true, "Before", "After" ) ] );
        ImmutableArray<byte>[] invalidSources = [ [ 0xff ], [ .. "<?xml version='1.0' encoding='bookproof-unknown'?><html/>"u8 ] ];
        foreach ( var invalid in invalidSources )
        {
            book.Resources[ path ] = invalid;
            var output = await PrintOnA6( book, profile );
            Assert.True( output.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.MissingDocument
                && finding.DocumentPath == path ), "The unreadable chapter did not appear in print diagnostics" );
            Assert.True( PdfPageTexts( output ).Any( page => page.Contains( "After.", StringComparison.Ordinal ) )
                && book.Resources[ path ].AsSpan().SequenceEqual( invalid.AsSpan() ),
                "The unreadable chapter blocked preparation or its original bytes changed" );
        }
    }

    // Issue #444: a transformed legacy chapter's XML declaration and bytes must agree in the output copy.
    [ Fact( DisplayName = "Print rules rewrite the declared encoding of the changed output copy" ) ]
    public async Task RewriteRules()
    {
        const string legacy = "<?xml version='1.0' encoding='ISO-8859-1'?><html xmlns='http://www.w3.org/1999/xhtml'><head><title>Chapitre</title></head><body><p>Café avant.</p><!-- <?xml encoding='ISO-8859-1'?> --></body></html>";
        var book = await PrintContentsBook( null, "<p>Café avant.</p>" );
        var path = book.Documents[ 0 ].Path;
        book.Resources[ path ] = [ .. Encoding.Latin1.GetBytes( legacy ) ];
        var original = ResourceBytes( book );
        var profile = PrintProfiles.WithRules( PrintProfileStating(), [ new( PrintRuleKind.Text, true, "avant", "après" ) ] );
        var prepared = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), profile, ct: TestContext.Current.CancellationToken );
        Assert.True( prepared.Book.TryGetResource( path, out var changed )
            && Book.Decode( changed ) is var source
            && source.StartsWith( "<?xml version='1.0' encoding='utf-8'?>", StringComparison.Ordinal )
            && source.Contains( "<p>Café après.</p><!-- <?xml encoding='ISO-8859-1'?> -->", StringComparison.Ordinal ),
            "The encoded output copy lost accents or rewrote the author's encoding example" );
        var printed = await PrintOnA6( book, profile );
        Assert.True( PdfPageTexts( printed ).Any( page => page.Contains( "Café après.", StringComparison.Ordinal ) )
            && PrintLeftBook( book, original ), "The PDF did not preserve the prepared French text or printing changed the original bytes" );
    }

    // Issues #444 and #690: broken navigation cannot stop preparation or let a heuristic join away a possible anchor.
    [ Fact( DisplayName = "Print reports unreadable navigation and preserves possible link targets during preparation" ) ]
    public async Task ResourceFindings()
    {
        const string navigation = "OEBPS/nav.xhtml";
        const string anchored = "<p id='next'>continues in the next paragraph.</p>";
        var book = await PrintContentsBook( "<nav epub:type='toc'><ol><li><a href='prva.xhtml'>Chapter</a></li></ol></nav>", "<p>The line runs on and</p>\n" + anchored + "\n" + PreparedChapter );
        book.Resources[ navigation ] = [ .. "<?xml version='1.0' encoding='bookproof-unknown'?><html/>"u8 ];
        var original = ResourceBytes( book );
        var profile = PrintProfileStating( ( "heuristics", true ), ( "unwrap", true ), ( "sceneBreaks", true ), ( "sceneReplacement", "⁂" ), ( "tocPlacement", "beginning" ) );
        var prepared = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), profile, ct: TestContext.Current.CancellationToken );
        var warning = ErrorText.Format( PrintText.PrintPreparationDocumentUnreadable, navigation );
        Assert.True( prepared.Refusals.Contains( warning )
            && prepared.Book.TryGetResource( book.Documents[ 0 ].Path, out var bytes )
            && Book.Decode( bytes ).Contains( anchored, StringComparison.Ordinal )
            && Book.Decode( bytes ).Contains( "<p>⁂</p>", StringComparison.Ordinal ),
            "Unreadable navigation stopped independent preparation or let a heuristic join an anchored paragraph" );
        var printed = await PrintOnA6( book, profile );
        Assert.True( printed.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.PreparationNotApplied
            && finding.Message == warning )
            && PdfPageTexts( printed ).Any( page => page.Contains( "The story goes on.", StringComparison.Ordinal ) )
            && PrintLeftBook( book, original ),
            "The PDF or its warning was lost, or the renderer changed the book" );
    }

    // Shared by the #690 output-copy checks: a Serbian book with the given body, its bytes before printing, the prepared copy
    // under a profile stating the given settings, and the prepared chapter text.
    private static async Task<( Book Book, Dictionary<string, byte[]> Before, PrintPreparationResult Prepared, string Chapter )> PreparedChapterCopy( string body, params ( string Key, object Value )[] settings )
    {
        var book = await PrintBodyBook( "", "", body, "sr" );
        var before = ResourceBytes( book );
        var prepared = await PrintPreparation.PrepareAsync( BookSnapshot.Capture( book, ct: TestContext.Current.CancellationToken ), PrintProfileStating( settings ), ct: TestContext.Current.CancellationToken );
        var chapter = prepared.Book.TryGetResource( "OEBPS/glava.xhtml", out var bytes ) ? Book.Decode( bytes ) : "";
        return ( book, before, prepared, chapter );
    }
}
