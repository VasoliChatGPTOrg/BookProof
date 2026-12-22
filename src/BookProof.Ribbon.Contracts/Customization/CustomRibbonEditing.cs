using System.Collections.Immutable;

namespace Vipl.BookProof.Ribbon;

/// <summary>An entry of a workspace's own ribbon: a tab, a group in it, or a command placed in that group.</summary>
public readonly record struct RibbonEntry( int Tab, int? Group = null, int? Command = null )
{
    public bool IsCommand => Command is not null;
}

/// <summary>Where a workspace shows a built-in tab: in the header, on request under More tabs, or nowhere.</summary>
public enum BuiltInTabPlace
{
    Header, MoreTabs, Hidden
}

/// <summary>
/// The edits a ribbon editor makes to a workspace definition. Each returns a new definition and the entry to select next,
/// or null when the edit does not apply; the definition it was given is never changed, so Cancel and Undo keep it.
/// </summary>
public static class CustomRibbonEditing
{
    /// <summary>Adds an empty tab after the workspace's own tabs.</summary>
    public static ( CustomWorkspace Workspace, RibbonEntry Selected )? AddTab( CustomWorkspace workspace, string name )
    {
        if ( workspace.Ribbons.Length >= CustomWorkspaces.MaximumRibbons )
            return null;
        var id = FreeId( "tab", workspace.Ribbons.Select( ribbon => ribbon.Id ).Concat( Enum.GetNames<StudioRibbonTab>() ) );
        return ( workspace with
        {
            Ribbons = workspace.Ribbons.Add( new( id, name, [] ) )
        }, new( workspace.Ribbons.Length ) );
    }

    /// <summary>Adds an empty group at the end of the tab that <paramref name="at"/> is or is in.</summary>
    public static ( CustomWorkspace Workspace, RibbonEntry Selected )? AddGroup( CustomWorkspace workspace, RibbonEntry at, string name )
    {
        if ( Tab( workspace, at ) is not { } tab || tab.Groups.Length >= CustomWorkspaces.MaximumGroups )
            return null;
        var id = FreeId( "group", workspace.Ribbons.SelectMany( ribbon => ribbon.Groups ).Select( group => group.Id ) );
        return ( WithTab( workspace, at.Tab, tab with
        {
            Groups = tab.Groups.Add( new( id, name, [] ) )
        } ), new( at.Tab, tab.Groups.Length ) );
    }

    /// <summary>
    /// Places a command in the group that <paramref name="at"/> is or is in, after the selected command or at the end.
    /// A group shows a command once; another group may place it again.
    /// </summary>
    public static ( CustomWorkspace Workspace, RibbonEntry Selected )? AddCommand( CustomWorkspace workspace, RibbonEntry at, string command, RibbonCommandSize size )
    {
        if ( Group( workspace, at ) is not { } group || group.Commands.Length >= CustomWorkspaces.MaximumCommands || group.Commands.Any( placement => placement.Command == command ) )
            return null;
        var index = at.Command is { } selected ? selected + 1 : group.Commands.Length;
        return ( WithGroup( workspace, at, group with
        {
            Commands = group.Commands.Insert( index, new( command, size ) )
        } ), new( at.Tab, at.Group, index ) );
    }

    /// <summary>Renames a tab or a group; a command is named by the application.</summary>
    public static CustomWorkspace? Rename( CustomWorkspace workspace, RibbonEntry at, string name )
    {
        if ( at.IsCommand || Tab( workspace, at ) is not { } tab )
            return null;
        if ( at.Group is null )
        {
            return WithTab( workspace, at.Tab, tab with
            {
                Name = name
            } );
        }

        return Group( workspace, at ) is { } group
            ? WithGroup( workspace, at, group with
            {
                Name = name
            } )
            : null;
    }

    public static CustomWorkspace? Resize( CustomWorkspace workspace, RibbonEntry at, RibbonCommandSize size )
    {
        if ( at.Command is not { } index || Group( workspace, at ) is not { } group || index < 0 || index >= group.Commands.Length )
            return null;
        return WithGroup( workspace, at, group with
        {
            Commands = group.Commands.SetItem( index, group.Commands[ index ] with
            {
                Size = size
            } )
        } );
    }

    /// <summary>Removes the entry with everything in it. A workspace that opened with a removed tab opens with its first remaining one.</summary>
    public static ( CustomWorkspace Workspace, RibbonEntry? Selected )? Remove( CustomWorkspace workspace, RibbonEntry at )
    {
        if ( Tab( workspace, at ) is not { } tab )
            return null;
        if ( at.Group is null )
        {
            var ribbons = workspace.Ribbons.RemoveAt( at.Tab );
            return ( Opening( workspace with
            {
                Ribbons = ribbons
            } ), ribbons.IsEmpty ? null : new RibbonEntry( Math.Min( at.Tab, ribbons.Length - 1 ) ) );
        }

        if ( Group( workspace, at ) is not { } group )
            return null;
        if ( at.Command is not { } command )
        {
            return ( WithTab( workspace, at.Tab, tab with
            {
                Groups = tab.Groups.RemoveAt( at.Group.Value )
            } ), new RibbonEntry( at.Tab ) );
        }

        if ( command < 0 || command >= group.Commands.Length )
            return null;
        return ( WithGroup( workspace, at, group with
        {
            Commands = group.Commands.RemoveAt( command )
        } ), new RibbonEntry( at.Tab, at.Group ) );
    }

    /// <summary>Moves the entry one place earlier or later among its siblings; this is the keyboard form of dragging it.</summary>
    public static ( CustomWorkspace Workspace, RibbonEntry Selected )? Move( CustomWorkspace workspace, RibbonEntry at, int direction )
    {
        if ( Tab( workspace, at ) is not { } tab )
            return null;
        if ( at.Group is not { } groupIndex )
        {
            return Swapped( workspace.Ribbons, at.Tab, direction ) is { } ribbons
                ? ( workspace with
                {
                    Ribbons = ribbons
                }, new( at.Tab + direction ) )
                : null;
        }

        if ( Group( workspace, at ) is not { } group )
            return null;
        if ( at.Command is not { } command )
        {
            return Swapped( tab.Groups, groupIndex, direction ) is { } groups
                ? ( WithTab( workspace, at.Tab, tab with
                {
                    Groups = groups
                } ), new( at.Tab, groupIndex + direction ) )
                : null;
        }

        return Swapped( group.Commands, command, direction ) is { } commands
            ? ( WithGroup( workspace, at, group with
            {
                Commands = commands
            } ), new( at.Tab, groupIndex, command + direction ) )
            : null;
    }

    /// <summary>
    /// Carries the entry to the place <paramref name="onto"/> has; this is dragging it. A tab takes the place of the tab
    /// it is dropped in. A group takes the place of a group, or the end of a tab, also in another tab. A placement takes
    /// the place of a placement, or the end of a group, also in another group unless that group already shows the command.
    /// </summary>
    public static ( CustomWorkspace Workspace, RibbonEntry Selected )? Drop( CustomWorkspace workspace, RibbonEntry from, RibbonEntry onto )
    {
        if ( Tab( workspace, from ) is not { } source || Tab( workspace, onto ) is null )
            return null;
        if ( from.Group is not { } groupIndex )
        {
            return from.Tab == onto.Tab
                ? null
                : ( workspace with
                {
                    Ribbons = workspace.Ribbons.RemoveAt( from.Tab ).Insert( onto.Tab, source )
                }, new( onto.Tab ) );
        }

        if ( Group( workspace, from ) is not { } group )
            return null;
        if ( from.Command is not { } command )
        {
            return from.Tab == onto.Tab && groupIndex == onto.Group ? null : DropGroup( workspace, from, onto, group );
        }

        if ( command < 0 || command >= group.Commands.Length || onto.Group is null || from == onto )
            return null;
        var placement = group.Commands[ command ];
        var lifted = WithGroup( workspace, from, group with
        {
            Commands = group.Commands.RemoveAt( command )
        } );
        if ( Group( lifted, onto ) is not { } target || target.Commands.Length >= CustomWorkspaces.MaximumCommands || target.Commands.Any( placed => placed.Command == placement.Command ) )
            return null;
        var place = Math.Min( onto.Command ?? target.Commands.Length, target.Commands.Length );
        return ( WithGroup( lifted, onto, target with
        {
            Commands = target.Commands.Insert( place, placement )
        } ), new( onto.Tab, onto.Group, place ) );
    }

    private static ( CustomWorkspace Workspace, RibbonEntry Selected )? DropGroup( CustomWorkspace workspace, RibbonEntry from, RibbonEntry onto, CustomRibbonGroup group )
    {
        var source = workspace.Ribbons[ from.Tab ];
        var lifted = WithTab( workspace, from.Tab, source with
        {
            Groups = source.Groups.RemoveAt( from.Group!.Value )
        } );
        var target = lifted.Ribbons[ onto.Tab ];
        if ( target.Groups.Length >= CustomWorkspaces.MaximumGroups )
            return null;
        var place = Math.Min( onto.Group ?? target.Groups.Length, target.Groups.Length );
        return ( WithTab( lifted, onto.Tab, target with
        {
            Groups = target.Groups.Insert( place, group )
        } ), new( onto.Tab, place ) );
    }

    public static BuiltInTabPlace PlaceOf( CustomWorkspace workspace, StudioRibbonTab tab )
    {
        if ( workspace.Tabs.Contains( tab ) )
            return BuiltInTabPlace.Header;
        return workspace.Optional.Contains( tab ) ? BuiltInTabPlace.MoreTabs : BuiltInTabPlace.Hidden;
    }

    /// <summary>
    /// Shows a built-in tab in the header, offers it under More tabs or hides it, after the tabs that are already there.
    /// A workspace that opened with a tab its header no longer shows opens with its first remaining one.
    /// </summary>
    public static CustomWorkspace PlaceBuiltIn( CustomWorkspace workspace, StudioRibbonTab tab, BuiltInTabPlace place )
    {
        if ( PlaceOf( workspace, tab ) == place )
            return workspace;
        var tabs = workspace.Tabs.Remove( tab );
        var optional = workspace.Optional.Remove( tab );
        return Opening( workspace with
        {
            Tabs = place == BuiltInTabPlace.Header ? tabs.Add( tab ) : tabs,
            Optional = place == BuiltInTabPlace.MoreTabs ? optional.Add( tab ) : optional
        } );
    }

    /// <summary>Moves a built-in tab one place earlier or later among the header's tabs, or among those under More tabs.</summary>
    public static CustomWorkspace? MoveBuiltIn( CustomWorkspace workspace, StudioRibbonTab tab, int direction )
    {
        if ( Swapped( workspace.Tabs, workspace.Tabs.IndexOf( tab ), direction ) is { } tabs )
        {
            return workspace with
            {
                Tabs = tabs
            };
        }

        return Swapped( workspace.Optional, workspace.Optional.IndexOf( tab ), direction ) is { } optional
            ? workspace with
            {
                Optional = optional
            }
            : null;
    }

    /// <summary>The definition without any tab, to build a workspace from nothing. It can be kept again once it shows a tab.</summary>
    public static CustomWorkspace Blank( CustomWorkspace workspace ) => workspace with
    {
        Tabs = [],
        Optional = [],
        InitialTab = "",
        Ribbons = []
    };

    /// <summary>The tabs of the built-in workspace in its order and the tab it opens with, without any tab of the definition's own.</summary>
    public static CustomWorkspace Reset( CustomWorkspace workspace, WorkspaceDescriptor basis ) => workspace with
    {
        Tabs = basis.Tabs,
        Optional = basis.Optional,
        InitialTab = basis.First.ToString(),
        Ribbons = []
    };

    /// <summary>The tabs a workspace can open with: the built-in tabs it shows, then its own.</summary>
    private static IEnumerable<string> OpeningTabs( CustomWorkspace workspace ) =>
        workspace.Tabs.Select( tab => tab.ToString() ).Concat( workspace.Ribbons.Select( ribbon => ribbon.Id ) );

    private static CustomWorkspace Opening( CustomWorkspace workspace ) => OpeningTabs( workspace ).Contains( workspace.InitialTab )
        ? workspace
        : workspace with
        {
            InitialTab = OpeningTabs( workspace ).FirstOrDefault() ?? ""
        };

    private static CustomRibbonTab? Tab( CustomWorkspace workspace, RibbonEntry at ) => at.Tab >= 0 && at.Tab < workspace.Ribbons.Length ? workspace.Ribbons[ at.Tab ] : null;

    private static CustomRibbonGroup? Group( CustomWorkspace workspace, RibbonEntry at ) =>
        Tab( workspace, at ) is { } tab && at.Group is { } index and >= 0 && index < tab.Groups.Length ? tab.Groups[ index ] : null;

    private static CustomWorkspace WithTab( CustomWorkspace workspace, int index, CustomRibbonTab tab ) => workspace with
    {
        Ribbons = workspace.Ribbons.SetItem( index, tab )
    };

    private static CustomWorkspace WithGroup( CustomWorkspace workspace, RibbonEntry at, CustomRibbonGroup group ) => WithTab( workspace,
        at.Tab,
        workspace.Ribbons[ at.Tab ] with
        {
            Groups = workspace.Ribbons[ at.Tab ].Groups.SetItem( at.Group!.Value, group )
        } );

    private static ImmutableArray<T>? Swapped<T>( ImmutableArray<T> items, int index, int direction )
    {
        var target = index + direction;
        if ( index < 0 || index >= items.Length || target < 0 || target >= items.Length )
            return null;
        return items.SetItem( index, items[ target ] ).SetItem( target, items[ index ] );
    }

    private static string FreeId( string stem, IEnumerable<string> taken )
    {
        var used = taken.ToHashSet( StringComparer.OrdinalIgnoreCase );
        return Enumerable.Range( 1, int.MaxValue ).Select( number => $"{stem}-{number}" ).First( id => !used.Contains( id ) );
    }
}
