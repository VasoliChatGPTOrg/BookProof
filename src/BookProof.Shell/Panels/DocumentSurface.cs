namespace Vipl.BookProof.Shell.Panels;

/// <summary>Creates the document hosts and tab containers before their contents are composed.</summary>
public sealed class DocumentSurface
{
    public const int DocumentToolDividerRow = 2, DocumentToolRow = 3;

    public Grid Root { get; }
    public TabControl Books { get; }
    public TabControl Documents { get; }
    public TabControl Tools { get; }
    public ContentControl Editor { get; }
    public ContentControl Bottom { get; }

    public DocumentSurface( INameScope names, StyledElement layoutHost )
    {
        Books = Strip( names, "StudioBookTabs" );
        Documents = Strip( names, "StudioDocumentTabs" );
        Documents.IsVisible = false;
        Tools = RegisterControl( names, "StudioToolTabs", new TabControl
        {
            Classes = { StudioClasses.ToolTabs }
        } );
        Editor = RegisterControl( names, "StudioEditorContent", new ContentControl() );
        Bottom = RegisterControl( names, "StudioBottom", new ContentControl() );
        Root = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Document.Rows", layoutHost )
        };
        DockPanel.SetDock( Books, Dock.Left );
        Root.Children.Add( new DockPanel
        {
            Children = { Books, Documents }
        } );
        Place( Root, Editor, 1 );
        Place( Root, Splitter( true ), DocumentToolDividerRow );
        Place( Root, Bottom, DocumentToolRow );
    }

    private static TabControl Strip( INameScope names, string name )
    {
        var tabs = RegisterControl( names, name, new TabControl
        {
            SelectedIndex = 0,
            Classes = { StudioClasses.Documents }
        } );
        _ = new DocumentTabScrolling( tabs );
        return tabs;
    }
}
