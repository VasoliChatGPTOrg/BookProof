namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly PdfInspectorPanel _pdfInspection;

    internal PdfVerification? CurrentPdfVerification() => PdfPages.CurrentPdfVerification();

    private bool HasStalePdfVerification() => PdfPages.HasStalePdfVerification();
    private void UpdatePdfVerificationControls() => PdfPages.UpdatePdfVerificationControls();
    private void UpdatePdfAppearanceControls() => PdfPages.UpdatePdfAppearanceControls();
    private void UpdatePdfInspector() => PdfPages.UpdatePdfInspector();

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
