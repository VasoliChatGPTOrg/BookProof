namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>Creates the document hosts and tab containers before their contents are composed.</summary>
internal sealed class DocumentSurface
{
    internal Grid Root { get; }
    internal TabControl Documents { get; }
    internal TabControl Tools { get; }
    internal ContentControl Editor { get; }
    internal ContentControl Bottom { get; }

    internal DocumentSurface( INameScope names )
    {
        Documents = RegisterControl( names, "StudioDocumentTabs", new TabControl
        {
            SelectedIndex = 0,
            Classes = { "studio-documents" }
        } );
        Tools = RegisterControl( names, "StudioToolTabs", new TabControl
        {
            Classes = { "studio-tool-tabs" }
        } );
        Editor = RegisterControl( names, "StudioEditorContent", new ContentControl() );
        Bottom = RegisterControl( names, "StudioBottom", new ContentControl() );
        Root = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Document.Rows" )
        };
        Root.Children.Add( Documents );
        Place( Root, Editor, 1 );
        Place( Root, Splitter( true ), StudioWindow.DocumentToolDividerRow );
        Place( Root, Bottom, StudioWindow.DocumentToolRow );
    }
}
