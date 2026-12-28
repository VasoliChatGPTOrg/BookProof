namespace Vipl.BookProof.Shell.Panels;

/// <summary>Creates the document hosts and tab containers before their contents are composed.</summary>
public sealed class DocumentSurface
{
    public const int DocumentToolDividerRow = 2, DocumentToolRow = 3;

    private readonly DockPanel _tabs;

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
        _tabs = new DockPanel
        {
            Children = { Books, Documents }
        };
        Root.Children.Add( _tabs );
        Place( Root, Editor, 1 );
        Place( Root, Splitter( true ), DocumentToolDividerRow );
        Place( Root, Bottom, DocumentToolRow );
    }

    /// <summary>Whether the text needs the room of the tabs, while the on-screen keyboard is open (#573).</summary>
    public bool TabsFolded { get; set; }

    /// <summary>Gives the row of the tabs the height of the current layout, or none while they are folded.</summary>
    public void FitTabs( StyledElement layoutHost )
    {
        _tabs.IsVisible = !TabsFolded;
        Root.RowDefinitions[ 0 ].Height = TabsFolded ? new( 0 ) : StudioLayout.Rows( "Document.Rows", layoutHost )[ 0 ].Height;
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
