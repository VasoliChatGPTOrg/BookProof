

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReferenceChecks
{
    /// <summary>The #607 fixture's first two passages with a page-break marker for printed page 93 between them.</summary>
    private const string PagedCoordinateSource = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Kritik</title></head><body>" +
        "<p id='k1'>The transcendental aesthetic is the science of all principles of sensibility.</p>" +
        "<span epub:type='pagebreak' role='doc-pagebreak' id='p93' aria-label='93'></span>" +
        "<p id='k2'>Of the paralogisms of pure reason in the first edition only.</p></body></html>";

    /// <summary>Defines a scheme for the scan's edition in the source coordinates dialog.</summary>
    private static void DefineCoordinateScheme( Window dialog, string name, string prefix )
    {
        Find<TextBox>( dialog, "SourceCoordinatesSchemeName" ).Text = name;
        Find<TextBox>( dialog, "SourceCoordinatesSchemePrefix" ).Text = prefix;
        ClickNamed( dialog, "SourceCoordinatesDefine" );
    }

    /// <summary>Starts one of the source coordinates dialog's imports and waits until it has reported.</summary>
    private static void ImportCoordinates( Window dialog, string button = "SourceCoordinatesImport" )
    {
        ClickNamed( dialog, button );
        Pump( () => ViewOf<SourceCoordinatesDialog>( dialog ).Importing );
    }

    // Issue #686 ("caret/page-break capture", "original-side ... labels"; docs/design/reference-coordinates.md, "Caret and page markers":
    // the workbench operations existed and "the dialog does not offer them yet"). With the original and the revision loaded beside a scan,
    // the command gives the dialog the caret of the active document; the dialog adds a verified label there on the shown scan page as
    // one Undo step, and captures the page markers the revision and the original already carry, each as one step. The original's labels
    // are listed as such and shown in the original's text. Neither book's source changes, and with only a revision loaded no import of
    // the original's markers is offered.
    [ AvaloniaFact( DisplayName = "Source coordinates add a label at the editor caret and capture the page markers the revision and the original carry" ) ]
    public void SourceCoordinateCaretChecks()
    {
        var revisionOnly = OpenCoordinateScan( TextLayerPdf( CoordinateScanPages ) );
        var alone = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, OfferedWorkbench( revisionOnly ) ) );
        alone.Show( revisionOnly );
        Assert.True( alone.FindControl<Button>( "SourceCoordinatesImportRevisionPageMarkers" ) is not null && alone.FindControl<Button>( "SourceCoordinatesImportOriginalPageMarkers" ) is null,
            "The original's page markers were offered without an original" );
        alone.Close();
        revisionOnly.CloseTestSession();

        var studio = OpenStudio( "edit" );
        foreach ( var side in new[] { BookSide.Original, BookSide.Revision } )
        {
            var book = Sample( "revision.epub" );
            Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", PagedCoordinateSource ) );
            Pump( studio.LoadBookAsync( side, book ) );
        }

        Pump( studio.LoadLivePdfAsync( TextLayerPdf( CoordinateScanPages ), CoordinateScanName ) );
        Pump( studio.WhenIdleAsync() );
        var session = studio.Session;
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "paralogisms", 0 );
        var workbench = OfferedWorkbench( studio );
        Assert.True( workbench.Caret is { Side: BookSide.Revision, Path: "book.xhtml" } caret && caret.Offset == editor.CaretOffset && caret.Source == editor.Text &&
            workbench.TextSides.SequenceEqual( [ BookSide.Revision, BookSide.Original ] ),
            "The command did not give the dialog the caret of the active document" );

        var dialog = new DialogViewWindow( new SourceCoordinatesDialog( UiText.SourceCoordinatesTitle, workbench ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var status = Find<TextBlock>( dialog, "SourceCoordinatesStatus" );
        var schemes = Find<ComboBox>( dialog, "SourceCoordinatesScheme" );
        DefineCoordinateScheme( dialog, "Kant A", "A" );
        DefineCoordinateScheme( dialog, "Meiner pages", "" );
        var history = session.HistoryCount;

        // The label is anchored by the words after the caret in their paragraph, verified on the scan page shown.
        schemes.SelectedIndex = 0;
        Find<TextBox>( dialog, "SourceCoordinatesLabel" ).Text = "A341";
        ClickNamed( dialog, "SourceCoordinatesAssignAtCaret" );
        var placed = session.Project.References.Coordinates.Single();
        Assert.True( placed is { Side: BookSide.Revision, Anchor: { Path: "book.xhtml", ElementId: "k2", Start: 7 }, Provenance.Certainty: ReferenceCertainty.Verified } &&
            placed.Provenance.PdfPage == workbench.PdfPage && session.HistoryCount == history + 1 &&
            status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesAssignedAtCaret, "A341", placed.Anchor.Text, workbench.PdfPage ),
            "The label was not added at the caret: " + status.Text );

        // The page markers of each side become observed coordinates of that side, one step for each import.
        schemes.SelectedIndex = 1;
        ( BookSide Side, string Button )[] imports =
            [ ( BookSide.Revision, "SourceCoordinatesImportRevisionPageMarkers" ), ( BookSide.Original, "SourceCoordinatesImportOriginalPageMarkers" ) ];
        for ( var index = 0; index < imports.Length; index ++ )
        {
            ImportCoordinates( dialog, imports[ index ].Button );
            Assert.True( status.Text == UiText.Format( ReferenceUiText.SourceCoordinatesPageMarkersImported, 1, 0, 0, 0, 0, 0 ) && session.HistoryCount == history + 2 + index &&
                Pages( imports[ index ].Side ) == 1,
                $"The page marker of the {imports[ index ].Side} was not captured as one step: " + status.Text );
        }

        Assert.True( session.Project.Before!.GetDocumentSource( "book.xhtml" ) == PagedCoordinateSource && session.Project.After!.GetDocumentSource( "book.xhtml" ) == PagedCoordinateSource,
            "Capture changed a book's source" );

        // Both sides' labels are listed, the original's marked as such, and each is shown in the text of its own side.
        var rows = Find<ListBox>( dialog, "SourceCoordinatesList" ).Items.Select( row => row!.ToString()! ).ToArray();
        Assert.True( rows.Length == 2 && rows.Count( row => row.Contains( " · " + ReferenceUiText.SourceCoordinatesOriginalSide + " · ", StringComparison.Ordinal ) ) == 1,
            "The original's label is not listed as a label of the original: " + string.Join( " | ", rows ) );
        SaveCapture( dialog, "source-coordinates-caret-dialog.png" );
        dialog.Close();

        var inOriginal = session.Project.References.Coordinates.Single( coordinate => coordinate.Side == BookSide.Original );
        OfferedWorkbench( studio, inOriginal.Id );
        Assert.True( studio.Views[ BookSide.Original ].Editors.TryGetValue( "book.xhtml", out var original ) && original.SelectedText == inOriginal.Anchor!.Text,
            "The original's label was not shown in the original: " + studio.GlobalStatus.Text );
        studio.CloseTestSession();
        return;

        // The observed coordinates of printed page 93 on one side.
        int Pages( BookSide side ) => session.Project.References.Coordinates.Count( coordinate =>
            coordinate.Side == side && coordinate.Label.Values[ 0 ] == "93" && coordinate.Provenance?.Certainty == ReferenceCertainty.Observed );
    }
}
