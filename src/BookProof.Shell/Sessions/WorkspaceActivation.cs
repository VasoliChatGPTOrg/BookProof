using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;
using Vipl.BookProof.Shell.Docking;

namespace Vipl.BookProof.Shell;

/// <summary>Restores only the surface of a workspace. The editing session owns the document and its history.</summary>
public sealed class WorkspaceActivation( Func<ShellSession?> current,
    Func<Task<bool>> comparisonReady,
    LayoutController layouts,
    Func<StudioRibbonTab> selectedTab,
    Func<string, Task> changeLayout,
    Func<EditorView, Task> setEditor,
    Action<StudioRibbonTab> selectTab,
    Func<string, Task> focus,
    Action refresh,
    Action<CustomWorkspace?> show )
{
    public void Register<T>( CommandRegistry<T> router, Func<string?> revisionUnavailable, Func<string, string?> panelUnavailable )
        where T : ICommandDeclaration =>
        router.Register( [ "layout-reading", "layout-source", "layout-proofreading", "layout-validation", "layout-custom" ], OpenArrangementAsync,
            id => revisionUnavailable() ?? ( id == "layout-proofreading" ? panelUnavailable( "issues" ) : null ) );

    public async Task<bool> SwitchAsync( WorkspaceKind previous, WorkspaceDescriptor target )
    {
        if ( current() is not { Editing: { } session } shell || shell.Prepare( target ) is not { } change )
            return false;
        if ( target.Mode == WorkMode.Compare && !await comparisonReady() || !IsCurrent() )
            return false;

        layouts.Prepare();
        show( null );
        var state = session.Workspace;
        var outgoing = layouts.Capture( state, selectedTab() );
        if ( !change.TryEnter( previous, outgoing, out var saved ) )
            return false;
        if ( WorkspaceCatalog.Restorable( target, saved ) && layouts.Available( session, saved!.Layout ) )
        {
            await layouts.RestoreAsync( state, saved.Layout, saved.Arrangement, saved.Preset );
        }
        else
        {
            await ( target.Mode == WorkMode.Compare
                ? changeLayout( state.ThreeWay && LayoutCommands.HasPdfLayout( session.Project ) ? "layout-pdf" : "layout-compare" )
                : ArrangeAsync( state, WorkspaceLayoutChoice.Active( WorkspaceLayoutKind.Edit, target.Arrangement ).Id, IsCurrent ) );
            if ( IsCurrent() )
            {
                layouts.OpenPanes();
            }
        }

        if ( !IsCurrent() )
            return false;
        selectTab( WorkspaceCatalog.Ribbon( target, saved?.RibbonTab ) );
        return true;

        bool IsCurrent() => ReferenceEquals( current(), shell ) && change.IsCurrent;
    }

    public async Task<bool> OpenCustomAsync( CustomWorkspace workspace, Func<WorkspaceKind, Task<bool>> activateBase )
    {
        if ( current() is not { Editing: { } session } shell || !await activateBase( workspace.Base ) || !IsCurrent() )
            return false;
        if ( workspace.Preset is { } preset && layouts.Available( session, workspace.Layout ) )
        {
            layouts.Prepare();
            await layouts.RestoreAsync( session.Workspace, workspace.Layout, workspace.Arrangement, preset );
            if ( !IsCurrent() )
                return false;
        }

        show( workspace );
        return true;

        bool IsCurrent() => ReferenceEquals( current(), shell ) && ReferenceEquals( shell.Editing, session );
    }

    private Task OpenArrangementAsync( string id )
    {
        return current() is { Editing: { } session } shell
            ? ArrangeAsync( session.Workspace, id, () => ReferenceEquals( current(), shell ) && ReferenceEquals( shell.Editing, session ) )
            : Task.CompletedTask;
    }

    private async Task ArrangeAsync( WorkspaceState state, string id, Func<bool> isCurrent )
    {
        if ( id == "layout-custom" )
        {
            await changeLayout( WorkspaceLayoutChoice.CommandFor( WorkspaceLayouts.Current( state ) ) );
            return;
        }

        await changeLayout( WorkspaceLayoutChoice.Edit );
        if ( !isCurrent() )
            return;
        state.EditingArrangement = WorkspaceLayoutChoice.ArrangementFor( id );
        await setEditor( id == "layout-source" ? EditorView.Code : EditorView.Design );
        if ( !isCurrent() )
            return;
        if ( id is "layout-proofreading" or "layout-validation" )
        {
            selectTab( id == "layout-proofreading" ? StudioRibbonTab.Proofing : StudioRibbonTab.Epub );
            await focus( id == "layout-proofreading" ? "issues" : WorkspaceDockingState.ValidationPane );
        }
        if ( isCurrent() )
        {
            refresh();
        }
    }
}
