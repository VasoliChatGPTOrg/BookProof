using Avalonia.LogicalTree;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string CustomWorkspacePrefix = "workspace-custom:";
    private const string ExportWorkspaceCommand = "workspace-export";
    private const string ImportWorkspaceCommand = "workspace-import";
    private const string CustomizeWorkspaceCommand = "workspace-customize";

    /// <summary>The custom workspace opened last and still shown; its definition is what Export writes.</summary>
    private CustomWorkspace? _customWorkspace;

    /// <summary>The open custom workspace's built-in workspace with the tabs the custom one shows and offers instead.</summary>
    private WorkspaceDescriptor? _customDescriptor;

    /// <summary>The ribbon tabs drawn from the open custom workspace's own definition.</summary>
    private readonly List<TabItem> _customTabs = [];

    private ImmutableArray<CustomWorkspace> KeptWorkspaces() => _runtime.CustomWorkspaces.Read();

    internal IEnumerable<string> KeptWorkspaceNames() => KeptWorkspaces().Select( workspace => workspace.Name );

    /// <summary>Whether the application registers the command or lists it; a workspace may place either.</summary>
    private bool KnownCommand( string id ) => _commandRouter.HasHandler( id ) || StudioCommandCatalog.Definitions.Any( definition => definition.Id == id );

    /// <summary>
    /// The open workspace as a definition: the open custom workspace with the arrangement it has now, or the built-in one
    /// with its tabs, the tab it shows and its arrangement of panels and views.
    /// </summary>
    private CustomWorkspace CaptureWorkspaceDefinition()
    {
        var descriptor = ActiveWorkspace;
        var layout = WorkspaceLayouts.Current( State );
        if ( _customWorkspace is { } open )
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
            WorkspaceTitle( descriptor.Kind ),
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
        if ( await SaveLivePathAsync( FilePatterns.WorkspaceFileName( definition.Name ), FilePatterns.WorkspacePattern ).ConfigureAwait(false) is not { } path || _closed )
            return;
        await Storage.WriteWorkspaceAsync( definition, path, ProtectedFileInputs() ).ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.WorkspaceExported, definition.Name, Path.GetFileName( path ) );
    }

    /// <summary>
    /// Reads a workspace file and keeps its definition with the preferences. The file is accepted or refused as a whole; a
    /// kept workspace with the same ID or name is replaced or kept beside it as the person chooses, and a cancelled or
    /// refused import leaves the kept workspaces as they were. Commands unknown here stay in the definition and are named.
    /// </summary>
    private async Task ImportWorkspaceAsync()
    {
        if ( await PickLiveAsync( UiText.ImportWorkspaceCommand, [ FilePatterns.WorkspacePattern ] ).ConfigureAwait(false) is not { } path || _closed )
            return;
        var file = Path.GetFileName( path );
        try
        {
            var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None ).ConfigureAwait(false);
            var read = CustomWorkspaceFile.Parse( System.Text.Encoding.UTF8.GetString( bytes.AsSpan() ), KnownCommand );
            var kept = KeptWorkspaces();
            var collision = WorkspaceCollision.Replace;
            if ( CustomWorkspaces.Collisions( kept, read.Workspace ).Length > 0 )
            {
                var choice = await Choices.WorkspaceCollisionAsync( this, read.Workspace.Name ).ConfigureAwait(false);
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

        if ( workspace.Base != State.ActiveWorkspace )
        {
            await SwitchWorkspaceAsync( workspace.Base ).ConfigureAwait(false);
            if ( workspace.Base != State.ActiveWorkspace || _closed )
                return;
        }

        if ( workspace.Preset is { } preset && WorkspaceLayoutUnavailable( LayoutCommand( workspace.Layout ) ) is null )
        {
            CaptureWorkspaceReading();
            CancelSynchronization();
            ActiveSourceCompletion?.Close();
            State.EditingArrangement = workspace.Arrangement;
            await ApplyLayoutPresetAsync( workspace.Layout, WorkspaceLayouts.Normalize( preset, workspace.Layout ) ).ConfigureAwait(false);
        }

        ShowCustomWorkspace( workspace );
        var unresolved = CustomWorkspaces.PlacedCommands( workspace ).Distinct( StringComparer.Ordinal ).Count( command => !KnownCommand( command ) );
        GlobalStatus.Text = unresolved == 0
            ? UiText.Format( UiText.WorkspaceOpened, workspace.Name )
            : UiText.Format( UiText.CustomWorkspaceOpenedUnresolved, workspace.Name, unresolved );
    }

    /// <summary>
    /// Makes <paramref name="workspace"/> the open custom workspace, or none: the header shows the built-in tabs it names
    /// and its own tabs, drawn by the ribbon's own command controls, and opens the tab it starts with.
    /// </summary>
    private void ShowCustomWorkspace( CustomWorkspace? workspace )
    {
        foreach ( var tab in _customTabs )
        {
            ReleaseCommandControls( tab );
            _tabWidths.Remove( tab );
            Ribbon.Items.Remove( tab );
        }

        _customTabs.Clear();
        _customWorkspace = workspace;
        _customDescriptor = null;
        if ( workspace is null )
        {
            ShowActiveLayoutName();
            return;
        }

        var descriptor = WorkspaceCatalog.For( workspace.Base );
        _customDescriptor = descriptor with
        {
            Tabs = workspace.Tabs,
            Optional = workspace.Optional,
            First = Enum.TryParse<StudioRibbonTab>( workspace.InitialTab, out var first ) ? first : workspace.Tabs.FirstOrDefault( descriptor.First )
        };
        foreach ( var ribbon in workspace.Ribbons )
        {
            var tab = new TabItem
            {
                Header = ribbon.Name,
                Tag = ribbon.Id,
                Content = CustomRibbonStrip( ribbon )
            };
            _customTabs.Add( tab );
            Ribbon.Items.Add( tab );
        }

        if ( _customTabs.FirstOrDefault( tab => ( string ) tab.Tag! == workspace.InitialTab ) is { } initial )
        {
            Ribbon.SelectedItem = initial;
        }
        else
        {
            SelectRibbonTab( _customDescriptor.First );
        }

        FitRibbonHeader();
        ShowActiveLayoutName();
        UpdateRibbonAvailability();
    }

    /// <summary>One of a workspace's own tabs as a ribbon strip of its groups; the header and the editor's preview draw it alike.</summary>
    private Shell.Ribbon.RibbonStrip CustomRibbonStrip( CustomRibbonTab ribbon )
    {
        var strip = new Shell.Ribbon.RibbonStrip();
        strip.Children.AddRange( ribbon.Groups.Select( ( group, priority ) => Group( group.Name, priority, [ .. group.Commands.Select( PlacedCommand ) ] ) ) );
        return strip;
    }

    /// <summary>Takes the command controls under a removed strip out of the command registry, so a command never refreshes a control that is gone.</summary>
    private void ReleaseCommandControls( Control removed )
    {
        foreach ( var control in removed.GetLogicalDescendants().OfType<Button>().Where( button => button.Tag is string ) )
        {
            Commands.GetValueOrDefault( ( string ) control.Tag! )?.Remove( control );
        }
    }

    /// <summary>
    /// One placement as the ribbon's own control for the command, in the placement's size. A command unknown here keeps its
    /// place as a disabled control that names it, so the definition stays whole and visible.
    /// </summary>
    private Control PlacedCommand( CustomCommandPlacement placement )
    {
        var id = placement.Command;
        if ( !KnownCommand( id ) )
        {
            var missing = new Button
            {
                Content = Text( id ),
                IsEnabled = false,
                Classes =
                {
                    "studio-command-surface", "studio-command", "studio-ribbon-small", "studio-unresolved-command"
                }
            };
            Describe( missing, UiText.Format( UiText.UnresolvedWorkspaceCommand, id ) );
            ToolTip.SetTip( missing, UiText.Format( UiText.UnresolvedWorkspaceCommand, id ) );
            ToolTip.SetShowOnDisabled( missing, true );
            return missing;
        }

        var title = CommandTitle( id );
        var icon = StudioCommandCatalog.Definitions.FirstOrDefault( definition => definition.Id == id )?.Icon ?? "document";
        return placement.Size switch
        {
            RibbonCommandSize.Large => RibbonLarge( id, title, icon ),
            RibbonCommandSize.Icon => IconCommand( id, title, icon ),
            _ => RibbonSmall( id, title, icon )
        };
    }

    /// <summary>
    /// Opens the ribbon editor on the open custom workspace, or on a new one over the open built-in workspace. A confirmed
    /// definition is kept with the preferences and shown at once; Cancel keeps the ribbon and the kept workspaces as they were.
    /// </summary>
    private async Task CustomizeWorkspaceAsync()
    {
        var kept = KeptWorkspaces();
        var start = _customWorkspace is null
            ? CaptureWorkspaceDefinition() with
            {
                Name = UiText.NewWorkspaceName
            }
            : CaptureWorkspaceDefinition();
        var descriptor = WorkspaceCatalog.For( start.Base );
        ( StudioRibbonTab, string )[] builtIn = [ .. Ribbon.Items.OfType<TabItem>()
            .Where( tab => tab.Tag is StudioRibbonTab id && descriptor.Offers( id ) )
            .Select( tab => ( ( StudioRibbonTab ) tab.Tag!, ( string ) tab.Header! ) ) ];
        string[] taken = [ .. kept.Where( workspace => workspace.Id != start.Id ).Select( workspace => workspace.Name ) ];
        if ( await Dialogs.WorkspaceDesignAsync( this, new( start, StudioCommandCatalog.Definitions, builtIn, taken, new( CustomRibbonStrip, ReleaseCommandControls ) ) ).ConfigureAwait(false) is not { } designed || _closed )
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
