namespace Vipl.BookProof.Shell.Panels;

/// <summary>The navigator retains one tree, tab container and changes panel for the window lifetime.</summary>
public sealed class NavigationPanel<TChanges>
{
    public TabControl Tabs { get; }
    public TreeView Tree { get; }
    public TChanges Changes { get; }

    public NavigationPanel( NameScope names, TChanges changes )
    {
        Tabs = RegisterControl( names, "StudioNavigator", new TabControl
        {
            Classes = { StudioClasses.ToolTabs }
        } );
        Tree = RegisterControl( names, "StudioBookTree", new TreeView
        {
            Classes = { StudioClasses.BookTree },
            ClipToBounds = true
        } );
        Changes = changes;
    }
}
