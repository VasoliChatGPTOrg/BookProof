using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.UI.Themes;
using static Vipl.BookProof.UI.Controls.StudioControls;

namespace Vipl.BookProof.Ribbon.Workspaces;

/// <summary>The workspace designer preview and the live header share one renderer and control lifetime.</summary>
public sealed class CustomRibbonTabs( Func<CustomCommandPlacement, Control?> create,
    Action<string, Button> release, Action<TabItem> forgetWidth, Func<string, string> unresolved )
{
    private readonly List<TabItem> _tabs = [];

    /// <summary>The installed pages in the header's own order, kept while a workspace shows them in its order.</summary>
    private ImmutableArray<TabItem> _pages = [];

    private ImmutableArray<TabItem> _installed = [];
    private WorkspaceDescriptor? _builtIn;

    /// <summary>Place installed pages in task order without moving a contextual or user-defined tab.</summary>
    public void ArrangeBuiltIn( TabControl ribbon, WorkspaceDescriptor workspace )
    {
        if ( Workspace is not null || ReferenceEquals( workspace, _builtIn ) )
            return;

        _builtIn = workspace;
        if ( _installed.IsEmpty )
        {
            _installed = InstalledPages( ribbon );
        }

        // Replace only the offered slots. Optional tabs retain their positions when a command reveals them.
        var installed = _installed.ToDictionary( page => ( StudioRibbonTab ) page.Tag! );
        var visible = new Queue<TabItem>( workspace.Tabs.Where( installed.ContainsKey ).Select( id => installed[ id ] ) );
        Arrange( ribbon, [ .. _installed.Select( page => workspace.Tabs.Contains( ( StudioRibbonTab ) page.Tag! ) ? visible.Dequeue() : page ) ] );
    }

    private static ImmutableArray<TabItem> InstalledPages( TabControl ribbon ) =>
        [ .. ribbon.Items.OfType<TabItem>().Where( tab => tab.Tag is StudioRibbonTab page && !RibbonContext.Supports( page ) ) ];

    public CustomWorkspace? Workspace { get; private set; }

    public WorkspaceDescriptor? Descriptor { get; private set; }

    public bool Contains( TabItem tab ) => _tabs.Contains( tab );

    public void Show( TabControl ribbon, CustomWorkspace? workspace, Func<CustomWorkspace, WorkspaceRibbonLayout> restore,
        Action<StudioRibbonTab> select )
    {
        foreach ( var tab in _tabs )
        {
            Release( tab );
            forgetWidth( tab );
            ribbon.Items.Remove( tab );
        }

        _tabs.Clear();
        Workspace = workspace;
        Descriptor = null;
        if ( workspace is null )
        {
            Arrange( ribbon, _pages );
            _pages = [];
            return;
        }

        var layout = restore( workspace );
        Descriptor = layout.Descriptor;
        if ( _pages.IsEmpty )
        {
            _pages = InstalledPages( ribbon );
        }

        Arrange( ribbon, layout.Arranged( _pages, page => ( StudioRibbonTab ) page.Tag! ) );
        foreach ( var tab in workspace.Ribbons.Select( CreateTab ) )
        {
            _tabs.Add( tab );
            ribbon.Items.Add( tab );
        }

        if ( _tabs.FirstOrDefault( tab => ( string ) tab.Tag! == layout.CustomTabId ) is { } initial )
        {
            ribbon.SelectedItem = initial;
        }
        else
        {
            select( layout.Descriptor.First );
        }
    }

    /// <summary>The open workspace takes the name it was given; its tabs and the selected one stay as they are.</summary>
    public void Rename( string name ) => Workspace = Workspace! with
    {
        Name = name
    };

    /// <summary>
    /// Puts the pages in the given order. The selected page stays attached and the others move around it, so the ribbon
    /// keeps its selection and announces no other tab meanwhile.
    /// </summary>
    private static void Arrange( TabControl ribbon, ImmutableArray<TabItem> order )
    {
        if ( ribbon.Items.OfType<TabItem>().Where( order.Contains ).SequenceEqual( order ) )
            return;
        var selected = ribbon.SelectedItem is TabItem tab ? order.IndexOf( tab ) : - 1;
        foreach ( var page in order.Take( selected ) )
        {
            ribbon.Items.Remove( page );
            ribbon.Items.Insert( ribbon.Items.IndexOf( ribbon.SelectedItem ), page );
        }

        foreach ( var page in order.Skip( selected + 1 ).Reverse() )
        {
            ribbon.Items.Remove( page );
            ribbon.Items.Insert( selected < 0 ? 0 : ribbon.Items.IndexOf( ribbon.SelectedItem ) + 1, page );
        }
    }

    private TabItem CreateTab( CustomRibbonTab definition ) => new()
    {
        Header = definition.Name,
        Tag = definition.Id,
        Content = Draw( definition )
    };

    /// <summary>One of a workspace's own tabs as a ribbon strip of its groups; the header and the editor's preview draw it alike.</summary>
    public RibbonStrip Draw( CustomRibbonTab ribbon ) =>
        new( ribbon.Groups.Select( ( group, priority ) => RibbonControls.Group( group.Name, priority, [ .. group.Commands.Select( PlacedCommand ) ] ) ) );

    /// <summary>Takes the command controls under a removed strip out of the command registry, so a command never refreshes a control that is gone.</summary>
    public void Release( Control removed )
    {
        var strip = ( RibbonStrip ) ( removed is TabItem tab ? tab.Content! : removed );
        foreach ( var control in strip.Groups.SelectMany( group => group.GetLogicalDescendants() ).OfType<Button>().Where( button => button.Tag is string ) )
        {
            release( ( string ) control.Tag!, control );
        }
    }

    /// <summary>
    /// One placement as the ribbon's own control for the command, in the placement's size. A command unknown here keeps its
    /// place as a disabled control that names it, so the definition stays whole and visible.
    /// </summary>
    private Control PlacedCommand( CustomCommandPlacement placement )
    {
        if ( create( placement ) is { } known )
            return known;
        var missing = new Button
        {
            Content = Text( placement.Command ),
            IsEnabled = false,
            Classes =
            {
                StudioClasses.CommandSurface, StudioClasses.Command, StudioClasses.RibbonSmall, StudioClasses.Markers.UnresolvedCommand
            }
        };
        var reason = unresolved( placement.Command );
        Describe( missing, reason );
        ToolTip.SetTip( missing, reason );
        ToolTip.SetShowOnDisabled( missing, true );
        return missing;
    }
}
