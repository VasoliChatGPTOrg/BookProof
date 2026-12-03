namespace BookProof.App;

public sealed partial class StudioWindow
{
    private const string CustomWorkspacePrefix = "workspace-custom:";
    private const string ExportWorkspaceCommand = "workspace-export";
    private const string ImportWorkspaceCommand = "workspace-import";

    /// <summary>The custom workspace opened last and still shown; its definition is what Export writes.</summary>
    private CustomWorkspace? _customWorkspace;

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
            var read = CustomWorkspaceFile.Parse( System.Text.Encoding.UTF8.GetString( bytes.AsSpan() ), KnownCommand );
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
        if ( KeptWorkspaces().FirstOrDefault( workspace => workspace.Id == id ) is not { } workspace )
        {
            GlobalStatus.Text = UiText.WorkspaceNoLongerKept;
            return;
        }

        if ( workspace.Base != State.ActiveWorkspace )
        {
            await SwitchWorkspaceAsync( workspace.Base );
            if ( workspace.Base != State.ActiveWorkspace || _closed )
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

        if ( Enum.TryParse<StudioRibbonTab>( workspace.InitialTab, out var tab ) && ActiveWorkspace.Offers( tab ) )
        {
            SelectRibbonTab( tab );
        }

        _customWorkspace = workspace;
        GlobalStatus.Text = workspace.Ribbons.IsEmpty
            ? UiText.Format( UiText.WorkspaceOpened, workspace.Name )
            : UiText.Format( UiText.CustomWorkspaceOpenedRibbonsKept, workspace.Name, workspace.Ribbons.Length );
    }

    private void RegisterCustomWorkspaces()
    {
        _commandRouter.Register( ExportWorkspaceCommand, ExportWorkspaceAsync );
        _commandRouter.Register( ImportWorkspaceCommand, ImportWorkspaceAsync );
        _commandRouter.RegisterPrefix( CustomWorkspacePrefix, id => OpenCustomWorkspaceAsync( id[ CustomWorkspacePrefix.Length .. ] ) );
    }
}
