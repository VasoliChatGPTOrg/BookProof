namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    private static CheckBox EditorToggle( Control host ) =>
        host.GetVisualDescendants().OfType<CheckBox>().Single( box => Equals( box.Content, UiText.EpubEditor ) );

    // #745. With the EPUB editor hidden the status slider used to zoom that hidden editor, leaving the preview untouched.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "The status zoom follows the fitted print, scales only the visible preview and restores the editor's own zoom" ) ]
    public void ZoomFollowsPrintPreview()
    {
        var studio = OpenPrintBook( 8 );
        var revision = Snapshot( studio.Session.Project.After! );
        studio.ZoomSlider.Value = 125;
        Pump( studio.WhenIdleAsync() );
        var pdfZoom = studio.State.PdfView.Zoom;
        Execute( studio, "workspace-print" );
        SettlePrintPreview( studio );
        var preview = studio.PrintPreview;
        CheckFitted();
        studio.Height += 100;
        SettlePrintPreview( studio );
        CheckFitted();

        studio.ZoomSlider.Value = 175;
        SettlePrintPreview( studio );
        Assert.Equal( PrintPreviewZoom.Custom, preview.View.Zoom );
        Assert.Equal( 175m, preview.ShownPercent );
        SaveCapture( studio, "win19-745-print-zoom.png" );
        Assert.Equal( 1.25, studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom );
        Assert.Equal( pdfZoom, studio.State.PdfView.Zoom );

        var editor = EditorToggle( studio.EditorHost );
        editor.IsChecked = true;
        studio.UpdateLayout();
        Assert.Equal( 125, studio.ZoomSlider.Value );
        editor.IsChecked = false;
        studio.UpdateLayout();
        Assert.Equal( 175, studio.ZoomSlider.Value );
        Execute( studio, "zoom-reset" );
        Assert.Equal( PrintPreviewZoom.ActualSize, preview.View.Zoom );
        Assert.Equal( 100, studio.ZoomSlider.Value );
        Execute( studio, "print-fit-page" );
        CheckFitted();
        Execute( studio, "workspace-edit" );
        Assert.Equal( 125, studio.ZoomSlider.Value );
        ClosePreviewed( studio, revision );
        return;

        void CheckFitted()
        {
            Assert.Equal( PrintPreviewZoom.FitPage, preview.View.Zoom );
            Assert.Equal( ( double ) preview.ShownPercent, studio.ZoomSlider.Value, 5 );
        }
    }
}
