using System.Collections.Immutable;
using System.Text;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Localization;
using Vipl.BookProof.Shell.Dialogs;

namespace Vipl.BookProof.Shell;

/// <summary>The portable workspace definition and the user's kept list belong to the shell, outside the open book.</summary>
public sealed class WorkspaceLibrary( Func<ImmutableArray<CustomWorkspace>> readKept,
    Func<ImmutableArray<CustomWorkspace>, bool> write, Func<string, bool> known, Func<bool> closed )
{
    /// <summary>Installed templates remain independent of the person's kept workspaces and preferences.</summary>
    public static ImmutableArray<CustomWorkspace> Templates( IEnumerable<CustomWorkspace> definitions, Func<WorkspaceKind, bool> installed )
    {
        var ids = new HashSet<string>( StringComparer.Ordinal );
        var templates = ImmutableArray.CreateBuilder<CustomWorkspace>();
        foreach ( var definition in definitions.OrderBy( workspace => workspace.Id, StringComparer.Ordinal ) )
        {
            if ( !ids.Add( definition.Id ) )
            {
                throw new InvalidDataException( ErrorText.Format( RibbonContractsErrors.WorkspaceDuplicateEntry, definition.Id ) );
            }
            // The window checks placed commands against its live router when opening the template.
            var workspace = CustomWorkspaces.Validate( definition, _ => true ).Workspace;
            if ( installed( workspace.Base ) )
            {
                templates.Add( workspace );
            }
        }
        return templates.ToImmutable();
    }

    /// <summary>
    /// The open workspace as a definition: the open custom workspace with the arrangement it has now, or the built-in one
    /// with its tabs, the tab it shows and its arrangement of panels and views.
    /// </summary>
    public static CustomWorkspace Capture( WorkspaceDescriptor descriptor, WorkspaceState state, CustomWorkspace? selected,
        StudioRibbonTab selectedTab, string title, WorkspaceLayoutPreset preset )
    {
        var layout = WorkspaceLayouts.Current( state );
        if ( selected is not null )
        {
            return selected with
            {
                Arrangement = state.EditingArrangement,
                Layout = layout,
                Preset = preset
            };
        }

        var shown = descriptor.Tabs.Contains( selectedTab ) ? selectedTab : descriptor.First;
        return new( CustomWorkspaces.NewId(),
            title,
            descriptor.Kind,
            descriptor.Tabs,
            descriptor.Optional,
            shown.ToString(),
            [],
            state.EditingArrangement,
            layout,
            preset );
    }

    /// <summary>
    /// Reads a workspace file and keeps its definition with the preferences. The file is accepted or refused as a whole; a
    /// kept workspace with the same ID or name is replaced or kept beside it as the person chooses, and a cancelled or
    /// refused import leaves the kept workspaces as they were. Commands unknown here stay in the definition and are named.
    /// </summary>
    public async Task<string> ImportAsync( string path, Func<string, Task<ImmutableArray<byte>>> load,
        Func<string, Task<ConfirmationChoice>> resolve )
    {
        var file = Path.GetFileName( path );
        try
        {
            var bytes = await load( path );
            var read = CustomWorkspaceFile.Parse( Encoding.UTF8.GetString( bytes.AsSpan() ), known );
            if ( closed() )
                return ControlsText.Format( ShellText.WorkspaceImportCancelled, file );
            var kept = readKept();
            var collision = WorkspaceCollision.Replace;
            if ( CustomWorkspaces.Collisions( kept, read.Workspace ).Length > 0 )
            {
                var choice = await resolve( read.Workspace.Name );
                if ( choice == ConfirmationChoice.Cancel || closed() )
                    return ControlsText.Format( ShellText.WorkspaceImportCancelled, file );

                collision = choice == ConfirmationChoice.Replace ? WorkspaceCollision.Replace : WorkspaceCollision.KeepBoth;
            }

            var next = CustomWorkspaces.Import( kept, read.Workspace, collision );
            if ( !write( next ) )
                return ShellText.WorkspaceCouldNotBeStored;

            var name = next[ ^ 1 ].Name;
            return read.Unresolved.IsEmpty
                ? ControlsText.Format( read.Migrated ? ShellText.WorkspaceMigrated : ShellText.WorkspaceImported, name, file )
                : ControlsText.Format( ShellText.WorkspaceImportedUnresolved, name, read.Unresolved.Length, string.Join( ", ", read.Unresolved ) );
        }
        catch ( InvalidDataException refused )
        {
            return ControlsText.Format( ShellText.WorkspaceImportRefused, file, refused.Message );
        }
    }

    /// <summary>
    /// Opens the ribbon editor on the open custom workspace, or on a new one over the open built-in workspace. A confirmed
    /// definition is kept with the preferences and shown at once; Cancel keeps the ribbon and the kept workspaces as they were.
    /// </summary>
    public async Task EditAsync( CustomWorkspace start,
        WorkspaceDescriptor descriptor,
        TabControl ribbon,
        IReadOnlyList<ISearchableCommand> commands,
        WorkspaceRibbonPreview preview,
        Func<WorkspaceDesignRequest, Task<CustomWorkspace?>> design,
        Action<CustomWorkspace> show,
        Action<string> report )
    {
        var kept = readKept();
        ( StudioRibbonTab, string )[] builtIn = [ .. ribbon.Items.OfType<TabItem>()
            .Where( tab => tab.Tag is StudioRibbonTab id && ( descriptor.Offers( id ) || start.Tabs.Contains( id ) || start.Optional.Contains( id ) ) )
            .Select( tab => ( ( StudioRibbonTab ) tab.Tag!, ( string ) tab.Header! ) ) ];
        string[] taken = [ .. kept.Where( workspace => workspace.Id != start.Id ).Select( workspace => workspace.Name ) ];
        if ( await design( new( start, descriptor, commands, builtIn, taken, preview ) ) is not { } designed || closed() )
            return;
        ImmutableArray<CustomWorkspace> next = [ .. kept.Where( workspace => workspace.Id != designed.Id ), designed ];
        if ( next.Length > CustomWorkspaces.MaximumCount || !write( next ) )
        {
            report( ShellText.WorkspaceCouldNotBeStored );
            return;
        }

        show( designed );
        report( ControlsText.Format( ShellText.WorkspaceKept, designed.Name ) );
    }

    /// <summary>
    /// Renames, copies and deletes kept workspaces. The confirmed list is written as a whole, unless another window changed
    /// the kept workspaces meanwhile; Cancel keeps them. The open workspace follows as it is kept now, or as null once deleted.
    /// </summary>
    public async Task ManageAsync( CustomWorkspace? open,
        Func<ImmutableArray<CustomWorkspace>, Task<ImmutableArray<CustomWorkspace>?>> edit,
        Action<CustomWorkspace?> follow,
        Action<string> report )
    {
        var kept = readKept();
        if ( await edit( kept ) is not { } edited || closed() )
            return;
        var changed = !readKept().Select( CustomWorkspaceFile.Serialize ).SequenceEqual( kept.Select( CustomWorkspaceFile.Serialize ) );
        if ( changed || !write( edited ) )
        {
            report( ShellText.WorkspaceCouldNotBeStored );
            return;
        }

        if ( open is not null )
        {
            follow( edited.FirstOrDefault( workspace => workspace.Id == open.Id ) );
        }

        report( ControlsText.Format( ShellText.KeptWorkspacesUpdated, edited.Length ) );
    }

    public string Opened( CustomWorkspace workspace )
    {
        var unresolved = CustomWorkspaces.PlacedCommands( workspace ).Distinct( StringComparer.Ordinal ).Count( command => !known( command ) );
        return unresolved == 0
            ? ControlsText.Format( ShellText.WorkspaceOpened, workspace.Name )
            : ControlsText.Format( ShellText.CustomWorkspaceOpenedUnresolved, workspace.Name, unresolved );
    }
}
