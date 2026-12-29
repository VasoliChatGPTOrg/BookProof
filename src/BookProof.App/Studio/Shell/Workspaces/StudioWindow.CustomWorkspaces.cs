using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string TemplatePrefix = WorkspaceLayoutPicker.TemplatePrefix;
    private const string CustomWorkspacePrefix = WorkspaceLayoutPicker.CustomWorkspacePrefix;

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
        return Buttons.Keep( () => RibbonRenderer.CreateRibbonControl( new RibbonButton( id, title, icon, placement.Size ) ) );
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
        GlobalStatus.Text = UiText.Format( ShellText.WorkspaceExported, definition.Name, Path.GetFileName( path ) );
    }

    private async Task ImportWorkspaceAsync()
    {
        if ( await PickLiveAsync( ShellText.ImportWorkspaceCommand, [ FilePatterns.WorkspacePattern ] ) is not { } path || _closed )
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
            GlobalStatus.Text = ShellText.WorkspaceNoLongerKept;
            return;
        }

        await OpenWorkspaceDefinitionAsync( workspace );
    }

    private async Task OpenWorkspaceDefinitionAsync( CustomWorkspace workspace )
    {
        if ( await Activation.OpenCustomAsync( workspace, ActivateWorkspaceAsync ) )
        {
            GlobalStatus.Text = Library.Opened( workspace );
        }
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
                Name = ShellText.NewWorkspaceName
            };
        }
        else if ( TemplateSelected )
        {
            start = start with
            {
                Id = CustomWorkspaces.NewId()
            };
        }

        return Library.EditAsync( start,
            Workspaces.For( start.Base ),
            Ribbon,
            StudioCommandCatalog.Definitions,
            new( CustomTabs.Draw, CustomTabs.Release ),
            request => Dialogs.WorkspaceDesignAsync( this, request ),
            ShowCustomWorkspace,
            message => GlobalStatus.Text = message );
    }

    /// <summary>Installed templates are not kept, so the open one stays as it is whatever happens to the kept workspaces.</summary>
    private Task ManageWorkspacesAsync() => Library.ManageAsync( TemplateSelected ? null : CustomTabs.Workspace,
        kept => Dialogs.ManageWorkspacesAsync( this, kept, StudioWorkspaces.Title ),
        FollowOpenWorkspace,
        message => GlobalStatus.Text = message );

    /// <summary>The open workspace takes its new name; a deleted one gives way to its built-in workspace.</summary>
    private void FollowOpenWorkspace( CustomWorkspace? kept )
    {
        if ( kept is null )
        {
            LeaveCustomWorkspace();
            return;
        }

        CustomTabs.Rename( kept.Name );
        LayoutPicker.Refresh();
    }

    /// <summary>Goes back from a custom workspace to the built-in one it is based on. The panels and the views stay as they are.</summary>
    private void LeaveCustomWorkspace()
    {
        var shown = SelectedRibbonTab;
        ShowCustomWorkspace( null );
        SelectRibbonTab( WorkspaceCatalog.Ribbon( ActiveWorkspace, shown ) );
        TabHeader.Fit();
        UpdateRibbonAvailability();
    }

    private bool TemplateSelected => _runtime.WorkspaceTemplates.Any( template => ReferenceEquals( template, CustomTabs.Workspace ) );

    private void RegisterCustomWorkspaces()
    {
        LayoutPicker.Register( _commandRouter );
        WorkspaceManagementMenu.RegisterWorkspaces( _commandRouter, CustomizeWorkspaceAsync, ManageWorkspacesAsync, ExportWorkspaceAsync, ImportWorkspaceAsync );
        foreach ( var template in _runtime.WorkspaceTemplates )
        {
            _commandRouter.Register( TemplatePrefix + template.Id, () => OpenWorkspaceDefinitionAsync( template ), () => WorkspaceUnavailable( template.Base ) );
        }
        _commandRouter.RegisterPrefix( CustomWorkspacePrefix, id => OpenCustomWorkspaceAsync( id[ CustomWorkspacePrefix.Length .. ] ) );
    }
}
