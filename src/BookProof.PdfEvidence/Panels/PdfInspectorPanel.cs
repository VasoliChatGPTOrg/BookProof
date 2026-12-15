using Avalonia.Automation;
using Avalonia.Layout;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>The optional scan keeps permanent inspector controls even when no PDF is loaded.</summary>
public sealed class PdfInspectorPanel
{
    public Expander Root { get; }
    public PdfReferenceImage Image { get; }
    public Viewbox Preview { get; }
    public TextBlock Status { get; }
    public Button Previous { get; }
    public Button Next { get; }
    public Button Retry { get; }

    public PdfInspectorPanel( INameScope names, Button previous, Button next, Button retry, Control open, Control threeWay )
    {
        Image = RegisterControl( names, "StudioInspectorPdfImage", new PdfReferenceImage
        {
            Stretch = Stretch.Uniform,
            IsVisible = false
        } );
        Status = RegisterControl( names, "StudioInspectorPdfStatus", new TextBlock
        {
            Text = PdfEvidenceText.NoPDFLoaded,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Classes = { StudioClasses.Muted, StudioClasses.PdfInspectorStatus }
        } );
        Previous = RegisterControl( names, "StudioInspectorPdfPrevious", previous );
        Next = RegisterControl( names, "StudioInspectorPdfNext", next );
        Retry = RegisterControl( names, "StudioInspectorPdfRetry", retry );
        Previous.IsEnabled = Next.IsEnabled = false;
        Retry.IsVisible = false;
        Preview = new Viewbox
        {
            Classes = { StudioClasses.PdfInspectorPreview },
            Stretch = Stretch.Uniform,
            Child = Image,
            IsVisible = false
        };
        var controls = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { StudioClasses.PdfActions },
            Children = { Previous, Next, open, threeWay }
        };
        Root = RegisterControl( names,
            "StudioInspectorPdf",
            new Expander
            {
                Header = PdfEvidenceText.PDFSource,
                IsExpanded = false,
                Content = new StackPanel
                {
                    Classes = { StudioClasses.PdfInspectorContent },
                    Children = { Status, Preview, controls, Retry }
                }
            } );
        AutomationProperties.SetName( Root, PdfEvidenceText.PDFSourcePreview );
        AutomationProperties.SetHelpText( Root, PdfEvidenceText.OptionalReadOnlyPreviewOfTheCurrentPhysicalPDF );
    }
}
