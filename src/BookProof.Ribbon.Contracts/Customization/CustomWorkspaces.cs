using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Ribbon.Localization;

namespace Vipl.BookProof.Ribbon;

/// <summary>How large a command is drawn where a custom ribbon group places it.</summary>
public enum RibbonCommandSize
{
    Large, Small, Icon
}

/// <summary>A command placed in a custom group by its stable ID, which does not depend on the tab it was first shown in.</summary>
public sealed record CustomCommandPlacement( string Command, RibbonCommandSize Size );

public sealed record CustomRibbonGroup( string Id, string Name, ImmutableArray<CustomCommandPlacement> Commands );

public sealed record CustomRibbonTab( string Id, string Name, ImmutableArray<CustomRibbonGroup> Groups );

/// <summary>
/// A workspace a person defined over a built-in one: the built-in ribbon tabs it shows and offers, its own ribbon tabs,
/// the tab it opens with and its arrangement of panels and views. It holds no document content.
/// </summary>
/// <param name="InitialTab">The name of a shown built-in tab or the ID of one of <paramref name="Ribbons"/>.</param>
public sealed record CustomWorkspace( string Id,
    string Name,
    WorkspaceKind Base,
    ImmutableArray<StudioRibbonTab> Tabs,
    ImmutableArray<StudioRibbonTab> Optional,
    string InitialTab,
    ImmutableArray<CustomRibbonTab> Ribbons,
    EditingArrangement Arrangement,
    WorkspaceLayoutKind Layout,
    WorkspaceLayoutPreset? Preset );

/// <summary>A definition that passed validation, and the commands it places that this application does not know.</summary>
public sealed record CustomWorkspaceCheck( CustomWorkspace Workspace, ImmutableArray<string> Unresolved );

/// <summary>What importing does when the incoming workspace has the ID or the name of a kept one.</summary>
public enum WorkspaceCollision
{
    Replace, KeepBoth
}

/// <summary>
/// The rules of custom workspace definitions and of the kept list. A definition is either valid as a whole or refused
/// with the reason; commands the application does not know stay in the definition and are reported, never dropped.
/// Every list change returns a new list, so a refused import leaves the kept workspaces as they were.
/// </summary>
public static class CustomWorkspaces
{
    public const int MaximumNameLength = 60;
    public const int MaximumCount = 32;
    private const int MaximumCommandIdLength = 120;
    public const int MaximumRibbons = 12;
    public const int MaximumGroups = 16;
    public const int MaximumCommands = 48;

    public static string NewId() => Guid.NewGuid().ToString( "N" );

    /// <summary>Checks a definition and returns it with trimmed names and a normalized arrangement of panels.</summary>
    /// <exception cref="InvalidDataException">The definition contradicts itself; the message names the entry.</exception>
    public static CustomWorkspaceCheck Validate( CustomWorkspace? workspace, Func<string, bool> knownCommand )
    {
        if ( workspace is null || !PortableIdentifier.IsValid( workspace.Id ) || !Enum.IsDefined( workspace.Base ) || !Enum.IsDefined( workspace.Arrangement ) || !Enum.IsDefined( workspace.Layout ) )
        {
            throw new InvalidDataException( RibbonContractsErrors.TheWorkspaceFileCannotBeRead );
        }

        var tabs = Listed( workspace.Tabs );
        var optional = Listed( workspace.Optional );
        var ribbons = Listed( workspace.Ribbons );
        if ( tabs.Concat( optional ).Any( tab => !Enum.IsDefined( tab ) ) || ribbons.Length > MaximumRibbons
            || SavedEntries.HasNullEntry( ribbons ) || ribbons.Any( ribbon => SavedEntries.HasNullEntry( Listed( ribbon.Groups ) ) ) )
        {
            throw new InvalidDataException( RibbonContractsErrors.TheWorkspaceFileCannotBeRead );
        }

        RefuseDuplicates( tabs.Concat( optional ).Select( tab => tab.ToString() ) );
        RefuseDuplicates( ribbons.Select( ribbon => ribbon.Id ).Concat( Enum.GetNames<StudioRibbonTab>() ) );
        RefuseDuplicates( ribbons.SelectMany( ribbon => Listed( ribbon.Groups ) ).Select( group => group.Id ) );
        ImmutableArray<CustomRibbonTab> checkedRibbons = [ .. ribbons.Select( CheckedRibbon ) ];
        if ( tabs.Length == 0 && checkedRibbons.Length == 0 )
        {
            throw new InvalidDataException( RibbonContractsErrors.WorkspaceHasNoTabs );
        }

        var initial = workspace.InitialTab.Trim();
        if ( !tabs.Any( tab => tab.ToString() == initial ) && !checkedRibbons.Any( ribbon => ribbon.Id == initial ) )
        {
            throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.WorkspaceInitialTabNotOffered, initial ) );
        }

        if ( workspace.Layout == WorkspaceLayoutKind.Edit != ( WorkspaceCatalog.ModeFor( workspace.Base ) == WorkMode.Edit ) )
        {
            throw new InvalidDataException( RibbonContractsErrors.WorkspaceLayoutDoesNotFit );
        }

        var valid = new CustomWorkspace( workspace.Id,
            CheckedName( workspace.Name ),
            workspace.Base,
            tabs,
            optional,
            initial,
            checkedRibbons,
            workspace.Arrangement,
            workspace.Layout,
            workspace.Preset is null ? null : WorkspaceLayouts.Normalize( workspace.Preset, workspace.Layout ) );
        return new( valid, [ .. PlacedCommands( valid ).Distinct( StringComparer.Ordinal ).Where( command => !knownCommand( command ) ) ] );
    }

    /// <summary>Every command the workspace's own ribbon tabs place, in reading order.</summary>
    public static IEnumerable<string> PlacedCommands( CustomWorkspace workspace ) => workspace.Ribbons
        .SelectMany( ribbon => ribbon.Groups )
        .SelectMany( group => group.Commands )
        .Select( placement => placement.Command );

    /// <summary>Reads a kept list defensively: definitions that no longer validate and later duplicates are left out.</summary>
    public static ImmutableArray<CustomWorkspace> Normalize( IEnumerable<CustomWorkspace?>? saved )
    {
        var kept = ImmutableArray.CreateBuilder<CustomWorkspace>();
        foreach ( var workspace in saved ?? [] )
        {
            try
            {
                var valid = Validate( workspace, _ => true ).Workspace;
                if ( kept.Count < MaximumCount && Collisions( kept, valid ).Length == 0 )
                {
                    kept.Add( valid );
                }
            }
            catch ( InvalidDataException )
            {
            }
        }
        return kept.ToImmutable();
    }

    /// <summary>The kept workspaces that share the incoming one's ID or, without regard to case, its name.</summary>
    public static ImmutableArray<CustomWorkspace> Collisions( IEnumerable<CustomWorkspace> kept, CustomWorkspace incoming ) =>
        [ .. kept.Where( workspace => workspace.Id == incoming.Id || string.Equals( workspace.Name, incoming.Name, StringComparison.OrdinalIgnoreCase ) ) ];

    /// <summary>Whether a kept workspace can take the name: it is usable, and no other kept workspace has it.</summary>
    public static bool CanRename( ImmutableArray<CustomWorkspace> kept, CustomWorkspace workspace, string? name ) => ValidName( name ) is { } renamed
        && !kept.Any( other => other.Id != workspace.Id && string.Equals( other.Name, renamed, StringComparison.OrdinalIgnoreCase ) );

    public static ImmutableArray<CustomWorkspace> Rename( ImmutableArray<CustomWorkspace> kept, CustomWorkspace workspace, string name ) =>
        kept.Replace( workspace, workspace with
        {
            Name = CheckedName( name )
        } );

    /// <summary>Adds a copy after the workspace, with its own ID and the first free numbered name; a full list stays as it is.</summary>
    public static ImmutableArray<CustomWorkspace> Duplicate( ImmutableArray<CustomWorkspace> kept, CustomWorkspace workspace ) =>
        kept.Length < MaximumCount ? kept.Insert( kept.IndexOf( workspace ) + 1, Copy( kept, workspace ) ) : kept;

    public static ImmutableArray<CustomWorkspace> Delete( ImmutableArray<CustomWorkspace> kept, CustomWorkspace workspace ) => kept.Remove( workspace );

    /// <summary>
    /// Adds a validated workspace to the kept list. A collision replaces the kept workspaces it collides with, or keeps
    /// them and gives the incoming one a new ID and the first free numbered name.
    /// </summary>
    /// <exception cref="InvalidDataException">The list is full.</exception>
    public static ImmutableArray<CustomWorkspace> Import( ImmutableArray<CustomWorkspace> kept, CustomWorkspace incoming, WorkspaceCollision collision )
    {
        var collided = Collisions( kept, incoming );
        var added = incoming;
        if ( collided.Length > 0 && collision == WorkspaceCollision.KeepBoth )
        {
            added = Copy( kept, incoming );
            collided = [];
        }

        ImmutableArray<CustomWorkspace> result = [ .. kept.Where( workspace => !collided.Contains( workspace ) ), added ];
        return result.Length <= MaximumCount ? result : throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.TooManyCustomWorkspaces, MaximumCount ) );
    }

    /// <summary>The workspace under a new ID and the first free name. A long name is shortened, so that its number still fits.</summary>
    private static CustomWorkspace Copy( ImmutableArray<CustomWorkspace> kept, CustomWorkspace workspace )
    {
        var taken = kept.Select( other => other.Name ).ToHashSet( StringComparer.OrdinalIgnoreCase );
        var name = workspace.Name;
        for ( var number = 2; taken.Contains( name ); number ++ )
        {
            var room = MaximumNameLength - ErrorText.Format( RibbonContractsErrors.NumberedWorkspaceName, "", number ).Length;
            name = ErrorText.Format( RibbonContractsErrors.NumberedWorkspaceName, workspace.Name[ .. Math.Min( workspace.Name.Length, room ) ], number );
        }

        return workspace with
        {
            Id = NewId(),
            Name = name
        };
    }

    private static ImmutableArray<T> Listed<T>( ImmutableArray<T> values ) => values.IsDefault ? [] : values;

    private static string? ValidName( string? name ) => name?.Trim() is { Length: > 0 and <= MaximumNameLength } trimmed && !trimmed.Any( char.IsControl ) ? trimmed : null;

    private static string CheckedName( string? name ) => ValidName( name )
        ?? throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.WorkspaceNameIsInvalid, MaximumNameLength ) );

    private static void RefuseDuplicates( IEnumerable<string> ids )
    {
        var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
        foreach ( var id in ids )
        {
            if ( !seen.Add( id ) )
            {
                throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.WorkspaceDuplicateEntry, id ) );
            }
        }
    }

    private static CustomRibbonTab CheckedRibbon( CustomRibbonTab ribbon )
    {
        var groups = Listed( ribbon.Groups );
        if ( !PortableIdentifier.IsValid( ribbon.Id ) || groups.Length > MaximumGroups )
        {
            throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.WorkspaceEntryIsInvalid, ribbon.Id ) );
        }

        return new( ribbon.Id, CheckedName( ribbon.Name ), [ .. groups.Select( CheckedGroup ) ] );
    }

    private static CustomRibbonGroup CheckedGroup( CustomRibbonGroup group )
    {
        var commands = Listed( group.Commands );
        if ( !PortableIdentifier.IsValid( group.Id ) || commands.Length > MaximumCommands || SavedEntries.HasNullEntry( commands )
            || commands.Any( placement => !Enum.IsDefined( placement.Size ) || placement.Command is not { Length: > 0 and <= MaximumCommandIdLength } ) )
        {
            throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.WorkspaceEntryIsInvalid, group.Id ) );
        }

        // One group shows a command once; another group may place the same command on purpose.
        RefuseDuplicates( commands.Select( placement => placement.Command ) );
        return new( group.Id, CheckedName( group.Name ), commands );
    }
}
