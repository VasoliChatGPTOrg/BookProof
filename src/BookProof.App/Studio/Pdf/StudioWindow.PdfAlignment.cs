namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly PdfAlignmentPanel _pdfAlignment;

    private PdfAlignmentPanel BuildPdfAlignment() => new( _names,
        Cmd( "set-anchor", UiText.SetUpdateAnchor, "page-anchor" ),
        Cmd( "remove-anchor", UiText.RemoveAnchor ),
        Cmd( "reset-anchors", UiText.ResetAnchors ),
        Cmd( "verify-pdf", UiText.VerifySelectedChange, "reviewed" ) );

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
