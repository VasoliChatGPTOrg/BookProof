using static Vipl.BookProof.WorkspaceModel.WorkspaceDockingState;

namespace Vipl.BookProof.Shell.Docking;

public sealed partial class DockTools<TWindow> where TWindow : ContentControl, IFloatingTool
{
    /// <summary>Keep existing navigator and bottom tabs, and give the inspector its own movable tab.</summary>
    public void Initialize( ContentControl inspectorHost,
        ( string Id, string Title, TabItem Tab, DockRegion Region )[] contributed,
        Func<IReadOnlyDictionary<DockRegion, TabControl>, ( string Id, string Title, TabItem Tab, DockRegion Region )[], DockLayout<TWindow>> create,
        Action selectionChanged )
    {
        var right = new TabControl
        {
            Classes = { StudioClasses.ToolTabs }
        };
        var regions = new Dictionary<DockRegion, TabControl>
        {
            [ DockRegion.Left ] = navigation,
            [ DockRegion.Right ] = right,
            [ DockRegion.Bottom ] = document.Tools
        };
        var title = host.ToolTitle( InspectorPane );
        var content = inspectorHost.Content;
        inspectorHost.Content = null;
        var inspector = new TabItem
        {
            Header = title,
            Content = content
        };
        inspectorHost.Content = Surface( Frame( DockRegion.Right, right ) );

        var layout = create( regions, [ .. Tabs( DockRegion.Left ), ( InspectorPane, title, inspector, DockRegion.Right ), .. Tabs( DockRegion.Bottom ), .. contributed ] );
        Attach( layout, right );
        foreach ( var tabs in regions.Values )
        {
            tabs.SelectionChanged += ( _, _ ) => selectionChanged();
        }
        return;

        IEnumerable<( string Id, string Title, TabItem Tab, DockRegion Region )> Tabs( DockRegion region )
        {
            foreach ( var tab in regions[ region ].Items.OfType<TabItem>() )
            {
                var id = ( string ) tab.Tag!;
                yield return ( id, host.ToolTitle( id ), tab, region );
            }
        }
    }
}
