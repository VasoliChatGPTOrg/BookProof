namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly PdfAlignmentPanel _pdfAlignment;

    private void AttachPdfAlignmentActions()
    {
        var tabs = _document.Tools;
        tabs.SelectionChanged += ( _, e ) =>
        {
            if ( ReferenceEquals( e.Source, tabs ) && ToolPaneSelected( "pdf-alignment" ) )
            {
                EnsurePdfAlignmentSpace();
            }
        };
        PdfPages.AttachPdfAlignmentActions();
    }

    private void EnsurePdfAlignmentSpace() => EnsureBottomToolSpace( WorkspaceDockingState.PdfAlignmentPane, "Panel.PdfAlignmentMinimumHeight" );
}
