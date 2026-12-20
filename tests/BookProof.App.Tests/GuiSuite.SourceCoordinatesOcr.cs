using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private static ReadOnlySpan<byte> PngSignature => [ 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A ];

    // Issue #686 ("OCR fallback for image-only scans"; docs/design/reference-coordinates.md, "OCR for image-only scans (#686)": "The host
    // still has to pass a page renderer and the language choice from its dialog"). The scan is a real PDF whose first page has no text
    // layer. The command offers OCR with the registered engine, a renderer of the scan's own pages and the Tesseract languages of the
    // revision's declared language; the dialog asks for the languages only while OCR would read a page, refuses a list that is not
    // Tesseract codes without importing, leaves the page unread when no language is stated and says so, and reads it in the stated
    // languages as one Undo step. The scan bytes stay as they are, since OCR only reads rendered images of them.
    private void SourceCoordinateOcrChecks() => Test( "Source coordinates read scan pages without a text layer through OCR in the languages the reader states",
        () =>
    {
        ScriptedScanOcr engine = new( string.Join( "\n", CoordinateScanPages[ 0 ] ) );
        var studio = OpenComposedStudio( services => services.AddSingleton<IScanOcr>( engine ) );
        var book = Sample( "revision.epub" );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", CoordinateSource ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        var pdf = TextLayerPdf( [ [], .. CoordinateScanPages[ 1 .. ] ] );
        Pump( studio.LoadLivePdfAsync( pdf, CoordinateScanName ) );
        Pump( () => studio.PdfTextTask );
        var session = studio.Session;

        // The sample revision declares English, so the offered languages are Tesseract's code for it; the renderer answers with a PNG
        // image of a page the scan has and with nothing for a page it has not.
        var workbench = OfferedWorkbench( studio );
        Check( workbench is { ReadsByOcr: true, OcrLanguages: "eng", Ocr.Engine: ScriptedScanOcr }, "The command offered no OCR for a scan page without text: " + workbench.OcrLanguages );
        var rendered = workbench.Ocr!.PageImage( 0, CancellationToken.None );
        var missing = workbench.Ocr.PageImage( CoordinateScanPages.Length, CancellationToken.None );
        Pump( Task.WhenAll( rendered, missing ) );
        Check( rendered.Result is { } image && image.AsSpan().StartsWith( PngSignature ) && missing.Result is null, "The scan page was not rendered as a PNG image" );

        var dialog = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, workbench ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var languages = Find<TextBox>( dialog, "SourceCoordinatesOcrLanguages" );
        var status = Find<TextBlock>( dialog, "SourceCoordinatesStatus" );
        Check( languages is { Text: "eng", IsEffectivelyVisible: true }, "The dialog does not ask for the OCR languages: " + languages.Text );
        Find<TextBox>( dialog, "SourceCoordinatesSchemeName" ).Text = "Kant A";
        Find<TextBox>( dialog, "SourceCoordinatesSchemePrefix" ).Text = "A";
        Click( "SourceCoordinatesDefine" );
        var history = session.HistoryCount;

        // A list that is not Tesseract codes is refused before anything is read or imported.
        languages.Text = "German";
        Import();
        Check( status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesOcrLanguagesUnreadable, "German" ) && engine.Requests.Count == 0 && session.HistoryCount == history,
            "An unreadable language list was not refused: " + status.Text );

        // Without languages the page stays unread, which the status states; the pages with a text layer are imported as before.
        languages.Text = "";
        Import();
        Check( status.Text!.EndsWith( " " + ReferenceUiText.SourceCoordinatesOcrNoLanguages, StringComparison.Ordinal ) && engine.Requests.Count == 0 &&
            session.HistoryCount == history + 1 && Labels().SequenceEqual( [ "341" ] ),
            "Import without OCR languages did not leave the page unread: " + status.Text );

        // In the stated languages OCR reads the rendered page once, and its marker joins the imported ones as one more step.
        languages.Text = "deu+lat";
        Import();
        Check( engine.Requests.SequenceEqual( [ ( true, "deu+lat" ) ] ) && session.HistoryCount == history + 2 &&
            status.Text!.EndsWith( " " + UiText.Format( ReferenceUiText.SourceCoordinatesOcrPages, 1, 0 ), StringComparison.Ordinal ),
            "OCR did not read the page without text in the stated languages: " + status.Text );
        Check( Labels().Order( StringComparer.Ordinal ).SequenceEqual( [ "19", "341" ] ) &&
            session.Project.References.Coordinates.Single( coordinate => coordinate.Label.Values[ 0 ] == "19" ).Provenance?.PdfPage == 1,
            "The marker OCR read was not captured on its scan page: " + string.Join( ", ", Labels() ) );
        Check( session.Project.PdfContent.SequenceEqual( pdf ), "OCR changed the scan bytes" );
        SaveCapture( dialog, "source-coordinates-ocr-dialog.png" );
        dialog.Close();

        // Without an engine that can run, the dialog asks for no languages.
        engine.IsAvailable = false;
        var unavailable = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, OfferedWorkbench( studio ) ) );
        unavailable.Show( studio );
        Check( unavailable.FindControl<TextBox>( "SourceCoordinatesOcrLanguages" ) is null, "OCR languages were asked for although OCR cannot run" );
        unavailable.Close();
        studio.CloseTestSession();
        return;

        void Import()
        {
            Click( "SourceCoordinatesImport" );
            Pump( () => ViewOf<SourceCoordinatesDialog>( dialog ).Importing );
        }

        void Click( string name ) => Find<Button>( dialog, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

        string[] Labels() => [ .. session.Project.References.Coordinates.Select( coordinate => coordinate.Label.Values[ 0 ] ) ];
    } );

    /// <summary>
    /// An OCR engine that reads the same text on every page image and records, for each request, whether the image is a PNG and the
    /// languages it was asked to read in.
    /// </summary>
    private sealed class ScriptedScanOcr( string text ) : IScanOcr
    {
        public bool IsAvailable { get; set; } = true;

        public List<( bool Png, string Languages )> Requests { get; } = [];

        public Task<OcrPage?> RecognizeAsync( ImmutableArray<byte> image, string languages, CancellationToken ct = default )
        {
            Requests.Add( ( image.AsSpan().StartsWith( PngSignature ), languages ) );
            return Task.FromResult<OcrPage?>( new( text, [] ) );
        }
    }
}
