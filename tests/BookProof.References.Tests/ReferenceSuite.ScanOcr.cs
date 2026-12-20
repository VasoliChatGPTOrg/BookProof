using Vipl.BookProof.Core.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 ("OCR fallback for image-only scans", "scan rectangle evidence"; owner decision of 2026-12-18: Tesseract): a scan page with
/// no text layer is read by the Tesseract command-line program through its hOCR output, which also gives every word its box on the page.
/// A page with text keeps it, a page that cannot be read stays empty and is reported, and without Tesseract capture says so.
/// </summary>
public sealed partial class ReferenceSuite
{
    private const string MarkerPageImage = "BookProof.Tests.Ocr.marker-page.png";

    private const string HocrPage = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE html PUBLIC "-//W3C//DTD XHTML 1.0 Transitional//EN" "http://www.w3.org/TR/xhtml1/DTD/xhtml1-transitional.dtd">
        <html xmlns="http://www.w3.org/1999/xhtml"><body>
        <div class="ocr_page" id="page_1" title="image &quot;stdin&quot;; bbox 0 0 1000 2000; ppageno 0">
        <span class="ocr_line" id="line_1_1" title="bbox 100 100 400 140">
        <span class="ocrx_word" id="word_1_1" title="bbox 100 100 160 140; x_wconf 96">12</span></span>
        <span class="ocr_line" id="line_1_2" title="bbox 100 200 900 240">
        <span class="ocrx_word" id="word_1_2" title="bbox 100 200 140 240; x_wconf 91">A</span>
        <span class="ocrx_word" id="word_1_3" title="bbox 150 200 220 240; x_wconf 88">19</span>
        <span class="ocrx_word" id="word_1_4" title="bbox 240 200 400 240">Die</span></span>
        </div></body></html>
        """;

    // hOCR is read without resolving its DTD: lines become lines of text, and every word keeps its box as fractions of the page and its
    // confidence where stated; a document without a page box or words, and one that is not XML, read as nothing rather than as a page.
    [ Fact( DisplayName = "Tesseract hOCR is read into the page text with each word's box as fractions of the page and its confidence" ) ]
    public void HocrWords()
    {
        var page = Assert.IsType<OcrPage>( HocrReader.Read( HocrPage ) );
        Assert.Equal( "12\nA 19 Die", page.Text );
        Assert.Equal( new OcrWord( "19", 0.15, 0.1, 0.07, 0.02, 88 ), page.Words[ 2 ] );
        Assert.Null( page.Words[ 3 ].Confidence );
        Assert.Null( HocrReader.Read( "<html><body><div class=\"ocr_page\" title=\"bbox 0 0 10 10\"></div></body></html>" ) );
        Assert.Null( HocrReader.Read( "not hOCR" ) );
    }

    // Only pages without text are read: a page with a text layer is never sent to OCR, a page the renderer cannot produce or the engine
    // cannot read stays empty and is listed, and the language list must be Tesseract codes.
    [ Fact( DisplayName = "OCR fills only the pages without a text layer and lists the pages it could not read" ) ]
    public async Task OcrFillsEmptyPages()
    {
        var engine = new ScriptedOcr( new Dictionary<int, string>
        {
            [ 10 ] = "13\nA 34l Text"
        } );
        PdfTextLayer layer = new( [ "12\nA 19 Die", "", " ", "" ] );
        var result = await ScanOcrFallback.CompleteAsync( layer,
            ( page, _ ) => Task.FromResult<ImmutableArray<byte>?>( page == 3 ? null : ImmutableArray.Create( ( byte ) ( page * 10 ) ) ),
            engine,
            "deu+lat",
            TestContext.Current.CancellationToken );
        Assert.Equal( [ "12\nA 19 Die", "13\nA 34l Text", " ", "" ], result.Layer.Pages );
        Assert.Equal( [ 10, 20 ], engine.Read );
        Assert.Equal( [ 2, 3 ], result.Unreadable );
        Assert.True( result.Recognized[ 1 ] is { Text: "13\nA 34l Text" } && result.Recognized[ 0 ] is null );
        await Assert.ThrowsAsync<ArgumentException>( () => ScanOcrFallback.CompleteAsync( layer, ( _, _ ) => Task.FromResult<ImmutableArray<byte>?>( null ), engine, "German",
            TestContext.Current.CancellationToken ) );
    }

    // Tesseract is looked up only in system locations, never on PATH, and an engine without the program reads nothing.
    [ Fact( DisplayName = "Tesseract is found only in system locations, and without it no page is read" ) ]
    public async Task TesseractLocation()
    {
        if ( !OperatingSystem.IsWindows() )
        {
            Assert.Equal( "/usr/local/bin/tesseract", TesseractOcr.FindTool( path => path == "/usr/local/bin/tesseract" ) );
        }

        Assert.Null( TesseractOcr.FindTool( _ => false ) );
        var missing = new TesseractOcr( null );
        Assert.False( missing.IsAvailable );
        Assert.Null( await missing.RecognizeAsync( [ 1, 2, 3 ], "eng", TestContext.Current.CancellationToken ) );
    }

    // Capture with OCR: an image-only first page read by OCR yields the same coordinates as the same page with a text layer, the status
    // says how many pages OCR read; without Tesseract an image-only scan is refused with the reason.
    [ Fact( DisplayName = "Scan import reads image-only pages through OCR as it reads a text layer, and says when Tesseract is missing" ) ]
    public async Task OcrScanImport()
    {
        var scan = ScanIdentity( CaptureScanBytes );
        var withText = await ImportedCoordinates( KantScan, null );
        var engine = KantFirstPageOcr();
        var withOcr = await ImportedCoordinates( new( [ "", .. KantScan.Pages[ 1 .. ] ] ),
            new( engine, ( page, _ ) => Task.FromResult<ImmutableArray<byte>?>( page == 0 ? [ 7 ] : null ), "deu" ) );
        Assert.Equal( withText.Coordinates, withOcr.Coordinates );
        Assert.EndsWith( ErrorText.Format( ReferenceUiText.SourceCoordinatesOcrPages, 1, 0 ), withOcr.Status, StringComparison.Ordinal );

        var unavailable = await ImportedCoordinates( new( [ "", "" ] ), new( new TesseractOcr( null ), ( _, _ ) => Task.FromResult<ImmutableArray<byte>?>( null ), "deu" ) );
        Assert.Equal( $"{ReferenceUiText.SourceCoordinatesNoText} {ReferenceUiText.SourceCoordinatesOcrUnavailable}", unavailable.Status );
        return;

        async Task<( ImmutableArray<ReferenceCoordinate> Coordinates, string Status )> ImportedCoordinates( PdfTextLayer layer, ScanOcrSource? ocr )
        {
            var session = new EditingSession( new()
            {
                After = await ReferenceBook()
            } );
            session.ChangeReferences( session.Project.References, CaptureDefinitions() );
            SourceCoordinateWorkbench workbench = new( session, scan, "meiner.pdf", layer, 1 )
            {
                Ocr = ocr
            };
            var status = await workbench.ImportAsync( KantA.Id, ct: TestContext.Current.CancellationToken );
            return ( [ .. session.Project.References.Coordinates.Select( coordinate => coordinate with
            {
                Id = Guid.Empty
            } ) ], status );
        }
    }

    // Issue #686 (docs/design/reference-coordinates.md, "OCR for image-only scans (#686)": the dialog states the language choice). The
    // languages offered for a book come from its declared BCP 47 tag as Tesseract codes: the ISO 639-2 code of the language, Tesseract's
    // own names where it has them, both scripts for Serbian that states none, and nothing for a tag that names no language.
    [ Fact( DisplayName = "The OCR languages offered for a book are the Tesseract codes of its declared language" ) ]
    public void OcrLanguagesOfBook()
    {
        ( string? Declared, string Expected )[] cases =
        [
            ( "de", "deu" ),
            ( "en-GB", "eng" ),
            ( "la", "lat" ),
            ( "el", "ell" ),
            ( "grc", "grc" ),
            ( " DE ", "deu" ),
            ( "sr", "srp+srp_latn" ),
            ( "sr-Latn-RS", "srp_latn" ),
            ( "sr-Cyrl", "srp" ),
            ( "zh-TW", "chi_tra" ),
            ( "zh-Hans", "chi_sim" ),
            ( "nb", "nor" ),
            ( "uz-Cyrl", "uzb_cyrl" ),
            ( "", "" ),
            ( null, "" ),
            ( "x", "" ),
            ( "12", "" )
        ];
        Assert.All( cases,
            item =>
        {
            Assert.Equal( item.Expected, ScanOcrFallback.LanguagesFor( item.Declared ) );
            Assert.True( item.Expected.Length == 0 || ScanOcrFallback.IsLanguageList( item.Expected ) );
        } );
    }

    // Issue #686 (same section: "the language choice from its dialog"). The reader's languages replace the offered ones for this import:
    // a list that is not Tesseract codes refuses the import before any page is read and changes nothing, no languages leave the pages
    // without text unread and the status says so while the text layer is still imported, and OCR is asked for nothing when every page
    // has text or the engine cannot run.
    [ Fact( DisplayName = "Scan import reads pages without text in the languages the reader states and refuses a list that is not Tesseract codes" ) ]
    public async Task OcrLanguageChoice()
    {
        var ct = TestContext.Current.CancellationToken;
        var engine = KantFirstPageOcr();
        var ( session, workbench ) = await OcrWorkbench( new( [ "", .. KantScan.Pages[ 1 .. ] ] ), engine );
        Assert.True( workbench is { ReadsByOcr: true, OcrLanguages: "deu" } );
        var history = session.HistoryCount;

        Assert.Equal( ErrorText.Format( ReferenceUiText.SourceCoordinatesOcrLanguagesUnreadable, "German" ), await RefusedOcrImport( session, workbench, engine, " German " ) );

        Assert.EndsWith( " " + ReferenceUiText.SourceCoordinatesOcrNoLanguages, await workbench.ImportAsync( KantA.Id, " ", ct ), StringComparison.Ordinal );
        var withoutOcr = session.Project.References.Coordinates.Length;
        Assert.True( engine.Read.Count == 0 && session.HistoryCount == history + 1 && withoutOcr > 0 );

        Assert.EndsWith( ErrorText.Format( ReferenceUiText.SourceCoordinatesOcrPages, 1, 0 ), await workbench.ImportAsync( KantA.Id, "deu+lat", ct ), StringComparison.Ordinal );
        Assert.Equal( [ "deu+lat" ], engine.Languages );
        Assert.True( session.HistoryCount == history + 2 && session.Project.References.Coordinates.Length > withoutOcr );

        // Nothing for OCR to read: the unreadable list is not even looked at, since no page would be read in it.
        var ( _, complete ) = await OcrWorkbench( KantScan, engine );
        Assert.False( complete.ReadsByOcr );
        Assert.DoesNotContain( "German", await complete.ImportAsync( KantA.Id, "German", ct ), StringComparison.Ordinal );
        var ( _, unavailable ) = await OcrWorkbench( new( [ "", .. KantScan.Pages[ 1 .. ] ] ), new TesseractOcr( null ) );
        Assert.False( unavailable.ReadsByOcr );
        Assert.Equal( [ 7 ], engine.Read );
    }

    // Issue #686 (docs/design/reference-coordinates.md, "OCR for image-only scans (#686)": a language without trained data is named).
    // Tesseract reads on in the languages it could load when another of the list has no trained data, so the missing ones are named
    // before any page is read and the import changes nothing. An engine that cannot list its languages refuses none beforehand, which
    // OcrLanguageChoice shows with "deu+lat"; the listing is read from what "tesseract --list-langs" prints.
    [ Fact( DisplayName = "Scan import names the OCR languages the engine has no trained data for before it reads a page" ) ]
    public async Task OcrLanguagesWithoutTrainedData()
    {
        var ct = TestContext.Current.CancellationToken;
        var engine = KantFirstPageOcr( [ "deu", "eng", "osd" ] );
        var ( session, workbench ) = await OcrWorkbench( new( [ "", .. KantScan.Pages[ 1 .. ] ] ), engine );
        Assert.Equal( ErrorText.Format( ReferenceUiText.SourceCoordinatesOcrLanguagesMissing, "lat, grc" ), await RefusedOcrImport( session, workbench, engine, "lat+deu+grc+lat" ) );

        await workbench.ImportAsync( KantA.Id, "deu+eng", ct );
        Assert.True( engine.Languages is [ "deu+eng" ] && !session.Project.References.Coordinates.IsEmpty );

        Assert.Equal( [ "deu", "eng", "osd" ],
            TesseractOcr.ListedLanguages( "List of available languages in \"/usr/share/tesseract-ocr/5/tessdata/\" (4):\ndeu\r\neng\nosd\nscript/Latin\n" ) );
        Assert.Empty( TesseractOcr.ListedLanguages( "" ) );
        Assert.Null( await new TesseractOcr( null ).InstalledLanguagesAsync( ct ) );
    }

    /// <summary>
    /// An engine that reads the first page of the Kant scan on the page image whose first byte is 7, with the word boxes of
    /// <see cref="LaidOut"/> when <paramref name="laidOut"/> is set.
    /// </summary>
    private static ScriptedOcr KantFirstPageOcr( ImmutableArray<string>? installed = null, bool laidOut = false ) => new( new Dictionary<int, string>
    {
        [ 7 ] = KantScan.Pages[ 0 ]
    } )
    {
        Installed = installed,
        ReadsWordBoxes = laidOut
    };

    /// <summary>The status of an import in <paramref name="languages"/> that must be refused: no page is read and nothing changes.</summary>
    private static async Task<string> RefusedOcrImport( EditingSession session, SourceCoordinateWorkbench workbench, ScriptedOcr engine, string languages )
    {
        var history = session.HistoryCount;
        var status = await workbench.ImportAsync( KantA.Id, languages, TestContext.Current.CancellationToken );
        Assert.True( engine.Read.Count == 0 && session.HistoryCount == history && session.Project.References.Coordinates.IsEmpty );
        return status;
    }

    /// <summary>
    /// A session with the capture schemes and a workbench over <paramref name="layer"/> whose first page image is the byte 7 and whose
    /// other pages have no image, read by <paramref name="ocr"/> in German unless the import states other languages. The scan's own text
    /// is measured by <paramref name="measure"/>, where one is given.
    /// </summary>
    private static async Task<( EditingSession Session, SourceCoordinateWorkbench Workbench )> OcrWorkbench( PdfTextLayer layer, IScanOcr ocr, ScanTextMeasure? measure = null )
    {
        var opened = new EditingSession( new()
        {
            After = await ReferenceBook()
        } );
        opened.ChangeReferences( opened.Project.References, CaptureDefinitions() );
        return ( opened, new( opened, ScanIdentity( CaptureScanBytes ), "meiner.pdf", layer, 1 )
        {
            Ocr = new( ocr, ( page, _ ) => Task.FromResult<ImmutableArray<byte>?>( page == 0 ? [ 7 ] : null ), "deu" ),
            TextRegions = measure
        } );
    }

    // A real Tesseract run where the program is installed: bytes that are no image make the program fail, which the engine reports as an
    // unread page instead of throwing. Skipped where Tesseract is absent; the module's own CI job installs it (module.yml).
    // #686 ("OCR fallback for image-only scans", "scan rectangle evidence"; a language without trained data is named): the program
    // also lists its trained data as language codes, and reads the fixture page image (Fixtures/Ocr/marker-page.png, two lines of serif
    // print: "[A 12] Die menschliche Vernunft" and "[B 26] ihrer Erkenntnisse") from its standard input into words with their boxes.
    [ Fact( DisplayName = "An installed Tesseract reports an unreadable image as an unread page, lists its languages and reads a page image into words" ) ]
    public async Task InstalledTesseract()
    {
        var ct = TestContext.Current.CancellationToken;
        var engine = TesseractOcr.Installed();
        Assert.SkipUnless( engine.IsAvailable, "Tesseract is not installed in a system location." );
        Assert.Null( await engine.RecognizeAsync( [ 0, 1, 2 ], "eng", ct ) );

        var installed = await engine.InstalledLanguagesAsync( ct );
        Assert.NotNull( installed );
        Assert.All( installed.Value, language => Assert.True( ScanOcrFallback.IsLanguage( language ) ) );
        Assert.SkipUnless( installed.Value.Contains( "eng" ), "Tesseract has no English trained data." );

        await using var stream = typeof( ReferenceSuite ).Assembly.GetManifestResourceStream( MarkerPageImage ) ?? throw new InvalidOperationException( MarkerPageImage );
        await using var image = new MemoryStream();
        await stream.CopyToAsync( image, ct );
        var page = await engine.RecognizeAsync( [ .. image.ToArray() ], "eng", ct );
        Assert.NotNull( page );
        Assert.Equal( 2, page.Text.Split( '\n' ).Length );
        Assert.StartsWith( "[A 12] Die menschliche Vernunft", page.Text, StringComparison.Ordinal );

        // "Vernunft" ends the first line: right of the middle, in the upper half, about a fifth of the page wide.
        var word = Assert.Single( page.Words, word => word.Text == "Vernunft" );
        Assert.True( word is { Left: > 0.5 and < 0.7, Top: > 0.1 and < 0.4, Width: > 0.15 and < 0.25, Height: > 0.05 and < 0.25 } );
    }

    /// <summary>An OCR engine that answers from a table keyed by the first byte of the page image and records the pages it was asked to read.</summary>
    private sealed class ScriptedOcr( IReadOnlyDictionary<int, string> pages ) : IScanOcr
    {
        public List<int> Read { get; } = [];

        /// <summary>The languages each read was asked for, in order.</summary>
        public List<string> Languages { get; } = [];

        /// <summary>The languages the engine says it has trained data for; null when it cannot say.</summary>
        public ImmutableArray<string>? Installed { get; init; }

        /// <summary>Whether a page is read with the word boxes of <see cref="LaidOut"/> instead of without words.</summary>
        public bool ReadsWordBoxes { get; init; }

        public bool IsAvailable => true;

        public Task<ImmutableArray<string>?> InstalledLanguagesAsync( CancellationToken ct = default ) => Task.FromResult( Installed );

        public Task<OcrPage?> RecognizeAsync( ImmutableArray<byte> image, string languages, CancellationToken ct = default )
        {
            Read.Add( image[ 0 ] );
            Languages.Add( languages );
            return Task.FromResult( !pages.TryGetValue( image[ 0 ], out var text ) ? null : ReadsWordBoxes ? LaidOut( text ) : new OcrPage( text, [] ) );
        }
    }
}
