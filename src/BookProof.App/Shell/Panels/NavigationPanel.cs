namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>The navigator retains one tree, tab container and changes panel for the window lifetime.</summary>
internal sealed class NavigationPanel
{
    internal TabControl Tabs { get; }
    internal TreeView Tree { get; }
    internal ChangesPanel Changes { get; }

    internal NavigationPanel( NameScope names, Func<string, Control> icon, string[]? preview )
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
        Changes = new( names, icon, preview );
    }
}
