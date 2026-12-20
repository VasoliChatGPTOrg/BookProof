using System.Globalization;
using System.Text;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private const string CoordinateScanName = "kant-scan.pdf";

    /// <summary>The revision of the #607 fixture: three passages with IDs that the scan's markers stand before.</summary>
    private const string CoordinateSource = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Kritik</title></head><body>" +
        "<p id='k1'>The transcendental aesthetic is the science of all principles of sensibility.</p>" +
        "<p id='k2'>Of the paralogisms of pure reason in the first edition only.</p>" +
        "<p id='k3'>Refutation of idealism only in the second edition.</p></body></html>";

    /// <summary>
    /// The scan of the #607 fixture, one line array per physical page: printed page numbers 12 to 16 as headers, A19 and B33 side by side,
    /// the OCR misread A 34l, B274, the ambiguous B 27S between B274 and B277, and two pages whose text the revision does not contain.
    /// </summary>
    private static readonly string[][] CoordinateScanPages =
    [
        [ "12", "A 19 B 33 The transcendental aesthetic is the science of all principles of sensibility." ],
        [ "13", "A 34l Of the paralogisms of pure reason in the first edition only." ],
        [ "14", "B 274 Refutation of idealism only in the second edition." ],
        [ "15", "B 27S A page that the revision does not contain at all." ],
        [ "16", "B 277 Another page without any counterpart in the book." ]
    ];

    /// <summary>
    /// A real PDF whose pages carry these lines as a text layer in the standard Helvetica font, so PDFium reads them as it reads an OCR
    /// layer. Only ASCII text is written.
    /// </summary>
    private static byte[] TextLayerPdf( string[][] pages )
    {
        List<string> objects = [ "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [ {string.Join( " ", pages.Select( ( _, index ) => $"{4 + index * 2} 0 R" ) )} ] /Count {pages.Length} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>" ];
        for ( var index = 0; index < pages.Length; index ++ )
        {
            var lines = string.Concat( pages[ index ].Select( line => $"({line.Replace( "\\", @"\\" ).Replace( "(", "\\(" ).Replace( ")", "\\)" )}) Tj T* " ) );
            var content = $"BT /F1 11 Tf 16 TL 56 760 Td {lines}ET";
            objects.Add( $"<< /Type /Page /Parent 2 0 R /MediaBox [ 0 0 612 792 ] /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + index * 2} 0 R >>" );
            objects.Add( $"<< /Length {content.Length} >>\nstream\n{content}\nendstream" );
        }

        var pdf = new StringBuilder( "%PDF-1.4\n" );
        List<int> offsets = [];
        for ( var index = 0; index < objects.Count; index ++ )
        {
            offsets.Add( pdf.Length );
            pdf.Append( CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{objects[ index ]}\nendobj\n" );
        }

        var table = pdf.Length;
        pdf.Append( CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n" );
        offsets.ForEach( offset => pdf.Append( CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n" ) );
        pdf.Append( CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n" );
        return Encoding.ASCII.GetBytes( pdf.ToString() );
    }

    /// <summary>The fixture revision with the fixture scan loaded and its text layer read.</summary>
    private StudioWindow OpenCoordinateScan( byte[] pdf )
    {
        var studio = OpenRevisionSource( CoordinateSource );
        Pump( studio.LoadLivePdfAsync( pdf, CoordinateScanName ) );
        Pump( () => studio.PdfTextTask );
        return studio;
    }

    /// <summary>The workbench the command offers, captured from a dialog answer that closes at once.</summary>
    private static SourceCoordinateWorkbench OfferedWorkbench( StudioWindow studio, Guid? show = null )
    {
        SourceCoordinateWorkbench? offered = null;
        studio.DialogAnswers.SourceCoordinates = workbench =>
        {
            offered = workbench;
            return Task.FromResult( show );
        };
        Execute( studio, "source-coordinates" );
        return offered ?? throw new InvalidOperationException( "The source coordinates command offered no workbench" );
    }

    /// <summary>The workbench the command offers, after it defined the Kant A scheme and imported that scheme's markers from the scan.</summary>
    private static SourceCoordinateWorkbench KantAImported( StudioWindow studio, string? ocrLanguages = null )
    {
        var workbench = OfferedWorkbench( studio );
        workbench.Define( "Kant A", "A" );
        Pump( workbench.ImportAsync( workbench.Schemes.Single().Id, ocrLanguages ) );
        return workbench;
    }

    // #659 and #607 (5d2cdbfe, ef8aa00c). Switching to the PDF page can trigger a
    // synchronous project edit. A removed coordinate must never select its old anchor.
    private void RetiredCoordinateChecks() => Test( "Source coordinates stop before selecting a marker removed during PDF navigation",
        () =>
    {
        var studio = OpenCoordinateScan( TextLayerPdf( CoordinateScanPages ) );
        var workbench = KantAImported( studio );
        var session = studio.Session;
        var library = session.Project.References;
        var target = library.Coordinates.Single( coordinate => coordinate.Provenance?.PdfPage == 2 );
        const string selected = "transcendental";
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", selected, 0 );
        editor.Select( editor.CaretOffset, selected.Length );
        Check( session.Project.PdfPage == 1 && editor.SelectedText == selected && selected != target.Anchor!.Text );
        using var subscription = session.ObserveChanges( deliver => deliver(),
            current =>
        {
            if ( current.Project.PdfPage != 2 || !ReferenceEquals( current.Project.References, library ) )
                return;
            current.ChangeReferences( library, library with
            {
                Coordinates = library.Coordinates.Remove( target )
            } );
        } );
        OfferedWorkbench( studio, target.Id );
        Check( session.Project.PdfPage == 2 && !session.Project.References.Coordinates.Contains( target ) );
        Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText == selected );
        Check( studio.GlobalStatus.Text == ReferenceUiText.SourceCoordinatesContextChanged );
        studio.CloseTestSession();
    } );

    // Issue #607 ("Import or manually assign source markers, retain provenance (edition/source, PDF page vs printed label, exact anchor
    // and evidence), offer explicit verification and correction workflow, distinguish observed from inferred/verified data and preserve
    // missing/ambiguous values. Keep source scan read-only; canonical edit transactions atomic/undoable. Test OCR misread markers ...
    // parallel A/B pagination ... navigation and persistence. Native GUI and actual fixture evidence."): a real PDF text layer is read
    // through PDFium; the native dialog defines A and B schemes, imports their markers, shows observed, misread, uncertain and unplaced
    // labels with PDF and printed pages, verifies, corrects and adds labels as single Undo steps, refuses an unreadable label, and the
    // command opens a chosen coordinate on its scan page and at its anchored text, all without changing the scan bytes.
    private void SourceCoordinatesChecks() => Test( "Source coordinates import scan markers, show their provenance, verify, correct and add labels as Undo steps and open them in the scan and text",
        () =>
    {
        var studio = OpenRevisionSource( CoordinateSource );
        Check( studio.SearchCommandsFor( UiText.SourceCoordinatesTitle ).Single( match => match.Id == "source-coordinates" ).DisabledReason == UiText.OpenAnOriginalPDFFirst,
            "Source coordinates were offered without a scan" );
        studio.CloseTestSession();

        var pdf = TextLayerPdf( CoordinateScanPages );
        studio = OpenCoordinateScan( pdf );
        var session = studio.Session;
        var history = session.HistoryCount;
        var workbench = OfferedWorkbench( studio );
        Check( workbench is { ScanName: CoordinateScanName, Schemes.IsEmpty: true } && session.HistoryCount == history, "Opening the source coordinates changed the project" );

        var dialog = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, workbench ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var schemes = Find<ComboBox>( dialog, "SourceCoordinatesScheme" );
        var list = Find<ListBox>( dialog, "SourceCoordinatesList" );
        var status = Find<TextBlock>( dialog, "SourceCoordinatesStatus" );
        Check( Find<TextBlock>( dialog, "SourceCoordinatesSummary" ).Text == ReferenceUiText.SourceCoordinatesNoScheme && !Find<Button>( dialog, "SourceCoordinatesImport" ).IsEnabled,
            "Without a scheme the dialog does not ask for one" );

        // Two schemes are defined for the scan: A and B, each one Undo step.
        Define( "Kant A", "A" );
        Define( "Kant B", "B" );
        Check( session.HistoryCount == history + 2 && workbench.Schemes.Select( scheme => scheme.Name ).SequenceEqual( [ "Kant A", "Kant B" ] ) &&
            session.Project.References.Sources.Single().Title == CoordinateScanName,
            "Defining the schemes did not record the scan's edition" );

        schemes.SelectedIndex = 0;
        Import();
        Check( status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesImported, CoordinateScanName, 2, 0, 0, 0, 0 ) && session.HistoryCount == history + 3,
            "Importing the A markers was not one step: " + status.Text );
        Check( Rows().SequenceEqual(
            [
                Observed( "A19", 1, "12", UiText.Format( ReferenceUiText.SourceCoordinatesPlaced, "book.xhtml", "The transcendental aesthetic is the science" ) ),
                Observed( "A341", 2, "13", UiText.Format( ReferenceUiText.SourceCoordinatesReadAs, "A 34l" ), UiText.Format( ReferenceUiText.SourceCoordinatesPlaced, "book.xhtml", "Of the paralogisms of pure reason" ) )
            ] ),
            "The A coordinates do not show their certainty, pages, misread evidence and place: " + string.Join( " | ", Rows() ) );

        schemes.SelectedIndex = 1;
        Import();
        Check( status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesImported, CoordinateScanName, 4, 0, 0, 0, 2 ), "Importing the B markers did not report the unplaced ones: " + status.Text );
        var uncertain = Rows()[ 2 ];
        Check( uncertain == string.Join( " · ",
            "B275",
            ReferenceUiText.SourceCoordinatesObserved,
            UiText.Format( ReferenceUiText.SourceCoordinatesAlso, "B278" ),
            UiText.Format( ReferenceUiText.SourceCoordinatesPdfPage, 4 ),
            ReferenceUiText.SourceCoordinatesRegion,
            UiText.Format( ReferenceUiText.SourceCoordinatesPrinted, "15" ),
            UiText.Format( ReferenceUiText.SourceCoordinatesReadAs, "B 27S" ),
            ReferenceUiText.SourceCoordinatesUnplaced ),
            "The ambiguous marker does not show its other reading and missing place: " + uncertain );
        var coordinates = session.Project.References.Coordinates;
        Check( coordinates[ 0 ].Anchor == coordinates[ 2 ].Anchor && coordinates[ 2 ].Provenance is { Scan.Length: 64, Source: not null, Evidence: "B 33" },
            "Parallel A and B markers do not share their passage, or B33 lost its provenance" );

        // Import again: nothing changes and no step is recorded.
        var imported = session.Project.References;
        Import();
        Check( ReferenceEquals( session.Project.References, imported ) && session.HistoryCount == history + 4 &&
            status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesImported, CoordinateScanName, 0, 4, 0, 0, 0 ),
            "Importing the same scan again changed the coordinates: " + status.Text );

        // Verify the uncertain marker, then correct it; an unreadable label is refused with nothing recorded.
        list.SelectedIndex = 2;
        Click( "SourceCoordinatesVerify" );
        Check( Rows()[ 2 ].StartsWith( "B275 · " + ReferenceUiText.SourceCoordinatesVerifiedState, StringComparison.Ordinal ) && !Rows()[ 2 ].Contains( "B278", StringComparison.Ordinal ) &&
            session.HistoryCount == history + 5 && list.SelectedIndex == 2,
            "Verification did not confirm the label and dismiss the other reading" );
        var label = Find<TextBox>( dialog, "SourceCoordinatesLabel" );
        label.Text = "B27x";
        Click( "SourceCoordinatesCorrect" );
        Check( status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesLabelUnreadable, "B27x" ) && session.HistoryCount == history + 5 && label.Text == "B27x",
            "An unreadable correction was recorded or lost the typed label" );
        label.Text = "B278";
        Click( "SourceCoordinatesCorrect" );
        Check( Rows()[ 2 ].StartsWith( "B278 · " + ReferenceUiText.SourceCoordinatesVerifiedState, StringComparison.Ordinal ) && Rows()[ 2 ].Contains( UiText.Format( ReferenceUiText.SourceCoordinatesReadAs, "B 27S" ), StringComparison.Ordinal ),
            "The correction lost the evidence that was read: " + Rows()[ 2 ] );

        // A label added by hand on the scan page shown is verified and unplaced.
        label.Text = "B276";
        Click( "SourceCoordinatesAssign" );
        Check( Rows()[ ^ 1 ] == string.Join( " · ", "B276", ReferenceUiText.SourceCoordinatesVerifiedState, UiText.Format( ReferenceUiText.SourceCoordinatesPdfPage, workbench.PdfPage ),
            ReferenceUiText.SourceCoordinatesNoPrinted, ReferenceUiText.SourceCoordinatesUnplaced ) && session.HistoryCount == history + 7,
            "A manual label is not a verified label of the shown scan page: " + Rows()[ ^ 1 ] );
        list.SelectedIndex = 0;
        SaveCapture( dialog, "source-coordinates-dialog.png" );
        dialog.Close();

        // Undo removes the manual label and the correction one step at a time.
        Pump( session.UndoAsync() );
        Pump( session.UndoAsync() );
        Check( session.Project.References.Coordinates.Length == 6 && session.Project.References.Coordinates[ 4 ].Label.Values[ 0 ] == "275", "Undo did not restore the verified label" );
        Check( session.Project.PdfContent.SequenceEqual( pdf ), "Capture changed the scan bytes" );

        // The chosen coordinate opens on its scan page with its anchored text selected in Code.
        var misread = session.Project.References.Coordinates[ 1 ];
        OfferedWorkbench( studio, misread.Id );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( session.Project.PdfPage == 2 && editor.SelectedText == misread.Anchor!.Text && studio.GlobalStatus.Text == UiText.Format( ReferenceUiText.SourceCoordinatesShown, "A341", 2 ),
            $"The coordinate was not shown on its scan page and text: page {session.Project.PdfPage}, '{editor.SelectedText}', {studio.GlobalStatus.Text}" );
        OfferedWorkbench( studio, Guid.NewGuid() );
        Check( studio.GlobalStatus.Text == ReferenceUiText.SourceCoordinatesContextChanged, "A coordinate that no longer exists was shown" );
        studio.CloseTestSession();
        return;

        void Define( string name, string prefix )
        {
            Find<TextBox>( dialog, "SourceCoordinatesSchemeName" ).Text = name;
            Find<TextBox>( dialog, "SourceCoordinatesSchemePrefix" ).Text = prefix;
            Click( "SourceCoordinatesDefine" );
        }

        void Import()
        {
            Click( "SourceCoordinatesImport" );
            Pump( () => ViewOf<SourceCoordinatesDialog>( dialog ).Importing );
        }

        // An observed row: its label and certainty, the PDF page it was read on, that its rectangle there is recorded, the printed
        // page, then what else it states. The rectangle is stated since #686 (docs/design/reference-coordinates.md, "Scan rectangle
        // evidence (#686)": the row of a label says that its rectangle is recorded), now that labels read from a text layer are
        // measured in it; the #607 parts of the row are as they were.
        static string Observed( string label, int page, string printed, params string[] rest ) => string.Join( " · ",
            [ label,
                ReferenceUiText.SourceCoordinatesObserved,
                UiText.Format( ReferenceUiText.SourceCoordinatesPdfPage, page ),
                ReferenceUiText.SourceCoordinatesRegion,
                UiText.Format( ReferenceUiText.SourceCoordinatesPrinted, printed ),
                .. rest ] );

        void Click( string name ) => Find<Button>( dialog, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );

        string[] Rows() => [ .. list.Items.Select( row => row!.ToString()! ) ];
    } );

    // Issue #607 ("Native GUI and actual fixture evidence"): the source coordinates dialog after importing the fixture scan's B markers,
    // with an observed, a misread and an ambiguous unplaced label, rendered in every application theme for a person's review.
    private void CaptureSourceCoordinates() => Test( "The source coordinates dialog renders imported, misread and ambiguous scan markers in each application theme",
        () =>
    {
        var report = _captureReport ?? throw new InvalidOperationException( "Source coordinate captures need a capture report." );
        var studio = OpenCoordinateScan( TextLayerPdf( CoordinateScanPages ) );
        var workbench = OfferedWorkbench( studio );
        workbench.Define( "Kant B", "B" );
        Pump( workbench.ImportAsync( workbench.Schemes[ 0 ].Id ) );
        CaptureDialogInEachTheme( studio,
            report,
            "source-coordinates",
            () =>
        {
            var dialog = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, workbench ) );
            dialog.Show( studio );
            Find<ListBox>( dialog, "SourceCoordinatesList" ).SelectedIndex = 2;
            return dialog;
        } );

        studio.CloseTestSession();
    } );
}
