namespace Vipl.BookProof.Shell.Panels;

/// <summary>The navigator retains one tree, tab container and changes panel for the window lifetime.</summary>
public sealed class NavigationPanel<TChanges>( NameScope names, TChanges changes )
{
    public TabControl Tabs { get; } = RegisterControl( names, "StudioNavigator", new TabControl
    {
        Classes = { StudioClasses.ToolTabs }
    } );

    public TreeView Tree { get; } = RegisterControl( names, "StudioBookTree", new TreeView
    {
        Classes = { StudioClasses.BookTree },
        ClipToBounds = true
    } );

    public TChanges Changes { get; } = changes;
}
