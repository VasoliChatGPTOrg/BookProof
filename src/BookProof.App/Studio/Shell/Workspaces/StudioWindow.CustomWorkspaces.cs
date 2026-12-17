using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string TemplatePrefix = "workspace-template:";
    private const string CustomWorkspacePrefix = "workspace-custom:";
    private const string ExportWorkspaceCommand = "workspace-export";
    private const string ImportWorkspaceCommand = "workspace-import";
    private const string CustomizeWorkspaceCommand = "workspace-customize";

    private CustomRibbonTabs CustomTabs => field ??= new( CreatePlacedCommand,
        ( id, control ) => Commands.GetValueOrDefault( id )?.Remove( control ),
        tab => TabHeader.ForgetWidth( tab ),
        id => UiText.Format( ShellText.UnresolvedWorkspaceCommand, id ) );

    private Control? CreatePlacedCommand( CustomCommandPlacement placement )
    {
        var id = placement.Command;
        if ( !_commandRouter.IsKnown( id ) )
            return null;
        var title = CommandTitle( id );
        var icon = StudioCommandCatalog.Definitions.FirstOrDefault( definition => definition.Id == id )?.Icon ?? "document";
        return RibbonRenderer.CreateRibbonControl( new RibbonButton( id, title, icon, placement.Size ) );
    }

    private ImmutableArray<CustomWorkspace> KeptWorkspaces() => _runtime.CustomWorkspaces.Read();

    internal IEnumerable<string> KeptWorkspaceNames() => KeptWorkspaces().Select( workspace => workspace.Name );

    private WorkspaceLibrary Library => field ??= new( KeptWorkspaces, _runtime.CustomWorkspaces.Write, _commandRouter.IsKnown, () => _closed );

    private CustomWorkspace CaptureWorkspaceDefinition() => WorkspaceLibrary.Capture( ActiveWorkspace, State, CustomTabs.Workspace,
        SelectedRibbonTab, StudioWorkspaces.Title( ActiveWorkspace.Kind ), Arrangement.Capture() );

    /// <summary>Writes the open workspace as a portable versioned file. Neither the project nor a book changes.</summary>
    private async Task ExportWorkspaceAsync()
    {
        var definition = CaptureWorkspaceDefinition();
        if ( await SaveLivePathAsync( FilePatterns.WorkspaceFileName( definition.Name ), FilePatterns.WorkspacePattern ) is not { } path || _closed )
            return;
        await Storage.WriteWorkspaceAsync( definition, path, ProtectedFileInputs() );
        GlobalStatus.Text = UiText.Format( UiText.WorkspaceExported, definition.Name, Path.GetFileName( path ) );
    }

    private async Task ImportWorkspaceAsync()
    {
        if ( await PickLiveAsync( UiText.ImportWorkspaceCommand, [ FilePatterns.WorkspacePattern ] ) is not { } path || _closed )
            return;
        GlobalStatus.Text = await Library.ImportAsync( path, file => Storage.ReadResourceAsync( file, CancellationToken.None ),
            name => Choices.WorkspaceCollisionAsync( this, name ) );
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

        await OpenWorkspaceDefinitionAsync( workspace );
    }

    private async Task OpenWorkspaceDefinitionAsync( CustomWorkspace workspace )
    {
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
            await Arrangement.ApplyAsync( workspace.Layout, WorkspaceLayouts.Normalize( preset, workspace.Layout ) );
        }

        ShowCustomWorkspace( workspace );
        GlobalStatus.Text = Library.Opened( workspace );
    }

    private void ShowCustomWorkspace( CustomWorkspace? workspace )
    {
        CustomTabs.Show( Ribbon, workspace,
            saved => WorkspaceRibbonLayout.Restore( Workspaces.For( saved.Base ), saved, _runtime.Ribbons.Pages ), SelectRibbonTab );
        _problems.SetContext( State, workspace?.Id );
        if ( workspace is not null )
        {
            TabHeader.Fit();
        }

        LayoutPicker.Refresh();
        if ( workspace is not null )
        {
            UpdateRibbonAvailability();
        }
    }

    private Task CustomizeWorkspaceAsync()
    {
        var start = CaptureWorkspaceDefinition();
        if ( CustomTabs.Workspace is null )
        {
            start = start with
            {
                Name = UiText.NewWorkspaceName
            };
        }
        else if ( TemplateSelected )
        {
            start = start with
            {
                Id = CustomWorkspaces.NewId()
            };
        }

        return Library.EditAsync( start, Workspaces.For( start.Base ), Ribbon, StudioCommandCatalog.Definitions,
            new( CustomTabs.Draw, CustomTabs.Release ), request => Dialogs.WorkspaceDesignAsync( this, request ),
            ShowCustomWorkspace, message => GlobalStatus.Text = message );
    }

    private bool TemplateSelected => _runtime.WorkspaceTemplates.Any( template => ReferenceEquals( template, CustomTabs.Workspace ) );

    private void RegisterCustomWorkspaces()
    {
        _commandRouter.Register( CustomizeWorkspaceCommand, CustomizeWorkspaceAsync );
        _commandRouter.Register( ExportWorkspaceCommand, ExportWorkspaceAsync );
        _commandRouter.Register( ImportWorkspaceCommand, ImportWorkspaceAsync );
        foreach ( var template in _runtime.WorkspaceTemplates )
        {
            _commandRouter.Register( TemplatePrefix + template.Id, () => OpenWorkspaceDefinitionAsync( template ), () => WorkspaceUnavailable( template.Base ) );
        }
        _commandRouter.RegisterPrefix( CustomWorkspacePrefix, id => OpenCustomWorkspaceAsync( id[ CustomWorkspacePrefix.Length .. ] ) );
    }
}
