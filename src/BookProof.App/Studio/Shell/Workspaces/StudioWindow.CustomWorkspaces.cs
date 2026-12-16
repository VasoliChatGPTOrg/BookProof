using System.Text;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string CustomWorkspacePrefix = "workspace-custom:";
    private const string ExportWorkspaceCommand = "workspace-export";
    private const string ImportWorkspaceCommand = "workspace-import";
    private const string CustomizeWorkspaceCommand = "workspace-customize";

    private CustomRibbonTabs CustomTabs => field ??= new( CreatePlacedCommand,
        ( id, control ) => Commands.GetValueOrDefault( id )?.Remove( control ),
        tab => _tabWidths.Remove( tab ),
        id => UiText.Format( ShellText.UnresolvedWorkspaceCommand, id ) );

    private Control? CreatePlacedCommand( CustomCommandPlacement placement )
    {
        var id = placement.Command;
        if ( !_commandRouter.IsKnown( id ) )
            return null;
        var title = CommandTitle( id );
        var icon = StudioCommandCatalog.Definitions.FirstOrDefault( definition => definition.Id == id )?.Icon ?? "document";
        return CreateRibbonControl( new RibbonButton( id, title, icon, placement.Size ) );
    }

    private ImmutableArray<CustomWorkspace> KeptWorkspaces() => _runtime.CustomWorkspaces.Read();

    internal IEnumerable<string> KeptWorkspaceNames() => KeptWorkspaces().Select( workspace => workspace.Name );

    /// <summary>
    /// The open workspace as a definition: the open custom workspace with the arrangement it has now, or the built-in one
    /// with its tabs, the tab it shows and its arrangement of panels and views.
    /// </summary>
    private CustomWorkspace CaptureWorkspaceDefinition()
    {
        var descriptor = ActiveWorkspace;
        var layout = WorkspaceLayouts.Current( State );
        if ( CustomTabs.Workspace is { } open )
        {
            return open with
            {
                Arrangement = State.EditingArrangement,
                Layout = layout,
                Preset = CaptureLayoutPreset()
            };
        }

        var shown = descriptor.Tabs.Contains( SelectedRibbonTab ) ? SelectedRibbonTab : descriptor.First;
        return new( CustomWorkspaces.NewId(),
            StudioWorkspaces.Title( descriptor.Kind ),
            descriptor.Kind,
            descriptor.Tabs,
            descriptor.Optional,
            shown.ToString(),
            [],
            State.EditingArrangement,
            layout,
            CaptureLayoutPreset() );
    }

    /// <summary>Writes the open workspace as a portable versioned file. Neither the project nor a book changes.</summary>
    private async Task ExportWorkspaceAsync()
    {
        var definition = CaptureWorkspaceDefinition();
        if ( await SaveLivePathAsync( FilePatterns.WorkspaceFileName( definition.Name ), FilePatterns.WorkspacePattern ) is not { } path || _closed )
            return;
        await Storage.WriteWorkspaceAsync( definition, path, ProtectedFileInputs() );
        GlobalStatus.Text = UiText.Format( UiText.WorkspaceExported, definition.Name, Path.GetFileName( path ) );
    }

    /// <summary>
    /// Reads a workspace file and keeps its definition with the preferences. The file is accepted or refused as a whole; a
    /// kept workspace with the same ID or name is replaced or kept beside it as the person chooses, and a cancelled or
    /// refused import leaves the kept workspaces as they were. Commands unknown here stay in the definition and are named.
    /// </summary>
    private async Task ImportWorkspaceAsync()
    {
        if ( await PickLiveAsync( UiText.ImportWorkspaceCommand, [ FilePatterns.WorkspacePattern ] ) is not { } path || _closed )
            return;
        var file = Path.GetFileName( path );
        try
        {
            var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None );
            var read = CustomWorkspaceFile.Parse( Encoding.UTF8.GetString( bytes.AsSpan() ), _commandRouter.IsKnown );
            var kept = KeptWorkspaces();
            var collision = WorkspaceCollision.Replace;
            if ( CustomWorkspaces.Collisions( kept, read.Workspace ).Length > 0 )
            {
                var choice = await Choices.WorkspaceCollisionAsync( this, read.Workspace.Name );
                if ( choice == ConfirmationChoice.Cancel || _closed )
                {
                    GlobalStatus.Text = UiText.Format( UiText.WorkspaceImportCancelled, file );
                    return;
                }

                collision = choice == ConfirmationChoice.Replace ? WorkspaceCollision.Replace : WorkspaceCollision.KeepBoth;
            }

            var next = CustomWorkspaces.Import( kept, read.Workspace, collision );
            if ( !_runtime.CustomWorkspaces.Write( next ) )
            {
                GlobalStatus.Text = UiText.WorkspaceCouldNotBeStored;
                return;
            }

            var name = next[ ^ 1 ].Name;
            GlobalStatus.Text = read.Unresolved.IsEmpty
                ? UiText.Format( read.Migrated ? UiText.WorkspaceMigrated : UiText.WorkspaceImported, name, file )
                : UiText.Format( UiText.WorkspaceImportedUnresolved, name, read.Unresolved.Length, string.Join( ", ", read.Unresolved ) );
        }
        catch ( InvalidDataException refused )
        {
            GlobalStatus.Text = UiText.Format( UiText.WorkspaceImportRefused, file, refused.Message );
        }
    }

    /// <summary>
    /// Opens a kept workspace: its built-in workspace, then its own arrangement and the tab it opens with. Drafts,
    /// history, selections and the sources' roles are not part of a workspace. Its own ribbon tabs stay in the definition.
    /// </summary>
    private async Task OpenCustomWorkspaceAsync( string id )
    {
        if ( KeptWorkspaces().FirstOrDefault( candidate => candidate.Id == id ) is not { } workspace )
        {
            GlobalStatus.Text = UiText.WorkspaceNoLongerKept;
            return;
        }

        if ( workspace.Base != ActiveWorkspace.Kind )
        {
            await SwitchWorkspaceAsync( workspace.Base );
            if ( workspace.Base != ActiveWorkspace.Kind || _closed )
                return;
        }

        if ( workspace.Preset is { } preset && WorkspaceLayoutUnavailable( LayoutCommand( workspace.Layout ) ) is null )
        {
            CaptureWorkspaceReading();
            CancelSynchronization();
            ActiveSourceCompletion?.Close();
            State.EditingArrangement = workspace.Arrangement;
            await ApplyLayoutPresetAsync( workspace.Layout, WorkspaceLayouts.Normalize( preset, workspace.Layout ) );
        }

        ShowCustomWorkspace( workspace );
        var unresolved = CustomWorkspaces.PlacedCommands( workspace ).Distinct( StringComparer.Ordinal ).Count( command => !_commandRouter.IsKnown( command ) );
        GlobalStatus.Text = unresolved == 0
            ? UiText.Format( UiText.WorkspaceOpened, workspace.Name )
            : UiText.Format( UiText.CustomWorkspaceOpenedUnresolved, workspace.Name, unresolved );
    }

    private void ShowCustomWorkspace( CustomWorkspace? workspace )
    {
        CustomTabs.Show( Ribbon, workspace,
            saved => WorkspaceRibbonLayout.Restore( Workspaces.For( saved.Base ), saved, _runtime.Ribbons.Pages ), SelectRibbonTab );
        _problems.SetContext( State, workspace?.Id );
        if ( workspace is not null )
        {
            FitRibbonHeader();
        }

        ShowActiveLayoutName();
        if ( workspace is not null )
        {
            UpdateRibbonAvailability();
        }
    }

    /// <summary>
    /// Opens the ribbon editor on the open custom workspace, or on a new one over the open built-in workspace. A confirmed
    /// definition is kept with the preferences and shown at once; Cancel keeps the ribbon and the kept workspaces as they were.
    /// </summary>
    private async Task CustomizeWorkspaceAsync()
    {
        var kept = KeptWorkspaces();
        var start = CustomTabs.Workspace is null
            ? CaptureWorkspaceDefinition() with
            {
                Name = UiText.NewWorkspaceName
            }
            : CaptureWorkspaceDefinition();
        var descriptor = Workspaces.For( start.Base );
        ( StudioRibbonTab, string )[] builtIn = [ .. Ribbon.Items.OfType<TabItem>()
            .Where( tab => tab.Tag is StudioRibbonTab id && descriptor.Offers( id ) )
            .Select( tab => ( ( StudioRibbonTab ) tab.Tag!, ( string ) tab.Header! ) ) ];
        string[] taken = [ .. kept.Where( workspace => workspace.Id != start.Id ).Select( workspace => workspace.Name ) ];
        if ( await Dialogs.WorkspaceDesignAsync( this, new( start, StudioCommandCatalog.Definitions, builtIn, taken, new( CustomTabs.Draw, CustomTabs.Release ) ) ) is not { } designed || _closed )
            return;
        ImmutableArray<CustomWorkspace> next = [ .. kept.Where( workspace => workspace.Id != designed.Id ), designed ];
        if ( next.Length > CustomWorkspaces.MaximumCount || !_runtime.CustomWorkspaces.Write( next ) )
        {
            GlobalStatus.Text = UiText.WorkspaceCouldNotBeStored;
            return;
        }

        ShowCustomWorkspace( designed );
        GlobalStatus.Text = UiText.Format( UiText.WorkspaceKept, designed.Name );
    }

    private void RegisterCustomWorkspaces()
    {
        _commandRouter.Register( CustomizeWorkspaceCommand, CustomizeWorkspaceAsync );
        _commandRouter.Register( ExportWorkspaceCommand, ExportWorkspaceAsync );
        _commandRouter.Register( ImportWorkspaceCommand, ImportWorkspaceAsync );
        _commandRouter.RegisterPrefix( CustomWorkspacePrefix, id => OpenCustomWorkspaceAsync( id[ CustomWorkspacePrefix.Length .. ] ) );
    }
}
