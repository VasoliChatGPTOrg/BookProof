using Avalonia.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    private static ReadOnlySpan<byte> PngSignature => [ 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A ];

    // Issue #686 ("OCR fallback for image-only scans"; docs/design/reference-coordinates.md, "OCR for image-only scans (#686)": "The host
    // still has to pass a page renderer and the language choice from its dialog"). The scan is a real PDF whose first page has no text
    // layer. The command offers OCR with the registered engine, a renderer of the scan's own pages and the Tesseract languages of the
    // revision's declared language; the dialog asks for the languages only while OCR would read a page, refuses a list that is not
    // Tesseract codes without importing, leaves the page unread when no language is stated and says so, and reads it in the stated
    // languages as one Undo step. The scan bytes stay as they are, since OCR only reads rendered images of them.
    [ AvaloniaFact( DisplayName = "Source coordinates read scan pages without a text layer through OCR in the languages the reader states" ) ]
    public void SourceCoordinateOcrChecks()
    {
        ScriptedScanOcr engine = new( string.Join( "\n", CoordinateScanPages[ 0 ] ) );
        var pdf = TextLayerPdf( [ [], .. CoordinateScanPages[ 1 .. ] ] );
        var studio = OpenCoordinateScan( pdf, engine );
        var session = studio.Session;

        // The sample revision declares English, so the offered languages are Tesseract's code for it; the renderer answers with a PNG
        // image of a page the scan has and with nothing for a page it has not.
        var workbench = OfferedWorkbench( studio );
        Assert.True( workbench is { ReadsByOcr: true, OcrLanguages: "eng", Ocr.Engine: ScriptedScanOcr }, "The command offered no OCR for a scan page without text: " + workbench.OcrLanguages );
        var rendered = workbench.Ocr!.PageImage( 0, CancellationToken.None );
        var missing = workbench.Ocr.PageImage( CoordinateScanPages.Length, CancellationToken.None );
        Pump( Task.WhenAll( rendered, missing ) );
        Assert.True( rendered.Result is { } image && image.AsSpan().StartsWith( PngSignature ) && missing.Result is null, "The scan page was not rendered as a PNG image" );

        var dialog = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, workbench ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var languages = Find<TextBox>( dialog, "SourceCoordinatesOcrLanguages" );
        var status = Find<TextBlock>( dialog, "SourceCoordinatesStatus" );
        Assert.True( languages is { Text: "eng", IsEffectivelyVisible: true }, "The dialog does not ask for the OCR languages: " + languages.Text );
        DefineCoordinateScheme( dialog, "Kant A", "A" );
        var history = session.HistoryCount;

        // A list that is not Tesseract codes is refused before anything is read or imported.
        languages.Text = "German";
        ImportCoordinates( dialog );
        Assert.True( status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesOcrLanguagesUnreadable, "German" ) && engine.Requests.Count == 0 && session.HistoryCount == history,
            "An unreadable language list was not refused: " + status.Text );

        // Without languages the page stays unread, which the status states; the pages with a text layer are imported as before.
        languages.Text = "";
        ImportCoordinates( dialog );
        Assert.True( status.Text!.EndsWith( " " + ReferenceUiText.SourceCoordinatesOcrNoLanguages, StringComparison.Ordinal ) && engine.Requests.Count == 0 &&
            session.HistoryCount == history + 1 && Labels().SequenceEqual( [ "341" ] ),
            "Import without OCR languages did not leave the page unread: " + status.Text );

        // In the stated languages OCR reads the rendered page once, and its marker joins the imported ones as one more step.
        languages.Text = "deu+lat";
        ImportCoordinates( dialog );
        Assert.True( engine.Requests.SequenceEqual( [ ( true, "deu+lat" ) ] ) && session.HistoryCount == history + 2 &&
            status.Text!.EndsWith( " " + UiText.Format( ReferenceUiText.SourceCoordinatesOcrPages, 1, 0 ), StringComparison.Ordinal ),
            "OCR did not read the page without text in the stated languages: " + status.Text );
        Assert.True( Labels().Order( StringComparer.Ordinal ).SequenceEqual( [ "19", "341" ] ) &&
            session.Project.References.Coordinates.Single( coordinate => coordinate.Label.Values[ 0 ] == "19" ).Provenance?.PdfPage == 1,
            "The marker OCR read was not captured on its scan page: " + string.Join( ", ", Labels() ) );
        Assert.True( session.Project.PdfContent.SequenceEqual( pdf ), "OCR changed the scan bytes" );
        SaveCapture( dialog, "source-coordinates-ocr-dialog.png" );
        dialog.Close();

        // Without an engine that can run, the dialog asks for no languages.
        engine.IsAvailable = false;
        var unavailable = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, OfferedWorkbench( studio ) ) );
        unavailable.Show( studio );
        Assert.True( unavailable.FindControl<TextBox>( "SourceCoordinatesOcrLanguages" ) is null, "OCR languages were asked for although OCR cannot run" );
        unavailable.Close();
        studio.CloseTestSession();
        return;

        string[] Labels() => [ .. session.Project.References.Coordinates.Select( coordinate => coordinate.Label.Values[ 0 ] ) ];
    }

    // Issue #686 ("Implement scan rectangle evidence"; docs/design/reference-coordinates.md, "Scan rectangle evidence (#686)"). The
    // scan is a real PDF whose second page has no text layer; OCR reads it with a box for every word. The label read there records the
    // rectangle of its words, and choosing it in the dialog opens its scan page with that rectangle marked in the scan view, as an
    // outline that is only shown: no Undo step, no change to the scan bytes or the manual reference rectangle. The mark goes with the
    // page, so another page, and the same page opened again, show none.
    [ AvaloniaFact( DisplayName = "Source coordinates mark the rectangle where OCR read a label on its scan page" ) ]
    public void SourceCoordinateRegionChecks()
    {
        ScriptedScanOcr engine = new( string.Join( "\n", CoordinateScanPages[ 1 ] ) )
        {
            Words = [ new( "13", 0.45, 0.05, 0.05, 0.02, null ),
                new( "A", 0.1, 0.12, 0.02, 0.02, null ),
                new( "34l", 0.13, 0.12, 0.05, 0.02, null ),
                .. CoordinateScanPages[ 1 ][ 1 ].Split( ' ' ).Skip( 2 ).Select( ( word, index ) => new OcrWord( word, 0.2 + 0.06 * index, 0.12, 0.05, 0.02, null ) ) ]
        };
        var pdf = TextLayerPdf( [ CoordinateScanPages[ 0 ], [], .. CoordinateScanPages[ 2 .. ] ] );
        var studio = OpenCoordinateScan( pdf, engine );
        var session = studio.Session;
        var workbench = KantAImported( studio, "eng" );
        var target = session.Project.References.Coordinates.Single( coordinate => coordinate.Provenance?.PdfPage == 2 );
        ReferenceScanRegion expected = new( 0.1, 0.12, 0.08, 0.02 );
        Assert.True( target.Provenance?.Region == expected, "The label OCR read did not record the rectangle of its words: " + target.Provenance?.Region );
        // Until labels read from a text layer got a rectangle too (#686, the same section; SourceCoordinateTextRegionChecks), this
        // check also held that the label of page 1, which has text of its own, records none. It now records the one measured in that
        // text, and OCR's word boxes still give only the rectangle of the page OCR read.
        Assert.True( session.Project.References.Coordinates.Single( coordinate => coordinate.Provenance?.PdfPage == 1 ).Provenance?.Region is { } own && own != expected,
            "The label of the page with its own text was not measured in that text" );
        Assert.True( workbench.Rows( target.Scheme ).Single( row => row.State.Coordinate.Id == target.Id ).Text.Contains( ReferenceUiText.SourceCoordinatesRegion, StringComparison.Ordinal ),
            "The label's row does not state its recorded rectangle" );
        Execute( studio, "three-way", "sync-manual" );
        studio.UpdateLayout();
        var history = session.HistoryCount;
        Assert.True( session.Project.PdfPage == 1 && Image() is { LabelEvidence: null }, "A rectangle was marked before a label was shown" );

        OfferedWorkbench( studio, target.Id );
        studio.UpdateLayout();
        var image = Image();
        var bounds = image.LabelEvidenceBounds;
        Assert.True( session.Project.PdfPage == 2 && image.LabelEvidence == new Rect( expected.Left, expected.Top, expected.Width, expected.Height ),
            "The label's scan page was not opened with its rectangle: " + image.LabelEvidence );
        Assert.True( bounds is { Width: > 0, Height: > 0 } && new Rect( image.Bounds.Size ).Contains( bounds ) &&
            Math.Abs( bounds.X - expected.Left * image.Bounds.Width ) < 0.5 && Math.Abs( bounds.Width - expected.Width * image.Bounds.Width ) < 0.5,
            "The rectangle is not drawn where the label stands on the page: " + bounds );
        Assert.True( image.Region is null && session.Project.PdfRegions.Count == 0 && session.HistoryCount == history && session.Project.PdfContent.SequenceEqual( pdf ),
            "Showing the rectangle changed the project" );
        Assert.True( AutomationProperties.GetHelpText( image )?.Contains( PdfEvidenceText.PdfLabelEvidenceHelp, StringComparison.Ordinal ), "The scan view does not describe the marked rectangle" );
        SaveCapture( studio, "source-coordinates-scan-rectangle.png" );

        Execute( studio, "pdf-previous" );
        Assert.True( session.Project.PdfPage == 1 && Image() is { LabelEvidence: null }, "The rectangle stayed on another page" );
        Execute( studio, "pdf-next" );
        Assert.True( session.Project.PdfPage == 2 && Image() is { LabelEvidence: null }, "The rectangle returned without the label being shown again" );
        studio.CloseTestSession();
        return;

        PdfReferenceImage Image() => studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
    }

    // Issue #686 (docs/design/reference-coordinates.md, "Scan rectangle evidence (#686)", labels read from a text layer). The scan is a
    // real PDF with a text layer on every page, set in Helvetica at 11 points from (56, 760) on a page of 612 by 792 points with 16
    // points between baselines. Import measures each label in the scan's own bytes: "A 19" starts the second line of page 1, so its
    // rectangle starts at the left margin, is as wide as its four advances and stands on the second baseline. Choosing the label marks
    // that rectangle on its scan page, and no OCR engine takes part.
    [ AvaloniaFact( DisplayName = "Source coordinates mark the rectangle of a label read from the scan's text layer" ) ]
    public void SourceCoordinateTextRegionChecks()
    {
        var pdf = TextLayerPdf( CoordinateScanPages );
        var studio = OpenCoordinateScan( pdf );
        var session = studio.Session;
        var workbench = KantAImported( studio );
        var regions = session.Project.References.Coordinates.ToDictionary( coordinate => coordinate.Provenance?.PdfPage ?? 0, coordinate => coordinate.Provenance?.Region );
        Assert.True( regions.Keys.Order().SequenceEqual( [ 1, 2 ] ) && regions.Values.All( region => region is not null ), "A label read from the text layer has no rectangle" );

        // Helvetica advances in thousandths of the font size: A 667, a space 278, a digit 556; a capital is 718 high.
        const double points = 11 / 1000.0;
        const double glyphTolerance = 2 / 612.0;
        var first = regions[ 1 ]!;
        Assert.True( Math.Abs( first.Left - 56 / 612.0 ) < glyphTolerance && Math.Abs( first.Width - ( 667 + 278 + 556 + 556 ) * points / 612 ) < glyphTolerance &&
            Math.Abs( first.Top - ( 792 - 744 - 718 * points ) / 792 ) < glyphTolerance && Math.Abs( first.Top + first.Height - ( 792 - 744 ) / 792.0 ) < glyphTolerance,
            "The rectangle is not where \"A 19\" is set on its page: " + first );
        Assert.True( regions[ 2 ] is { } second && Math.Abs( second.Top - first.Top ) < glyphTolerance && second.Width > first.Width, "\"A 34l\" was not measured on its own page: " + regions[ 2 ] );
        Assert.True( workbench.Rows( workbench.Schemes.Single().Id ).All( row => row.Text.Contains( ReferenceUiText.SourceCoordinatesRegion, StringComparison.Ordinal ) ),
            "A label's row does not state its recorded rectangle" );

        Execute( studio, "three-way", "sync-manual" );
        studio.UpdateLayout();
        var history = session.HistoryCount;
        var target = session.Project.References.Coordinates.Single( coordinate => coordinate.Provenance?.PdfPage == 2 );
        OfferedWorkbench( studio, target.Id );
        studio.UpdateLayout();
        var image = studio.EditorHost.GetVisualDescendants().OfType<PdfReferenceImage>().Single();
        var shown = regions[ 2 ]!;
        Assert.True( session.Project.PdfPage == 2 && image.LabelEvidence == new Rect( shown.Left, shown.Top, shown.Width, shown.Height ),
            "The label's scan page was not opened with its rectangle: " + image.LabelEvidence );
        Assert.True( image.LabelEvidenceBounds is { Width: > 0, Height: > 0 } bounds && new Rect( image.Bounds.Size ).Contains( bounds ), "The rectangle is not drawn on the page" );
        Assert.True( session.HistoryCount == history && session.Project.PdfContent.SequenceEqual( pdf ), "Showing the rectangle changed the project" );
        SaveCapture( studio, "source-coordinates-text-rectangle.png" );
    }

    /// <summary>
    /// The fixture revision in a studio composed with <paramref name="engine"/> as its OCR engine, with the scan loaded and its text
    /// layer read.
    /// </summary>
    private StudioWindow OpenCoordinateScan( byte[] pdf, IScanOcr engine )
    {
        var studio = OpenComposedStudio( services => services.AddSingleton( engine ) );
        var book = Sample( "revision.epub" );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", CoordinateSource ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        Pump( studio.LoadLivePdfAsync( pdf, CoordinateScanName ) );
        Pump( studio.WhenIdleAsync() );
        return studio;
    }

    /// <summary>
    /// An OCR engine that reads the same text, with the same word boxes, on every page image and records, for each request, whether the
    /// image is a PNG and the languages it was asked to read in.
    /// </summary>
    private sealed class ScriptedScanOcr( string text ) : IScanOcr
    {
        public bool IsAvailable { get; set; } = true;

        public ImmutableArray<OcrWord> Words { get; init; } = [];

        public List<( bool Png, string Languages )> Requests { get; } = [];

        Task<ImmutableArray<string>?> IScanOcr.InstalledLanguagesAsync( CancellationToken ct ) =>
            ct.IsCancellationRequested ? Task.FromCanceled<ImmutableArray<string>?>( ct ) : Task.FromResult<ImmutableArray<string>?>( null );

        public Task<OcrPage?> RecognizeAsync( ImmutableArray<byte> image, string languages, CancellationToken ct = default )
        {
            Requests.Add( ( image.AsSpan().StartsWith( PngSignature ), languages ) );
            return Task.FromResult<OcrPage?>( new( text, Words ) );
        }
    }
}
