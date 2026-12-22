using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Workspace;

/// <summary>The sample content of the --mockup fixture: the resources, tabs and panes of a book that has no session behind it.</summary>
internal sealed class WorkspacePreview( DocumentPanes panes, Func<string, string, string, Button> command )
{
    private const string OriginalFile = "Kant_original.epub", RevisionFile = "Kant_revision.epub";
    internal const string Resource = "Predgovor.xhtml";
    private const string NextResource = "Uvod.xhtml";

    private static DocumentPreview Book => DocumentPreview.Sample;

    internal static TreeViewItem Resources() => Entry( Book.Title + EpubFormat.Extension,
        true,
        Entry( ControlsText.Text, true, Entry( Resource ), Entry( NextResource ) ),
        Entry( FormattingText.Styles, false, Entry( UiText.BookCss ) ),
        Entry( UiText.Images ),
        Entry( UiText.Fonts ),
        Entry( UiText.PackageOpf ) );

    private static TreeViewItem Entry( string header, bool expanded = false, params TreeViewItem[] children ) => new()
    {
        Header = header,
        IsExpanded = expanded,
        ItemsSource = children
    };

    internal static TabItem[] Tabs( Button close ) =>
    [
        new()
        {
            Header = Row( Glyph( "document" ), Text( Resource ), close )
        },
        new()
        {
            Header = NextResource
        }
    ];

    internal Control Document( string screen ) => screen switch
    {
        "edit" => Side( BookSide.Revision, Book.Paper( false, true ) ),
        "split" => Columns( panes.Frame( SourcePaneKind.Code, UiText.HtmlSourceHeading, Resource, Book.Code() ),
            panes.Frame( SourcePaneKind.Design, Capitals( DocumentSurfacesText.Design ), UiText.LinkedPreviewEditable, Book.Paper( false, false ) ) ),
        "code" => Columns( Side( BookSide.Original, Book.Code( true ) ), Side( BookSide.Revision, Book.Code() ) ),
        "pdf" => Columns( panes.Frame( SourcePaneKind.Pdf, Capitals( UiText.OriginalPDF ), "Kant_scan.pdf", Scan() ),
            panes.Frame( SourcePaneKind.Original, DocumentSurfacesText.OriginalEpubSourceHeader, OriginalFile, Book.Paper( true, false ) ),
            panes.Frame( SourcePaneKind.Revision, UiText.RevisedEpubSourceHeader, RevisionFile, Book.Paper( false, false ) ) ),
        _ => Columns( Side( BookSide.Original, Book.Paper( true, false ) ), Side( BookSide.Revision, Book.Paper( false, false ) ) )
    };

    private Border Side( BookSide side, Control content )
    {
        var ( kind, file ) = side == BookSide.Original ? ( SourcePaneKind.Original, OriginalFile ) : ( SourcePaneKind.Revision, RevisionFile );
        return panes.Frame( kind, Capitals( UiText.Caption( side ) ), file, content );
    }

    private Grid Scan() => new()
    {
        RowDefinitions = StudioLayout.Rows( "Preview.Pdf.Rows" ),
        Children =
        {
            Row( command( "pdf-previous", PdfEvidenceText.PreviousPDFPage, "previous" ),
                Text( "7 / 286" ),
                command( "pdf-next", PdfEvidenceText.NextPDFPage, "next" ),
                Choice( UiText.PDFZoom, ControlsText.FitWidth, "100%", "150%" ) ),
            At( new Border
            {
                Classes = { StudioClasses.Scan, StudioClasses.PreviewScan },
                Child = Book.Paper( false, false )
            }, 1 )
        }
    };
}
