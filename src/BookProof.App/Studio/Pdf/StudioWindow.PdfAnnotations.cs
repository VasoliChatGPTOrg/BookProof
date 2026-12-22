namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly PdfInspectorPanel _pdfInspection;

    private PdfInspectorPanel BuildPdfInspection()
    {
        PdfInspectorPanel inspection = new( _names,
            PdfIconButton( "pdf-previous", PdfEvidenceText.PreviousPDFPage, "previous" ),
            PdfIconButton( "pdf-next", PdfEvidenceText.NextPDFPage, "next" ),
            Cmd( "pdf-retry", PdfEvidenceText.RetryPage, "redo" ),
            Cmd( "open-pdf", UiText.OpenPDF, "pdf-source" ),
            Cmd( "three-way", UiText.Label3Way, "three-way" ) );
        inspection.Image.Bind( PdfReferenceImage.RegionBrushProperty, this.GetResourceObservable( "Studio.Accent" ) );
        inspection.Root.PropertyChanged += ( _, e ) =>
        {
            if ( e.Property == Expander.IsExpandedProperty )
            {
                PdfPages.UpdatePdfInspector();
            }
        };
        return inspection;
    }

    internal PdfVerification? CurrentPdfVerification() => PdfPages.CurrentPdfVerification();

    private readonly WorkerSlots _pdfDisplayGate = new( 1 );

    private MenuItem PdfMenuItem( string id, string label, bool check = false )
    {
        var item = new MenuItem
        {
            Header = label
        };
        if ( check )
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
        }

        Track( id, item );
        item.Click += ( _, _ ) => StartCommand( id );
        Views.Register( () => Commands[ id ].Remove( item ) );
        return item;
    }
}
